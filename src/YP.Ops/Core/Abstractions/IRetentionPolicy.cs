using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using YP.Ops.Core.Models;

namespace YP.Ops.Core.Abstractions
{
    /// <summary>备份保留策略，决定哪些制品需要被清理。</summary>
    public interface IRetentionPolicy
    {
        Task ApplyAsync(string jobName, IReadOnlyList<StoredArtifact> artifacts, CancellationToken cancellationToken = default);
    }
}
