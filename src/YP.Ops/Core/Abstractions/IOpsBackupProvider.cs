using System.Threading;
using System.Threading.Tasks;
using YP.Ops.Core.Models;

namespace YP.Ops.Core.Abstractions
{
    /// <summary>
    /// 备份/还原能力提供者。提供者只负责产出临时制品与执行还原，不负责归档与清理。
    /// </summary>
    public interface IOpsBackupProvider
    {
        /// <summary>提供者显示名称。</summary>
        string Name { get; }

        /// <summary>制品类别。</summary>
        BackupKind Kind { get; }

        /// <summary>执行一次备份，返回临时制品信息。</summary>
        Task<BackupResult> BackupAsync(BackupContext context, CancellationToken cancellationToken = default);

        /// <summary>从归档制品执行一次还原。</summary>
        Task<RestoreResult> RestoreAsync(RestoreContext context, CancellationToken cancellationToken = default);
    }
}
