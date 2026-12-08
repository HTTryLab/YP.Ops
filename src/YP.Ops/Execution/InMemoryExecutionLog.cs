using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using YP.Ops.Core.Abstractions;
using YP.Ops.Core.Models;

namespace YP.Ops.Execution
{
    /// <summary>默认执行记录实现：进程内环形缓冲，每作业最多保留 1000 条。</summary>
    public class InMemoryExecutionLog : IExecutionLog
    {
        private const int MaxPerJob = 1000;
        private readonly ConcurrentDictionary<string, List<ExecutionRecord>> _records =
            new ConcurrentDictionary<string, List<ExecutionRecord>>();

        public Task WriteAsync(ExecutionRecord record, CancellationToken cancellationToken = default)
        {
            if (record == null) return Task.CompletedTask;
            var list = _records.GetOrAdd(record.JobName ?? "unknown", _ => new List<ExecutionRecord>());
            lock (list)
            {
                list.Add(record);
                if (list.Count > MaxPerJob) list.RemoveRange(0, list.Count - MaxPerJob);
            }
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<ExecutionRecord>> ListAsync(string jobName, int take, CancellationToken cancellationToken = default)
        {
            if (!_records.TryGetValue(jobName ?? "unknown", out var list))
                return Task.FromResult<IReadOnlyList<ExecutionRecord>>(new List<ExecutionRecord>());

            lock (list)
            {
                var result = list.OrderByDescending(r => r.StartUtc).Take(take <= 0 ? 50 : take).ToList();
                return Task.FromResult<IReadOnlyList<ExecutionRecord>>(result);
            }
        }
    }
}
