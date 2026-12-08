using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using YP.Ops.Core.Models;

namespace YP.Ops.Core.Abstractions
{
    /// <summary>备份制品仓库：归档、索引、读取与删除。</summary>
    public interface IBackupStore
    {
        /// <summary>将提供者产出的临时制品归档，并写入索引。</summary>
        Task<StoredArtifact> SaveAsync(BackupResult result, string jobName, CancellationToken cancellationToken = default);

        /// <summary>按作业列出制品，按创建时间倒序。</summary>
        Task<IReadOnlyList<StoredArtifact>> ListAsync(string jobName, CancellationToken cancellationToken = default);

        /// <summary>按 ID 获取制品元数据。</summary>
        Task<StoredArtifact> GetAsync(string artifactId, CancellationToken cancellationToken = default);

        /// <summary>获取制品在本地文件系统中的实际路径（云存储实现可先下载到本地）。</summary>
        Task<string> GetLocalPathAsync(string artifactId, CancellationToken cancellationToken = default);

        /// <summary>删除制品及其索引项。</summary>
        Task DeleteAsync(string artifactId, CancellationToken cancellationToken = default);
    }
}
