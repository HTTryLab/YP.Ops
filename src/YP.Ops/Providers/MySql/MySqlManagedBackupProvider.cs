using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MySqlConnector;
using YP.Ops.Core.Abstractions;
using YP.Ops.Core.Models;
using YP.Ops.Helpers;

namespace YP.Ops.Providers.MySql
{
    /// <summary>
    /// 纯托管 MySQL 逻辑备份：通过 MySqlConnector 读取表/视图/触发器/存储过程，
    /// 流式写出可重放的 SQL 脚本；还原时按语句执行脚本。不依赖外部命令行工具。
    /// </summary>
    public class MySqlManagedBackupProvider : IOpsBackupProvider
    {
        private const int DefaultBatchSize = 100;
        private readonly MySqlBackupOptions _options;

        public MySqlManagedBackupProvider(MySqlBackupOptions options)
        {
            _options = options ?? throw new ArgumentNullException(nameof(options));
            if (string.IsNullOrWhiteSpace(_options.Database)) throw new ArgumentException("数据库名不能为空", nameof(options));
        }

        public string Name => "MySQL";

        public BackupKind Kind => BackupKind.Database;

        public async Task<BackupResult> BackupAsync(BackupContext context, CancellationToken cancellationToken = default)
        {
            try
            {
                var work = string.IsNullOrEmpty(context.WorkingDirectory) ? Path.GetTempPath() : context.WorkingDirectory;
                PathHelper.EnsureDirectory(work);
                var sqlFile = Path.Combine(work,
                    $"{PathHelper.SanitizeFileName(_options.Database)}-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}.sql");

                context.Logger?.LogInformation("MySQL 纯托管备份开始：{Database}", _options.Database);

                using (var connection = new MySqlConnection(BuildConnectionString()))
                {
                    await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

                    // InnoDB 一致性快照；MyISAM 等非事务引擎忽略该语句，仍可正常导出。
                    await ExecuteNonQueryAsync(connection, "SET SESSION TRANSACTION ISOLATION LEVEL REPEATABLE READ", cancellationToken).ConfigureAwait(false);
                    await ExecuteNonQueryAsync(connection, "START TRANSACTION WITH CONSISTENT SNAPSHOT", cancellationToken).ConfigureAwait(false);

                    using (var writer = new StreamWriter(sqlFile, false, new UTF8Encoding(false), 65536))
                    {
                        await WriteHeaderAsync(writer, cancellationToken).ConfigureAwait(false);

                        var tables = await QueryStringsAsync(connection,
                            "SELECT TABLE_NAME FROM information_schema.TABLES WHERE TABLE_SCHEMA = DATABASE() AND TABLE_TYPE = 'BASE TABLE' ORDER BY TABLE_NAME",
                            cancellationToken).ConfigureAwait(false);
                        for (var i = 0; i < tables.Count; i++)
                        {
                            context.ProgressReport?.Invoke(i + 1, tables.Count,
                                $"正在备份表 {i + 1}/{tables.Count}：{tables[i]}");
                            await WriteTableAsync(connection, writer, tables[i], cancellationToken).ConfigureAwait(false);
                        }

                        context.ProgressReport?.Invoke(tables.Count, tables.Count, "正在备份视图 / 触发器 / 存储过程…");

                        if (_options.IncludeViews)
                        {
                            var views = await QueryStringsAsync(connection,
                                "SELECT TABLE_NAME FROM information_schema.VIEWS WHERE TABLE_SCHEMA = DATABASE() ORDER BY TABLE_NAME",
                                cancellationToken).ConfigureAwait(false);
                            foreach (var view in views)
                            {
                                await WriteCreateAsync(connection, writer, $"SHOW CREATE VIEW {QuoteIdentifier(view)}", view, cancellationToken).ConfigureAwait(false);
                            }
                        }

                        if (_options.IncludeTriggers)
                        {
                            var triggers = await QueryStringsAsync(connection,
                                "SELECT TRIGGER_NAME FROM information_schema.TRIGGERS WHERE TRIGGER_SCHEMA = DATABASE() ORDER BY TRIGGER_NAME",
                                cancellationToken).ConfigureAwait(false);
                            foreach (var trigger in triggers)
                            {
                                // 触发器 DDL 内可能含分号，必须用 DELIMITER 包裹，否则还原时会被切碎
                                await WriteCreateAsync(connection, writer, $"SHOW CREATE TRIGGER {QuoteIdentifier(trigger)}", trigger, cancellationToken, true).ConfigureAwait(false);
                            }
                        }

                        if (_options.IncludeRoutines)
                        {
                            await WriteRoutinesAsync(connection, writer, "PROCEDURE", cancellationToken).ConfigureAwait(false);
                            await WriteRoutinesAsync(connection, writer, "FUNCTION", cancellationToken).ConfigureAwait(false);
                        }

                        await writer.FlushAsync().ConfigureAwait(false);
                    }
                }

                if (!File.Exists(sqlFile)) throw new FileNotFoundException("备份文件未生成", sqlFile);
                var checksum = ChecksumHelper.ComputeSha256(sqlFile);
                var result = BackupResult.Ok(sqlFile, ArtifactFormat.File, new FileInfo(sqlFile).Length, checksum);
                result.Metadata["Database"] = _options.Database;
                result.Metadata["Provider"] = "Managed";
                return result;
            }
            catch (Exception ex)
            {
                context.Logger?.LogError(ex, "MySQL 纯托管备份失败");
                return BackupResult.Fail(ex.Message, ex);
            }
        }

