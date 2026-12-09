using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using YP.Ops;

var builder = WebApplication.CreateBuilder(args);

// 一行集成全部运维能力：自动发现数据目录、每天 02:00 备份、启动后 30 秒首跑
builder.AddOps();

var app = builder.Build();

app.MapGet("/", () => Results.Redirect("/ops/ui"));

// /ops/ui 与诊断端点已由 builder.AddOps() 自动注册，无需再调用 MapOpsDiagnostics()

app.Run();
