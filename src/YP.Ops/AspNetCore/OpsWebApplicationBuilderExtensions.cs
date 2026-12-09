#if NET8_0_OR_GREATER
using System;
using Microsoft.AspNetCore.Builder;

namespace YP.Ops
{
    /// <summary>
    /// WebApplicationBuilder 便捷入口：省去 .Services，直接 builder.AddOps()。
    /// 仅 .NET 8+ 可用；旧框架请用 builder.Services.AddOps() 或 services.AddOps()。
    /// </summary>
    public static class OpsWebApplicationBuilderExtensions
    {
        public static OpsBuilder AddOps(this WebApplicationBuilder builder)
        {
            if (builder == null) throw new ArgumentNullException(nameof(builder));
            return OpsServiceCollectionExtensions.AddOpsZeroConfig(builder.Services, builder.Configuration);
        }
    }
}
#endif
