#if NET8_0_OR_GREATER
using System;
using System.Linq;
using System.Threading;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using YP.Ops.Dashboard;

namespace YP.Ops
{
    /// <summary>
    /// 诊断与手动触发端点。生产环境务必为这些端点配置认证/授权。
    /// </summary>
    public static class OpsEndpointExtensions
    {
        public static IEndpointConventionBuilder MapOpsDiagnostics(this IEndpointRouteBuilder endpoints, string prefix = "/ops")
        {
            var group = endpoints.MapGroup(prefix).WithTags("YP.Ops");

            group.MapGet("/ui", () => Results.Content(OpsDashboardHtml.Html, "text/html; charset=utf-8"));

            group.MapGet("/overview", async (IOpsService ops, CancellationToken ct) =>
                Results.Json(await OpsDashboardData.BuildAsync(ops, ct), OpsJson.Options));

            group.MapGet("/progress", (HttpContext http) =>
                Results.Json(OpsProgressStore.Get(http.Request.Query["job"].FirstOrDefault()), OpsJson.Options));

            group.MapGet("/jobs", (IOpsService ops) => Results.Json(ops.GetJobs().Select(j => new
            {
                j.Name,
                j.Description,
                Provider = j.Provider?.Name,
                Kind = j.Provider?.Kind.ToString(),
                j.Cron,
                j.Enabled,
                j.RunOnStartup,
                j.TimeoutSeconds
            }), OpsJson.Options));

            group.MapGet("/jobs/{name}/artifacts", async (string name, IOpsService ops, CancellationToken ct) =>
            {
                var artifacts = await ops.ListArtifactsAsync(name, ct);
                return Results.Json(artifacts, OpsJson.Options);
            });

            group.MapGet("/jobs/{name}/history", async (string name, int take, IOpsService ops, CancellationToken ct) =>
            {
                var history = await ops.GetHistoryAsync(name, take <= 0 ? 50 : take, ct);
                return Results.Json(history, OpsJson.Options);
            });

            // 手动触发的作业不绑定 HTTP 请求生命周期：页面刷新、浏览器或反向代理断开
            // 都不应中断正在进行的备份/还原。结果与进度由 /ops/progress 与执行记录提供。
            group.MapPost("/jobs/{name}/backup", async (string name, IOpsService ops) =>
            {
                var result = await ops.BackupAsync(name, CancellationToken.None);
                return result.Success
                    ? Results.Json(result, OpsJson.Options)
                    : Results.Json(result, OpsJson.Options, statusCode: StatusCodes.Status500InternalServerError);
            });

            group.MapPost("/jobs/{name}/restore/{artifactId}", async (string name, string artifactId, bool overwrite, IOpsService ops) =>
            {
                var result = await ops.RestoreAsync(name, artifactId, overwrite, CancellationToken.None);
                return result.Success
                    ? Results.Json(result, OpsJson.Options)
                    : Results.Json(result, OpsJson.Options, statusCode: StatusCodes.Status500InternalServerError);
            });

            return group;
        }
    }
}
#endif
