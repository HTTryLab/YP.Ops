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
                        foreach (var table in tables)
                        {
                            await WriteTableAsync(connection, writer, table, cancellationToken).ConfigureAwait(false);
                        }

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
                                await WriteCreateAsync(connection, writer, $"SHOW CREATE TRIGGER {QuoteIdentifier(trigger)}", trigger, cancellationToken).ConfigureAwait(false);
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
            try
            {
                if (!File.Exists(context.ArtifactPath)) throw new FileNotFoundException("备份制品不存在", context.ArtifactPath);
                string script;
                using (var reader = new StreamReader(context.ArtifactPath, Encoding.UTF8, true))
                {
                    script = await reader.ReadToEndAsync().ConfigureAwait(false);
                }

                using (var connection = new MySqlConnection(BuildConnectionString()))
                {
                    await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
                    var statements = SqlScriptSplitter.Split(script);
                    context.Logger?.LogInformation("MySQL 纯托管还原：共 {Count} 条语句", statements.Count);

                    foreach (var statement in statements)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        await ExecuteNonQueryAsync(connection, statement, cancellationToken).ConfigureAwait(false);
                    }
                }

                context.Logger?.LogWarning("已还原 MySQL 数据库：{Database}", _options.Database);
                return RestoreResult.Ok($"数据库 {_options.Database} 已还原");
            }
            catch (Exception ex)
            {
                context.Logger?.LogError(ex, "MySQL 纯托管还原失败");
                return RestoreResult.Fail(ex.Message, ex);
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

        private async Task WriteCreateAsync(MySqlConnection connection, StreamWriter writer, string sql, string label, CancellationToken ct)
        {
            using (var command = new MySqlCommand(sql, connection))
            using (var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false))
            {
                if (!await reader.ReadAsync(ct).ConfigureAwait(false)) return;
                for (var i = reader.FieldCount - 1; i >= 0; i--)
                {
                    var name = reader.GetName(i);
                    if (name.IndexOf("Create", StringComparison.OrdinalIgnoreCase) >= 0 && !reader.IsDBNull(i))
                    {
                        await writer.WriteLineAsync($"-- {label}").ConfigureAwait(false);
                        await writer.WriteLineAsync(reader.GetString(i).TrimEnd().TrimEnd(';') + ";").ConfigureAwait(false);
                        await writer.WriteLineAsync().ConfigureAwait(false);
                        return;
                    }
                }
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
                    var value = reader.GetString(reader.FieldCount - 1);
                    await writer.WriteLineAsync($"-- {routineType} {name}").ConfigureAwait(false);
                    await writer.WriteLineAsync("DELIMITER $$").ConfigureAwait(false);
                    await writer.WriteLineAsync(value.TrimEnd().TrimEnd(';') + ";$$").ConfigureAwait(false);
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
