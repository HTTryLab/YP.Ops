using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using YP.Ops.Core.Abstractions;
using YP.Ops.Core.Models;
using YP.Ops.Helpers;

namespace YP.Ops.Providers.MySql
{
    /// <summary>通过 mysqldump / mysql 客户端实现 MySQL 逻辑备份与还原。</summary>
    public class MySqlBackupProvider : IOpsBackupProvider
    {
        private readonly MySqlBackupOptions _options;

        public MySqlBackupProvider(MySqlBackupOptions options)
        {
            _options = options ?? throw new ArgumentNullException(nameof(options));
            if (string.IsNullOrWhiteSpace(_options.Database)) throw new ArgumentException("数据库名不能为空", nameof(options));
        }

        public string Name => "MySQL";

        public BackupKind Kind => BackupKind.Database;

        public async Task<BackupResult> BackupAsync(BackupContext context, CancellationToken cancellationToken = default)
        {
            var defaultsFile = string.Empty;
            try
            {
                var database = GetDatabase(context);
                var work = string.IsNullOrEmpty(context.WorkingDirectory) ? Path.GetTempPath() : context.WorkingDirectory;
                PathHelper.EnsureDirectory(work);
                defaultsFile = WriteDefaultsFile(work);
                var sqlFile = Path.Combine(work, $"{PathHelper.SanitizeFileName(database)}-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}.sql");

                var args = $"--defaults-extra-file={Quote(defaultsFile)} --host={Quote(_options.Host)} --port={_options.Port} --user={Quote(_options.User)} " +
                           "--single-transaction --routines --triggers --hex-blob " +
                           $"{_options.AdditionalDumpArguments} {Quote(database)}";

                context.Logger?.LogInformation("MySQL 备份开始：{Database}", database);
                var result = await ProcessRunner.RunAsync(
                    _options.MysqldumpPath, args, _options.TimeoutSeconds,
                    stdinFilePath: null, stdoutFilePath: sqlFile, cancellationToken: cancellationToken).ConfigureAwait(false);

                if (!result.Success)
                    throw new InvalidOperationException($"mysqldump 失败（退出码 {result.ExitCode}）：{result.StandardError}");

                var checksum = ChecksumHelper.ComputeSha256(sqlFile);
                var backup = BackupResult.Ok(sqlFile, ArtifactFormat.File, new FileInfo(sqlFile).Length, checksum);
                backup.Metadata["Database"] = database;
                return backup;
            }
            catch (Exception ex)
            {
                context.Logger?.LogError(ex, "MySQL 备份失败");
                return BackupResult.Fail(ex.Message, ex);
            }
            finally
            {
                PathHelper.SafeDeleteFile(defaultsFile);
            }
        }

        public async Task<RestoreResult> RestoreAsync(RestoreContext context, CancellationToken cancellationToken = default)
        {
            var defaultsFile = string.Empty;
            try
            {
                var database = Get(context, "Database") ?? _options.Database;
                var work = Path.GetDirectoryName(context.ArtifactPath);
                defaultsFile = WriteDefaultsFile(string.IsNullOrEmpty(work) ? Path.GetTempPath() : work);

                var args = $"--defaults-extra-file={Quote(defaultsFile)} --host={Quote(_options.Host)} --port={_options.Port} " +
                           $"--user={Quote(_options.User)} --database={Quote(database)} {_options.AdditionalRestoreArguments}";

                context.Logger?.LogWarning("即将还原 MySQL 数据库 {Database}", database);
                var result = await ProcessRunner.RunAsync(
                    _options.MysqlPath, args, _options.TimeoutSeconds,
                    stdinFilePath: context.ArtifactPath, cancellationToken: cancellationToken).ConfigureAwait(false);

                if (!result.Success)
                    throw new InvalidOperationException($"mysql 还原失败（退出码 {result.ExitCode}）：{result.StandardError}");

                return RestoreResult.Ok($"数据库 {database} 已还原");
            }
            catch (Exception ex)
            {
                context.Logger?.LogError(ex, "MySQL 还原失败");
                return RestoreResult.Fail(ex.Message, ex);
            }
            finally
            {
                PathHelper.SafeDeleteFile(defaultsFile);
            }
        }

        private string GetDatabase(BackupContext context)
        {
            if (context.Parameters != null && context.Parameters.TryGetValue("Database", out var value) && !string.IsNullOrWhiteSpace(value))
                return value;
            return _options.Database;
        }

        private string WriteDefaultsFile(string directory)
        {
            var path = Path.Combine(directory, "my-" + Guid.NewGuid().ToString("N") + ".cnf");
            var content = new StringBuilder()
                .AppendLine("[client]")
                .AppendLine("user=" + _options.User)
                .AppendLine("password=" + (_options.Password ?? string.Empty))
                .ToString();
            File.WriteAllText(path, content, new UTF8Encoding(false));
            return path;
        }

        private static string Get(RestoreContext context, string key)
        {
            return context.Parameters != null && context.Parameters.TryGetValue(key, out var value) ? value : null;
        }

        private static string Quote(string value)
        {
            return "\"" + (value ?? string.Empty).Replace("\"", "\\\"") + "\"";
        }
    }
}