        public async Task<RestoreResult> RestoreAsync(RestoreContext context, CancellationToken cancellationToken = default)
        {
            var executed = 0;
            try
            {
                if (!File.Exists(context.ArtifactPath)) throw new FileNotFoundException("备份制品不存在", context.ArtifactPath);

                var totalBytes = new FileInfo(context.ArtifactPath).Length;
                long consumed = 0;
                var lastPercent = -1;
                Action<long> onBytesConsumed = null;
                if (context.ProgressReport != null)
                {
                    onBytesConsumed = n =>
                    {
                        consumed += n;
                        var percent = totalBytes > 0 ? (int)Math.Min(100L, consumed * 100L / totalBytes) : 0;
                        if (percent == lastPercent) return;
                        lastPercent = percent;
                        context.ProgressReport(percent, 100,
                            $"正在还原 {percent}%（{FormatBytes(consumed)} / {FormatBytes(totalBytes)}）");
                    };
                }

                using (var reader = new StreamReader(context.ArtifactPath, Encoding.UTF8, true, 65536))
                using (var connection = new MySqlConnection(BuildConnectionString()))
                {
                    await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
                    context.Logger?.LogInformation(
                        "MySQL 纯托管还原开始：{Database}，制品 {Bytes} 字节，覆盖模式={Overwrite}",
                        _options.Database, totalBytes, context.Overwrite);
                    context.ProgressReport?.Invoke(0, 100, "正在连接数据库并准备还原…");

                    // 流式切分：整份脚本不再整体驻留内存，逐条执行并按已处理字节上报真实进度。
                    foreach (var statement in SqlScriptSplitter.Enumerate(reader, onBytesConsumed))
                    {
                        cancellationToken.ThrowIfCancellationRequested();

                        // 兼容不含 DROP 前缀的旧制品：覆盖模式下先删除同名对象，保证重复还原不会
                        // 因 "Table 'xxx' already exists" 失败。备份脚本本身保持不含破坏性 DROP。
                        if (context.Overwrite)
                        {
                            var drop = SqlObjectDropper.BuildDropIfExists(statement);
                            if (drop != null)
                                await ExecuteNonQueryAsync(connection, drop, cancellationToken).ConfigureAwait(false);
                        }

                        await ExecuteNonQueryAsync(connection, statement, cancellationToken).ConfigureAwait(false);
                        executed++;
                    }

                    context.ProgressReport?.Invoke(100, 100, $"还原完成，共执行 {executed} 条语句");
                }

                context.Logger?.LogInformation("已还原 MySQL 数据库：{Database}，共 {Count} 条语句", _options.Database, executed);
                return RestoreResult.Ok($"数据库 {_options.Database} 已还原（共 {executed} 条语句）");
            }
            catch (Exception ex)
            {
                context.Logger?.LogError(ex, "MySQL 纯托管还原失败");
                var message = ex.Message;
                if (!context.Overwrite && !string.IsNullOrEmpty(message) &&
                    message.IndexOf("already exists", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    message += "（目标对象已存在，请在还原请求中启用 overwrite=true 以覆盖）";
                }
                return RestoreResult.Fail(message, ex);
            }
        }

        private string BuildConnectionString()
        {
            var builder = new MySqlConnectionStringBuilder
            {
                Server = _options.Host,
                Port = (uint)_options.Port,
                UserID = _options.User,
                Database = _options.Database,
                DefaultCommandTimeout = (uint)(_options.TimeoutSeconds > 0 ? _options.TimeoutSeconds : 3600),
                AllowUserVariables = true
            };
            if (!string.IsNullOrEmpty(_options.Password)) builder.Password = _options.Password;
            return builder.ConnectionString;
        }

        private async Task WriteHeaderAsync(StreamWriter writer, CancellationToken ct)
        {
            await writer.WriteLineAsync("-- YP.Ops MySQL managed backup").ConfigureAwait(false);
            await writer.WriteLineAsync("-- database: " + _options.Database).ConfigureAwait(false);
            await writer.WriteLineAsync("-- created: " + DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture)).ConfigureAwait(false);
            await writer.WriteLineAsync("SET FOREIGN_KEY_CHECKS=0;").ConfigureAwait(false);
            await writer.WriteLineAsync("SET NAMES utf8mb4;").ConfigureAwait(false);
        }

