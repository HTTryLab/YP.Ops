#if NETSTANDARD2_0 || NET8_0_OR_GREATER
using System;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;

namespace YP.Ops
{
    /// <summary>
    /// Web 宿主启动时自动把 /ops 诊断端点插入管道最前面，
    /// 避免被静态文件或 SPA 兜底路由吞掉。
    /// </summary>
    internal sealed class OpsStartupFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
        {
            return app =>
            {
                app.UseOpsDiagnostics();
                next(app);
            };
        }
    }
}
#endif
