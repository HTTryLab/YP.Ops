#if NETSTANDARD2_0 || NET8_0_OR_GREATER
using System;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using YP.Ops.Dashboard;

namespace YP.Ops
{
    /// <summary>
    /// 兼容 ASP.NET Core 2.1/2.2/3.1 与 .NET 5-7 的诊断端点（无需 Minimal API）。
    /// 生产环境务必为这些端点配置认证/授权。
    /// </summary>
    public static class OpsLegacyEndpointExtensions
    {
        public static IApplicationBuilder UseOpsDiagnostics(this IApplicationBuilder app, string prefix = "/ops")
        {
            if (app == null) throw new ArgumentNullException(nameof(app));
            var path = new PathString(string.IsNullOrWhiteSpace(prefix) ? "/ops" : prefix);

            return app.MapWhen(
                context => context.Request.Path.StartsWithSegments(path),
                branch => branch.Run(context => HandleAsync(context, path)));
        }

        private static async Task HandleAsync(HttpContext context, PathString prefix)
        {
            try
            {
                var ops = context.RequestServices.GetRequiredService<IOpsService>();
                var segments = context.Request.Path.Value.Substring(prefix.Value.Length)
                    .Trim('/')
                    .Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
                var method = context.Request.Method;

                if (segments.Length == 1 && segments[0] == "ui" && method == HttpMethods.Get)
                {
                    context.Response.StatusCode = 200;
                    context.Response.ContentType = "text/html; charset=utf-8";
                    await context.Response.WriteAsync(OpsDashboardHtml.Html).ConfigureAwait(false);
                    return;
                }

                if (segments.Length == 1 && segments[0] == "overview" && method == HttpMethods.Get)
                {
                    var overview = await OpsDashboardData.BuildAsync(ops, context.RequestAborted).ConfigureAwait(false);
                    await WriteJsonAsync(context, overview).ConfigureAwait(false);
                    return;
                }

                if (segments.Length == 1 && segments[0] == "progress" && method == HttpMethods.Get)
                {
                    var job = context.Request.Query["job"].FirstOrDefault();
                    await WriteJsonAsync(context, OpsProgressStore.Get(job)).ConfigureAwait(false);
                    return;
                }

                if (segments.Length == 1 && segments[0] == "jobs" && method == HttpMethods.Get)
                {
                    await WriteJsonAsync(context, ops.GetJobs().Select(j => new
                    {
                        j.Name,
                        j.Description,
                        Provider = j.Provider?.Name,
                        Kind = j.Provider?.Kind.ToString(),
                        j.Cron,
                        j.Enabled,
                        j.RunOnStartup,
                        j.TimeoutSeconds
                    })).ConfigureAwait(false);
                    return;
                }

                if (segments.Length == 3 && segments[0] == "jobs" && method == HttpMethods.Get)
                {
                    if (segments[2] == "artifacts")
                    {
                        await WriteJsonAsync(context, await ops.ListArtifactsAsync(segments[1], context.RequestAborted).ConfigureAwait(false)).ConfigureAwait(false);
                        return;
                    }

                    if (segments[2] == "history")
                    {
                        var takeValue = context.Request.Query["take"].FirstOrDefault();
                        var take = int.TryParse(takeValue, out var parsed) && parsed > 0 ? parsed : 50;
                        await WriteJsonAsync(context, await ops.GetHistoryAsync(segments[1], take, context.RequestAborted).ConfigureAwait(false)).ConfigureAwait(false);
                        return;
                    }
                }

                if (segments.Length == 3 && segments[0] == "jobs" && segments[2] == "backup" && method == HttpMethods.Post)
                {
                    // 不绑定 HTTP 请求生命周期，避免浏览器/代理断开中断长时间作业。
                    var result = await ops.BackupAsync(segments[1], CancellationToken.None).ConfigureAwait(false);
                    await WriteJsonAsync(context, result, result.Success ? 200 : 500).ConfigureAwait(false);
                    return;
                }

                if (segments.Length == 4 && segments[0] == "jobs" && segments[2] == "restore" && method == HttpMethods.Post)
                {
                    var overwriteValue = context.Request.Query["overwrite"].FirstOrDefault();
                    var overwrite = bool.TryParse(overwriteValue, out var parsed) && parsed;
                    // 不绑定 HTTP 请求生命周期，避免浏览器/代理断开中断长时间作业。
                    var result = await ops.RestoreAsync(segments[1], segments[3], overwrite, CancellationToken.None).ConfigureAwait(false);
                    await WriteJsonAsync(context, result, result.Success ? 200 : 500).ConfigureAwait(false);
                    return;
                }

                context.Response.StatusCode = 404;
                await context.Response.WriteAsync("Not Found").ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                context.Response.StatusCode = 500;
                context.Response.ContentType = "text/plain; charset=utf-8";
                await context.Response.WriteAsync(ex.Message).ConfigureAwait(false);
            }
        }

        private static Task WriteJsonAsync<T>(HttpContext context, T value, int statusCode = 200)
        {
            context.Response.StatusCode = statusCode;
            context.Response.ContentType = "application/json; charset=utf-8";
            return context.Response.WriteAsync(JsonSerializer.Serialize(value, OpsJson.Options));
        }
    }
}
#endif
