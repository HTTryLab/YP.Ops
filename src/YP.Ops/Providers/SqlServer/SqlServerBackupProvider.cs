using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using YP.Ops.Core.Abstractions;
using YP.Ops.Core.Models;
using YP.Ops.Helpers;

namespace YP.Ops.Providers.SqlServer
{
    /// <summary>通过 T-SQL BACKUP/RESTORE DATABASE 实现 SQL Server 备份与还原。</summary>
    public class SqlServerBackupProvider : IOpsBackupProvider
    {
        private readonly SqlServerBackupOptions _options;

        public SqlServerBackupProvider(SqlServerBackupOptions options)
        {
            _options = options ?? throw new ArgumentNullException(nameof(options));
            if (string.IsNullOrWhiteSpace(_options.ConnectionString)) throw new ArgumentException("SQL Server 连接字符串不能为空", nameof(options));
            if (string.IsNullOrWhiteSpace(_options.Database)) throw new ArgumentException("数据库名不能为空", nameof(options));
        }

        public string Name => "SQL Server";

        public BackupKind Kind => BackupKind.Database;

        public async Task<BackupResult> BackupAsync(BackupContext context, CancellationToken cancellationToken = default)
        {
            try
            {
                var database = GetDatabase(context);
                var work = string.IsNullOrEmpty(context.WorkingDirectory) ? Path.GetTempPath() : context.WorkingDirectory;
                PathHelper.EnsureDirectory(work);
                var stamp = DateTimeOffset.UtcNow.ToString("yyyyMMdd-HHmmss");
                var fileName = $"{PathHelper.SanitizeFileName(database)}-{_options.BackupType}-{stamp}.bak";
                var path = Path.GetFullPath(Path.Combine(work, fileName));

                var with = new List<string> { "FORMAT", "INIT", "SKIP", "NOREWIND", "NOUNLOAD" };
                if (_options.BackupType == SqlBackupType.Full && _options.UseCompression) with.Add("COMPRESSION");
                if (_options.BackupType == SqlBackupType.Differential) with.Add("DIFFERENTIAL");
                if (!string.IsNullOrWhiteSpace(_options.AdditionalOptions)) with.Add(_options.AdditionalOptions);

                var verb = _options.BackupType == SqlBackupType.Log ? "LOG" : "DATABASE";
                var sql = $"BACKUP {verb} {QuoteIdentifier(database)} TO DISK = {QuoteString(path)} WITH {string.Join(", ", with)}";

                context.Logger?.LogInformation("SQL Server 备份开始：{Database} ({Type})", database, _options.BackupType);
                await ExecuteAsync(sql, context.Logger, cancellationToken).ConfigureAwait(false);

                if (!File.Exists(path)) throw new FileNotFoundException("备份命令成功但未找到备份文件", path);
                var checksum = ChecksumHelper.ComputeSha256(path);
                var result = BackupResult.Ok(path, ArtifactFormat.File, new FileInfo(path).Length, checksum);
                result.Metadata["Database"] = database;
                result.Metadata["BackupType"] = _options.BackupType.ToString();
                return result;
            }
            catch (Exception ex)
            {
                context.Logger?.LogError(ex, "SQL Server 备份失败");
                return BackupResult.Fail(ex.Message, ex);
            }
        }

        public async Task<RestoreResult> RestoreAsync(RestoreContext context, CancellationToken cancellationToken = default)
        {
            try
            {
                var database = Get(context, "Database") ?? _options.Database;
                var backupType = _options.BackupType;
                if (context.Parameters != null &&
                    context.Parameters.TryGetValue("BackupType", out var typeText) &&
                    Enum.TryParse<SqlBackupType>(typeText, true, out var parsed))
                {
                    backupType = parsed;
                }

                var with = new List<string>();
                if (_options.ReplaceOnRestore && backupType != SqlBackupType.Log) with.Add("REPLACE");
                with.Add("RECOVERY");
                if (!string.IsNullOrWhiteSpace(_options.AdditionalOptions)) with.Add(_options.AdditionalOptions);

                var verb = backupType == SqlBackupType.Log ? "LOG" : "DATABASE";
                var sql = $"RESTORE {verb} {QuoteIdentifier(database)} FROM DISK = {QuoteString(context.ArtifactPath)} WITH {string.Join(", ", with)}";

                context.Logger?.LogWarning("即将还原 SQL Server 数据库 {Database}，现有连接将被断开", database);
                await ExecuteAsync(sql, context.Logger, cancellationToken).ConfigureAwait(false);
                return RestoreResult.Ok($"数据库 {database} 已还原");
            }
            catch (Exception ex)
            {
                context.Logger?.LogError(ex, "SQL Server 还原失败");
                return RestoreResult.Fail(ex.Message, ex);
            }
        }

        private string GetDatabase(BackupContext context)
        {
            if (context.Parameters != null && context.Parameters.TryGetValue("Database", out var value) && !string.IsNullOrWhiteSpace(value))
                return value;
            return _options.Database;
        }

        private async Task ExecuteAsync(string sql, ILogger logger, CancellationToken cancellationToken)
        {
            logger?.LogDebug("执行 SQL：{Sql}", sql);
            using (var connection = new SqlConnection(_options.ConnectionString))
            using (var command = new SqlCommand(sql, connection))
            {
                command.CommandTimeout = _options.CommandTimeoutSeconds > 0 ? _options.CommandTimeoutSeconds : 3600;
                await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
                await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        private static string Get(RestoreContext context, string key)
        {
            return context.Parameters != null && context.Parameters.TryGetValue(key, out var value) ? value : null;
        }

        private static string QuoteIdentifier(string name)
        {
            return "[" + (name ?? string.Empty).Replace("]", "]]") + "]";
        }

        private static string QuoteString(string value)
        {
            return "N'" + (value ?? string.Empty).Replace("'", "''") + "'";
        }
    }
}
