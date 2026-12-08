using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using YP.Ops.Core.Abstractions;
using YP.Ops.Core.Models;
using YP.Ops.Helpers;

namespace YP.Ops.Providers.PostgreSql
{
    /// <summary>通过 pg_dump / pg_restore（或 psql）实现 PostgreSQL 逻辑备份与还原。</summary>
    public class PostgreSqlBackupProvider : IOpsBackupProvider
    {
        private readonly PostgreSqlBackupOptions _options;

        public PostgreSqlBackupProvider(PostgreSqlBackupOptions options)
        {
            _options = options ?? throw new ArgumentNullException(nameof(options));
            if (string.IsNullOrWhiteSpace(_options.Database)) throw new ArgumentException("数据库名不能为空", nameof(options));
        }

        public string Name => "PostgreSQL";

        public BackupKind Kind => BackupKind.Database;

        public async Task<BackupResult> BackupAsync(BackupContext context, CancellationToken cancellationToken = default)
        {
            try
            {
                var database = GetDatabase(context);
                var work = string.IsNullOrEmpty(context.WorkingDirectory) ? Path.GetTempPath() : context.WorkingDirectory;
                PathHelper.EnsureDirectory(work);
                var extension = _options.Format == PgDumpFormat.Custom ? "dump" : "sql";
                var file = Path.Combine(work, $"{PathHelper.SanitizeFileName(database)}-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}.{extension}");
                var formatFlag = _options.Format == PgDumpFormat.Custom ? "-Fc" : "-Fp";

                var args = $"--host={Quote(_options.Host)} --port={_options.Port} --username={Quote(_options.User)} " +
                           $"--dbname={Quote(database)} {formatFlag} --file={Quote(file)} {_options.AdditionalDumpArguments}";

                context.Logger?.LogInformation("PostgreSQL 备份开始：{Database} ({Format})", database, _options.Format);
                var result = await ProcessRunner.RunAsync(
                    _options.PgDumpPath, args, _options.TimeoutSeconds,
                    environment: EnvironmentVariables(), cancellationToken: cancellationToken).ConfigureAwait(false);

                if (!result.Success)
                    throw new InvalidOperationException($"pg_dump 失败（退出码 {result.ExitCode}）：{result.StandardError}");

                var checksum = ChecksumHelper.ComputeSha256(file);
                var backup = BackupResult.Ok(file, ArtifactFormat.File, new FileInfo(file).Length, checksum);
                backup.Metadata["Database"] = database;
                backup.Metadata["Format"] = _options.Format.ToString();
                return backup;
            }
            catch (Exception ex)
            {
                context.Logger?.LogError(ex, "PostgreSQL 备份失败");
                return BackupResult.Fail(ex.Message, ex);
            }
        }

        public async Task<RestoreResult> RestoreAsync(RestoreContext context, CancellationToken cancellationToken = default)
        {
            try
            {
                var database = Get(context, "Database") ?? _options.Database;
                var format = _options.Format;
                if (context.Parameters != null &&
                    context.Parameters.TryGetValue("Format", out var formatText) &&
                    Enum.TryParse<PgDumpFormat>(formatText, true, out var parsed))
                {
                    format = parsed;
                }

                string executable;
                string args;
                if (format == PgDumpFormat.Custom)
                {
                    executable = _options.PgRestorePath;
                    args = $"--host={Quote(_options.Host)} --port={_options.Port} --username={Quote(_options.User)} " +
                           $"--dbname={Quote(database)} --clean --if-exists --no-owner {_options.AdditionalRestoreArguments} {Quote(context.ArtifactPath)}";
                }
                else
                {
                    executable = _options.PsqlPath;
                    args = $"--host={Quote(_options.Host)} --port={_options.Port} --username={Quote(_options.User)} " +
                           $"--dbname={Quote(database)} --file={Quote(context.ArtifactPath)} {_options.AdditionalRestoreArguments}";
                }

                context.Logger?.LogWarning("即将还原 PostgreSQL 数据库 {Database}", database);
                var result = await ProcessRunner.RunAsync(
                    executable, args, _options.TimeoutSeconds,
                    environment: EnvironmentVariables(), cancellationToken: cancellationToken).ConfigureAwait(false);

                if (!result.Success)
                    throw new InvalidOperationException($"还原失败（退出码 {result.ExitCode}）：{result.StandardError}");

                return RestoreResult.Ok($"数据库 {database} 已还原");
            }
            catch (Exception ex)
            {
                context.Logger?.LogError(ex, "PostgreSQL 还原失败");
                return RestoreResult.Fail(ex.Message, ex);
            }
        }

        private IDictionary<string, string> EnvironmentVariables()
        {
            return new Dictionary<string, string> { ["PGPASSWORD"] = _options.Password ?? string.Empty };
        }

        private string GetDatabase(BackupContext context)
        {
            if (context.Parameters != null && context.Parameters.TryGetValue("Database", out var value) && !string.IsNullOrWhiteSpace(value))
                return value;
            return _options.Database;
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
