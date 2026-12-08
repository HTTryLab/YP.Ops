using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using YP.Ops.Core.Models;

namespace YP.Ops.Core.Abstractions
{
    /// <summary>作业执行记录存储。</summary>
    public interface IExecutionLog
    {
        Task WriteAsync(ExecutionRecord record, CancellationToken cancellationToken = default);

        Task<IReadOnlyList<ExecutionRecord>> ListAsync(string jobName, int take, CancellationToken cancellationToken = default);
    }
}
