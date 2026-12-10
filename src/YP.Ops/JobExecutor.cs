using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using YP.Ops.Core.Abstractions;
using YP.Ops.Core.Models;
using YP.Ops.Helpers;
using YP.Ops.Options;

namespace YP.Ops
{
    /// <summary>作业编排：加锁 → 调用提供者 → 归档 → 保留清理 → 记录 → 通知。</summary>
    public class JobExecutor
    {
        // 大库（数百 MB）逻辑还原可能超过 1 小时；旧默认值 3600 秒会把正常还原
        // 误判为超时并报出含糊的 "The operation was canceled."。
        private const int DefaultTimeoutSeconds = 14400;

        private readonly IBackupStore _store;
        private readonly IRetentionPolicy _retention;
        private readonly IExecutionLog _executionLog;
        private readonly IJobLock _jobLock;
        private readonly IOpsNotifier _notifier;
        private readonly OpsOptions _options;
        private readonly ILoggerFactory _loggerFactory;
        private readonly ILogger<JobExecutor> _logger;

        public JobExecutor(
            IBackupStore store,
            IRetentionPolicy retention,
            IExecutionLog executionLog,
            IJobLock jobLock,
            IOpsNotifier notifier,
            OpsOptions options,
            ILoggerFactory loggerFactory)
        {
            _store = store;
            _retention = retention;
            _executionLog = executionLog;
            _jobLock = jobLock;
            _notifier = notifier;
            _options = options;
            _loggerFactory = loggerFactory;
            _logger = loggerFactory.CreateLogger<JobExecutor>();
        }

        public async Task<BackupExecution> BackupAsync(OpsJobDefinition job, TriggerKind trigger, CancellationToken cancellationToken = default)
        {
            var record = NewRecord(job, OperationKind.Backup, trigger);
            var lease = await _jobLock.AcquireAsync(job.Name, cancellationToken).ConfigureAwait(false);
            if (lease == null)
            {
                record.Status = ExecutionStatus.Skipped;
                record.Message = "同一作业正在执行，跳过本次触发";
                OpsProgressStore.Start(job.Name, "Backup", record.Message);
                OpsProgressStore.Finish(job.Name, false, record.Message);
                await FinishAsync(record, null, cancellationToken).ConfigureAwait(false);
                return new BackupExecution { JobName = job.Name, Message = record.Message, Record = record };
            }

            string temporaryArtifact = null;
            var succeeded = false;
            var finalMessage = string.Empty;
            var timeoutSeconds = job.TimeoutSeconds > 0 ? job.TimeoutSeconds : DefaultTimeoutSeconds;
            var timedOut = false;
            OpsProgressStore.Start(job.Name, "Backup", "正在准备备份…");
            try
            {
                using (var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                using (linked.Token.Register(() =>
                {
                    if (!cancellationToken.IsCancellationRequested) timedOut = true;
                }))
                {
                    linked.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));

                    var context = new BackupContext
                    {
                        JobName = job.Name,
                        Parameters = new Dictionary<string, string>(job.Parameters),
                        WorkingDirectory = GetWorkingDirectory(),
                        Trigger = trigger,
                        TriggeredAtUtc = DateTimeOffset.UtcNow,
                        Logger = _loggerFactory.CreateLogger(job.Name),
                        ProgressReport = (done, total, message) =>
                            OpsProgressStore.Update(job.Name, done, total, message)
                    };

                    var result = await job.Provider.BackupAsync(context, linked.Token).ConfigureAwait(false);
                    if (result == null || !result.Success)
                        throw new InvalidOperationException(result?.ErrorMessage ?? "备份提供者返回失败结果");

                    temporaryArtifact = result.ArtifactPath;

                    var artifact = await _store.SaveAsync(result, job.Name, linked.Token).ConfigureAwait(false);
                    record.ArtifactId = artifact.Id;

                    var all = await _store.ListAsync(job.Name, linked.Token).ConfigureAwait(false);
                    await _retention.ApplyAsync(job.Name, all, linked.Token).ConfigureAwait(false);

                    record.Message = $"备份成功，制品 {artifact.Id}（{artifact.SizeBytes} 字节）";
                    succeeded = true;
                    finalMessage = record.Message;
                    return new BackupExecution
                    {
                        Success = true,
                        JobName = job.Name,
                        ArtifactId = artifact.Id,
                        Message = record.Message,
                        Record = record
                    };
                }
            }
            catch (Exception ex)
            {
                var message = timedOut
                    ? $"作业执行超时（超过 {timeoutSeconds} 秒）已被取消；请检查数据库性能或增大 TimeoutSeconds。原始信息：{ex.Message}"
                    : ex.Message;
                record.Status = ExecutionStatus.Failed;
                record.Message = message;
                record.Error = ex.ToString();
                finalMessage = message;
                _logger.LogError(0, ex, "作业 {JobName} 备份失败", job.Name);
                return new BackupExecution { JobName = job.Name, Message = message, Error = ex, Record = record };
            }
            finally
            {
                OpsProgressStore.Finish(job.Name, succeeded, finalMessage);
                CleanupTemporary(temporaryArtifact);
                lease.Dispose();
                await FinishAsync(record, job.Name, CancellationToken.None).ConfigureAwait(false);
            }
        }

