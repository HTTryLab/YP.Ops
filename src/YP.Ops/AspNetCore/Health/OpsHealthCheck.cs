using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using YP.Ops.Core.Abstractions;
using YP.Ops.Core.Models;
using YP.Ops.Helpers;
using YP.Ops.Options;

namespace YP.Ops.AspNetCore.Health
{
    /// <summary>
    /// 运维健康检查：检查最近一次执行状态 + 备份仓库是否可写。
    /// 任一作业最近一次失败或仓库不可写时返回 Degraded。
    /// </summary>
    public class OpsHealthCheck : IHealthCheck
    {
        private readonly IOpsJobRegistry _registry;
        private readonly IExecutionLog _executionLog;
        private readonly OpsOptions _options;

        public OpsHealthCheck(IOpsJobRegistry registry, IExecutionLog executionLog, OpsOptions options)
        {
            _registry = registry;
            _executionLog = executionLog;
            _options = options;
        }

        public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        {
            var issues = new List<string>();

            foreach (var job in _registry.Jobs.Where(j => j.Enabled))
            {
                var history = await _executionLog.ListAsync(job.Name, 1, cancellationToken).ConfigureAwait(false);
                var last = history.FirstOrDefault();
                if (last != null && last.Status == ExecutionStatus.Failed)
                {
                    issues.Add($"作业 {job.Name} 最近一次执行失败：{last.Message}");
                }
            }

            var probe = string.Empty;
            try
            {
                var root = PathHelper.ResolveRoot(_options);
                PathHelper.EnsureDirectory(root);
                probe = Path.Combine(root, ".health-probe");
                File.WriteAllText(probe, DateTimeOffset.UtcNow.ToString("O"));
                File.Delete(probe);
            }
            catch (Exception ex)
            {
                issues.Add($"备份仓库不可写：{ex.Message}");
            }
            finally
            {
                PathHelper.SafeDeleteFile(probe);
            }

            var data = new Dictionary<string, object>
            {
                ["jobs"] = _registry.Jobs.Count,
                ["issues"] = issues.Count
            };

            return issues.Count == 0
                ? HealthCheckResult.Healthy("运维组件正常", data)
                : HealthCheckResult.Degraded(string.Join("; ", issues), data: data);
        }
    }
}
