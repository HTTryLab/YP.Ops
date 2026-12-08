using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using YP.Ops.Core.Abstractions;
using YP.Ops.Core.Models;
using YP.Ops.Helpers;

namespace YP.Ops.Providers.Sqlite
{
    /// <summary>
    /// 通过 SQLite 的 VACUUM INTO 生成一致性副本；还原即替换数据库文件，
    /// 执行前需确保目标数据库没有其他活动连接。
    /// </summary>
    public class SqliteBackupProvider : IOpsBackupProvider
    {
        private readonly SqliteBackupOptions _options;

        public SqliteBackupProvider(SqliteBackupOptions options)
        {
            _options = options ?? throw new ArgumentNullException(nameof(options));
            if (string.IsNullOrWhiteSpace(_options.ConnectionString) && string.IsNullOrWhiteSpace(_options.DatabasePath))
                throw new ArgumentException("请提供 ConnectionString 或 DatabasePath", nameof(options));
        }

        public string Name => "SQLite";

        public BackupKind Kind => BackupKind.Database;

        public async Task<BackupResult> BackupAsync(BackupContext context, CancellationToken cancellationToken = default)
        {
            try
            {
                var source = DatabasePath(context);
                if (!File.Exists(source)) throw new FileNotFoundException("SQLite 数据库文件不存在", source);

                var work = string.IsNullOrEmpty(context.WorkingDirectory) ? Path.GetTempPath() : context.WorkingDirectory;
                PathHelper.EnsureDirectory(work);
                var target = Path.GetFullPath(Path.Combine(work,
                    PathHelper.SanitizeFileName(Path.GetFileNameWithoutExtension(source)) + "-" +
                    DateTimeOffset.UtcNow.ToString("yyyyMMdd-HHmmss") + ".db"));

                var sql = $"VACUUM main INTO {QuoteString(target)}";
                using (var connection = new SqliteConnection(BuildConnectionString(source)))
                {
                    await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
                    using (var command = connection.CreateCommand())
                    {
                        command.CommandText = sql;
                        command.CommandTimeout = _options.CommandTimeoutSeconds > 0 ? _options.CommandTimeoutSeconds : 600;
                        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                    }
                }

                if (!File.Exists(target)) throw new FileNotFoundException("备份文件未生成", target);
                var checksum = ChecksumHelper.ComputeSha256(target);
                var result = BackupResult.Ok(target, ArtifactFormat.File, new FileInfo(target).Length, checksum);
                result.Metadata["DatabasePath"] = source;
                return result;
            }
            catch (Exception ex)
            {
                context.Logger?.LogError(ex, "SQLite 备份失败");
                return BackupResult.Fail(ex.Message, ex);
            }
        }

        public Task<RestoreResult> RestoreAsync(RestoreContext context, CancellationToken cancellationToken = default)
        {
            try
            {
                var target = Get(context, "TargetPath") ?? Get(context, "DatabasePath") ?? _options.DatabasePath ?? ResolveFromConnectionString();
                target = Path.GetFullPath(target);
                if (!File.Exists(context.ArtifactPath)) throw new FileNotFoundException("备份制品不存在", context.ArtifactPath);
                if (File.Exists(target) && !context.Overwrite)
                    throw new InvalidOperationException("目标数据库已存在；还原必须显式设置 overwrite=true");

                PathHelper.EnsureDirectory(Path.GetDirectoryName(target));
                if (File.Exists(target) && _options.BackupTargetBeforeRestore)
                {
                    var backup = target + ".bak-" + DateTimeOffset.UtcNow.ToString("yyyyMMdd-HHmmss");
                    File.Copy(target, backup, true);
                    context.Logger?.LogInformation("已备份现有数据库到 {Backup}", backup);
                }

                File.Copy(context.ArtifactPath, target, true);
                context.Logger?.LogWarning("已还原 SQLite 数据库：{Target}", target);
                return Task.FromResult(RestoreResult.Ok($"数据库已还原到 {target}"));
            }
            catch (Exception ex)
            {
                context.Logger?.LogError(ex, "SQLite 还原失败");
                return Task.FromResult(RestoreResult.Fail(ex.Message, ex));
            }
        }

        private string DatabasePath(BackupContext context)
        {
            if (context.Parameters != null && context.Parameters.TryGetValue("DatabasePath", out var value) && !string.IsNullOrWhiteSpace(value))
                return Path.GetFullPath(value);
            return ResolveFromConnectionString();
        }

        private string ResolveFromConnectionString()
        {
            if (!string.IsNullOrWhiteSpace(_options.DatabasePath))
                return Path.IsPathRooted(_options.DatabasePath)
                    ? Path.GetFullPath(_options.DatabasePath)
                    : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, _options.DatabasePath));

            var builder = new SqliteConnectionStringBuilder(_options.ConnectionString);
            return Path.IsPathRooted(builder.DataSource)
                ? Path.GetFullPath(builder.DataSource)
                : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, builder.DataSource));
        }

        private static string BuildConnectionString(string dataSource)
        {
            return new SqliteConnectionStringBuilder { DataSource = dataSource, Mode = SqliteOpenMode.ReadWrite }.ToString();
        }

        private static string QuoteString(string value)
        {
            return "'" + (value ?? string.Empty).Replace("'", "''") + "'";
        }

        private static string Get(RestoreContext context, string key)
        {
            return context.Parameters != null && context.Parameters.TryGetValue(key, out var value) ? value : null;
        }
    }
}