        private async Task WriteTableAsync(MySqlConnection connection, StreamWriter writer, string table, CancellationToken ct)
        {
            await WriteCreateAsync(connection, writer, $"SHOW CREATE TABLE {QuoteIdentifier(table)}", table, ct).ConfigureAwait(false);

            using (var command = new MySqlCommand($"SELECT * FROM {QuoteIdentifier(table)}", connection))
            using (var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false))
            {
                var columns = new List<string>();
                for (var i = 0; i < reader.FieldCount; i++) columns.Add(QuoteIdentifier(reader.GetName(i)));

                var batchSize = _options.BatchSize > 0 ? _options.BatchSize : DefaultBatchSize;
                var rowCount = 0;
                var first = true;
                var columnList = "(" + string.Join(",", columns) + ")";

                while (await reader.ReadAsync(ct).ConfigureAwait(false))
                {
                    if (first)
                    {
                        await writer.WriteLineAsync($"INSERT INTO {QuoteIdentifier(table)} {columnList} VALUES").ConfigureAwait(false);
                        first = false;
                    }

                    var values = new string[reader.FieldCount];
                    for (var i = 0; i < reader.FieldCount; i++)
                    {
                        values[i] = FormatValue(reader, i);
                    }
                    await writer.WriteLineAsync((rowCount == 0 ? " " : ",") + "(" + string.Join(",", values) + ")").ConfigureAwait(false);

                    rowCount++;
                    if (rowCount >= batchSize)
                    {
                        await writer.WriteLineAsync(";").ConfigureAwait(false);
                        first = true;
                        rowCount = 0;
                    }
                }

                if (!first) await writer.WriteLineAsync(";").ConfigureAwait(false);
            }
        }

        private async Task WriteCreateAsync(MySqlConnection connection, StreamWriter writer, string sql, string label, CancellationToken ct, bool useDelimiter = false)
        {
            using (var command = new MySqlCommand(sql, connection))
            using (var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false))
            {
                if (!await reader.ReadAsync(ct).ConfigureAwait(false)) return;

                // SHOW CREATE 各对象的 DDL 列名不同：Create Table / Create View /
                // SQL Original Statement / Create Procedure。只取字符串列，避开
                // SHOW CREATE TRIGGER 返回的 Created(DateTime) 列。
                string definition = null;
                for (var i = 0; i < reader.FieldCount; i++)
                {
                    var column = reader.GetName(i) ?? string.Empty;
                    if (reader.IsDBNull(i)) continue;
                    var value = reader.GetValue(i) as string;
                    if (string.IsNullOrEmpty(value)) continue;
                    if (column.Equals("Created", StringComparison.OrdinalIgnoreCase)) continue;
                    if (column.IndexOf("Create", StringComparison.OrdinalIgnoreCase) < 0 &&
                        column.IndexOf("Statement", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    definition = value;
                    break;
                }
                if (definition == null) return;

                await writer.WriteLineAsync($"-- {label}").ConfigureAwait(false);
                if (useDelimiter)
                {
                    await writer.WriteLineAsync("DELIMITER $$").ConfigureAwait(false);
                    await writer.WriteLineAsync(definition.TrimEnd().TrimEnd(';') + ";$$").ConfigureAwait(false);
                    await writer.WriteLineAsync("DELIMITER ;").ConfigureAwait(false);
                }
                else
                {
                    await writer.WriteLineAsync(definition.TrimEnd().TrimEnd(';') + ";").ConfigureAwait(false);
                }
                await writer.WriteLineAsync().ConfigureAwait(false);
            }
        }

        private async Task WriteRoutinesAsync(MySqlConnection connection, StreamWriter writer, string routineType, CancellationToken ct)
        {
            var names = await QueryStringsAsync(connection,
                $"SELECT ROUTINE_NAME FROM information_schema.ROUTINES WHERE ROUTINE_SCHEMA = DATABASE() AND ROUTINE_TYPE = '{routineType}' ORDER BY ROUTINE_NAME",
                ct).ConfigureAwait(false);

            foreach (var name in names)
            {
                using (var command = new MySqlCommand($"SHOW CREATE {routineType} {QuoteIdentifier(name)}", connection))
                using (var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false))
                {
                    if (!await reader.ReadAsync(ct).ConfigureAwait(false)) continue;

                    // 定位 Create Procedure / Create Function 列；最后一列通常是
                    // Database Collation，不能直接用 GetString(FieldCount - 1)。
                    string definition = null;
                    for (var i = 0; i < reader.FieldCount; i++)
                    {
                        var column = reader.GetName(i) ?? string.Empty;
                        if (reader.IsDBNull(i)) continue;
                        var value = reader.GetValue(i) as string;
                        if (string.IsNullOrEmpty(value)) continue;
                        if (column.IndexOf("Create", StringComparison.OrdinalIgnoreCase) < 0 ||
                            column.Equals("Created", StringComparison.OrdinalIgnoreCase)) continue;
                        definition = value;
                        break;
                    }
                    if (definition == null) continue;

                    await writer.WriteLineAsync($"-- {routineType} {name}").ConfigureAwait(false);
                    await writer.WriteLineAsync("DELIMITER $$").ConfigureAwait(false);
                    await writer.WriteLineAsync(definition.TrimEnd().TrimEnd(';') + ";$$").ConfigureAwait(false);
                    await writer.WriteLineAsync("DELIMITER ;").ConfigureAwait(false);
                    await writer.WriteLineAsync().ConfigureAwait(false);
                }
            }
        }

