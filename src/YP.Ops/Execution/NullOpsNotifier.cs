using System.Threading;
using System.Threading.Tasks;
using YP.Ops.Core.Abstractions;
using YP.Ops.Core.Models;

namespace YP.Ops.Execution
{
    /// <summary>默认空通知实现。</summary>
    public class NullOpsNotifier : IOpsNotifier
    {
        public Task NotifyAsync(OpsNotification notification, CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }
    }
}
