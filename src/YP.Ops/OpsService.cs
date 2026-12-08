using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using YP.Ops.Core.Abstractions;
using YP.Ops.Core.Models;

namespace YP.Ops
{
    public class OpsService : IOpsService
    {
        private readonly IOpsJobRegistry _registry;
        private readonly JobExecutor _executor;
        private readonly IBackupStore _store;
        private readonly IExecutionLog _executionLog;

        public OpsService(IOpsJobRegistry registry, JobExecutor executor, IBackupStore store, IExecutionLog executionLog)
        {
            _registry = registry;
            _executor = executor;
            _store = store;
            _executionLog = executionLog;
        }

        public IReadOnlyList<OpsJobDefinition> GetJobs() => _registry.Jobs;

        public Task<BackupExecution> BackupAsync(string jobName, CancellationToken cancellationToken = default)
        {
            return _executor.BackupAsync(RequireJob(jobName), TriggerKind.Manual, cancellationToken);
        }

        public Task<RestoreExecution> RestoreAsync(string jobName, string artifactId, bool overwrite = false, CancellationToken cancellationToken = default)
        {
            return _executor.RestoreAsync(RequireJob(jobName), artifactId, overwrite, cancellationToken);
        }

        public Task<IReadOnlyList<StoredArtifact>> ListArtifactsAsync(string jobName, CancellationToken cancellationToken = default)
        {
            RequireJob(jobName);
            return _store.ListAsync(jobName, cancellationToken);
        }

        public Task<IReadOnlyList<ExecutionRecord>> GetHistoryAsync(string jobName, int take = 50, CancellationToken cancellationToken = default)
        {
            RequireJob(jobName);
            return _executionLog.ListAsync(jobName, take, cancellationToken);
        }

        private OpsJobDefinition RequireJob(string jobName)
        {
            var job = _registry.Find(jobName);
            if (job == null) throw new ArgumentException($"未注册的作业：{jobName}", nameof(jobName));
            return job;
        }
    }
}
