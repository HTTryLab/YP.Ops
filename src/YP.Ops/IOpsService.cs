using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using YP.Ops.Core.Models;

namespace YP.Ops
{
    /// <summary>供业务代码直接调用的运维门面。</summary>
    public interface IOpsService
    {
        IReadOnlyList<OpsJobDefinition> GetJobs();

        Task<BackupExecution> BackupAsync(string jobName, CancellationToken cancellationToken = default);

        Task<RestoreExecution> RestoreAsync(string jobName, string artifactId, bool overwrite = false, CancellationToken cancellationToken = default);

        Task<IReadOnlyList<StoredArtifact>> ListArtifactsAsync(string jobName, CancellationToken cancellationToken = default);

        Task<IReadOnlyList<ExecutionRecord>> GetHistoryAsync(string jobName, int take = 50, CancellationToken cancellationToken = default);
    }
}
