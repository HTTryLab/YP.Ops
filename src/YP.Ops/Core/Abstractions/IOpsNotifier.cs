using System.Threading;
using System.Threading.Tasks;
using YP.Ops.Core.Models;

namespace YP.Ops.Core.Abstractions
{
    /// <summary>可选的通知通道；默认实现为空操作。</summary>
    public interface IOpsNotifier
    {
        Task NotifyAsync(OpsNotification notification, CancellationToken cancellationToken = default);
    }
}