        public async Task<RestoreExecution> RestoreAsync(OpsJobDefinition job, string artifactId, bool overwrite, CancellationToken cancellationToken = default)
        {
            var record = NewRecord(job, OperationKind.Restore, TriggerKind.Manual);
            var lease = await _jobLock.AcquireAsync(job.Name, cancellationToken).ConfigureAwait(false);
            if (lease == null)
            {
                record.Status = ExecutionStatus.Skipped;
                record.Message = "同一作业正在执行，跳过本次还原";
                OpsProgressStore.Start(job.Name, "Restore", record.Message);
                OpsProgressStore.Finish(job.Name, false, record.Message);
                await FinishAsync(record, null, cancellationToken).ConfigureAwait(false);
                return new RestoreExecution { JobName = job.Name, Message = record.Message, Record = record };
            }

            var succeeded = false;
            var finalMessage = string.Empty;
            var timeoutSeconds = job.TimeoutSeconds > 0 ? job.TimeoutSeconds : DefaultTimeoutSeconds;
            var timedOut = false;
            OpsProgressStore.Start(job.Name, "Restore", "正在读取备份制品…");
            try
            {
                using (var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                using (linked.Token.Register(() =>
                {
                    if (!cancellationToken.IsCancellationRequested) timedOut = true;
                }))
                {
                    linked.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));

                    var artifact = await _store.GetAsync(artifactId, linked.Token).ConfigureAwait(false);
                    if (artifact == null) throw new FileNotFoundException($"未找到备份制品 {artifactId}");
                    if (!string.Equals(artifact.JobName, job.Name, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException($"制品 {artifactId} 不属于作业 {job.Name}");

                    var path = await _store.GetLocalPathAsync(artifactId, linked.Token).ConfigureAwait(false);
                    if (!ChecksumHelper.Verify(path, artifact.ChecksumSha256))
                        throw new InvalidDataException($"制品 {artifactId} 校验和不一致，已拒绝还原");

                    var parameters = new Dictionary<string, string>(job.Parameters);
                    foreach (var kv in artifact.Metadata ?? new Dictionary<string, string>())
                    {
                        parameters[kv.Key] = kv.Value;
                    }
                    parameters["ArtifactId"] = artifact.Id;
                    parameters["ArtifactChecksum"] = artifact.ChecksumSha256;

                    var context = new RestoreContext
                    {
                        JobName = job.Name,
                        ArtifactPath = path,
                        ArtifactFormat = artifact.Format,
                        Parameters = parameters,
                        Overwrite = overwrite,
                        RequestedAtUtc = DateTimeOffset.UtcNow,
                        Logger = _loggerFactory.CreateLogger(job.Name),
                        ProgressReport = (done, total, message) =>
                            OpsProgressStore.Update(job.Name, done, total, message)
                    };

                    var result = await job.Provider.RestoreAsync(context, linked.Token).ConfigureAwait(false);
                    if (result == null || !result.Success)
                        throw new InvalidOperationException(result?.Message ?? "还原提供者返回失败结果");

                    record.ArtifactId = artifactId;
                    record.Message = result.Message ?? "还原成功";
                    succeeded = true;
                    finalMessage = record.Message;
                    return new RestoreExecution
                    {
                        Success = true,
                        JobName = job.Name,
                        ArtifactId = artifactId,
                        Message = record.Message,
                        Record = record
                    };
                }
            }
            catch (Exception ex)
            {
                var message = timedOut
                    ? $"作业执行超时（超过 {timeoutSeconds} 秒）已被取消；请检查数据库性能或增大 TimeoutSeconds。原始信息：{ex.Message}"
                    : ex.Message;
                record.Status = ExecutionStatus.Failed;
                record.Message = message;
                record.Error = ex.ToString();
                record.ArtifactId = artifactId;
                finalMessage = message;
                _logger.LogError(0, ex, "作业 {JobName} 还原失败", job.Name);
                return new RestoreExecution { JobName = job.Name, ArtifactId = artifactId, Message = message, Error = ex, Record = record };
            }
            finally
            {
                OpsProgressStore.Finish(job.Name, succeeded, finalMessage);
                lease.Dispose();
                await FinishAsync(record, job.Name, CancellationToken.None).ConfigureAwait(false);
            }
        }

        private string GetWorkingDirectory()
        {
            var path = Path.Combine(PathHelper.ResolveRoot(_options), ".work");
            PathHelper.EnsureDirectory(path);
            return path;
        }

        private static void CleanupTemporary(string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            if (Directory.Exists(path)) PathHelper.SafeDeleteDirectory(path);
            else PathHelper.SafeDeleteFile(path);
        }

        private static ExecutionRecord NewRecord(OpsJobDefinition job, OperationKind operation, TriggerKind trigger)
        {
            return new ExecutionRecord
            {
                Id = Guid.NewGuid().ToString("N"),
                JobName = job.Name,
                Operation = operation,
                Trigger = trigger,
                Status = ExecutionStatus.Succeeded,
                StartUtc = DateTimeOffset.UtcNow
            };
        }

        private async Task FinishAsync(ExecutionRecord record, string jobName, CancellationToken cancellationToken)
        {
            record.EndUtc = DateTimeOffset.UtcNow;
            record.DurationMs = (long)(record.EndUtc - record.StartUtc).TotalMilliseconds;

            await _executionLog.WriteAsync(record, cancellationToken).ConfigureAwait(false);

            if (record.Status == ExecutionStatus.Failed && !string.IsNullOrEmpty(jobName))
            {
                try
                {
                    await _notifier.NotifyAsync(new OpsNotification
                    {
                        JobName = jobName,
                        Status = record.Status,
                        Message = record.Message,
                        Error = string.IsNullOrEmpty(record.Error) ? null : new Exception(record.Error),
                        OccurredAtUtc = DateTimeOffset.UtcNow
                    }, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception notifyError)
                {
                    _logger.LogWarning(0, notifyError, "通知发送失败");
                }
            }
        }
    }
}
