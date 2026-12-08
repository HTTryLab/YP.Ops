using System;
using System.Threading;
using System.Threading.Tasks;

namespace YP.Ops.Core.Abstractions
{
    /// <summary>作业互斥锁，防止同一作业并发/跨进程重复执行。</summary>
    public interface IJobLock
    {
        /// <summary>获取锁；获取失败返回 null（表示已有实例正在执行）。</summary>
        Task<IJobLockLease> AcquireAsync(string jobName, CancellationToken cancellationToken = default);
    }

    /// <summary>锁租约，释放时调用 Dispose。</summary>
    public interface IJobLockLease : IDisposable
    {
    }
}