        private static async Task<List<string>> QueryStringsAsync(MySqlConnection connection, string sql, CancellationToken ct)
        {
            var result = new List<string>();
            using (var command = new MySqlCommand(sql, connection))
            using (var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false))
            {
                while (await reader.ReadAsync(ct).ConfigureAwait(false))
                {
                    if (!reader.IsDBNull(0)) result.Add(reader.GetString(0));
                }
            }
            return result;
        }

        private static async Task ExecuteNonQueryAsync(MySqlConnection connection, string sql, CancellationToken ct)
        {
            using (var command = new MySqlCommand(sql, connection))
            {
                await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }
        }

        private static string FormatBytes(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024L * 1024)
                return (bytes / 1024.0).ToString("F1", CultureInfo.InvariantCulture) + " KB";
            return (bytes / (1024.0 * 1024)).ToString("F1", CultureInfo.InvariantCulture) + " MB";
        }

        private static string FormatValue(MySqlDataReader reader, int index)
        {
            if (reader.IsDBNull(index)) return "NULL";

            var type = reader.GetFieldType(index);
            if (type == typeof(byte[]))
            {
                var bytes = (byte[])reader.GetValue(index);
                return "0x" + BitConverter.ToString(bytes).Replace("-", string.Empty);
            }
            if (type == typeof(bool)) return reader.GetBoolean(index) ? "1" : "0";
            if (type == typeof(DateTime)) return "'" + reader.GetDateTime(index).ToString("yyyy-MM-dd HH:mm:ss.ffffff", CultureInfo.InvariantCulture) + "'";
            if (type == typeof(DateTimeOffset)) return "'" + reader.GetDateTimeOffset(index).UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.ffffff", CultureInfo.InvariantCulture) + "'";
            if (type == typeof(TimeSpan)) return "'" + reader.GetTimeSpan(index).ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture) + "'";
            if (type == typeof(Guid)) return "'" + reader.GetGuid(index).ToString("D", CultureInfo.InvariantCulture) + "'";
            if (typeof(IConvertible).IsAssignableFrom(type) && type != typeof(string))
            {
                return Convert.ToString(reader.GetValue(index), CultureInfo.InvariantCulture) ?? "NULL";
            }

            return "'" + EscapeString(reader.GetValue(index).ToString() ?? string.Empty) + "'";
        }

        private static string EscapeString(string value)
        {
            return value
                .Replace("\\", "\\\\")
                .Replace("'", "\\'")
                .Replace("\r", "\\r")
                .Replace("\n", "\\n")
                .Replace("\0", "\\0")
                .Replace("\u001a", "\\Z");
        }

        private static string QuoteIdentifier(string name)
        {
            return "`" + (name ?? string.Empty).Replace("`", "``") + "`";
        }
    }
}
