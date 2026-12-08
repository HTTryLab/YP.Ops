using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using YP.Ops.AspNetCore.Health;

namespace YP.Ops
{
    /// <summary>ASP.NET Core 集成扩展。</summary>
    public static class OpsAspNetCoreExtensions
    {
        /// <summary>注册名为 ops 的健康检查，失败状态为 Degraded。</summary>
        public static IHealthChecksBuilder AddOpsHealthChecks(this IServiceCollection services)
        {
            return services.AddHealthChecks()
                .AddCheck<OpsHealthCheck>("ops", HealthStatus.Degraded, new[] { "ops", "backup" });
        }
    }
}
