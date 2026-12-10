# YP.Ops

一个可嵌入任意 C# 项目的运维能力 NuGet 包：引用后即可获得**数据库自动备份/还原、文件自动备份/还原、定时调度、保留清理、执行记录与健康检查**等基础运维能力。

- 设计说明：[docs/ARCHITECTURE.md](docs/ARCHITECTURE.md)
- 更新日志：[CHANGELOG.md](CHANGELOG.md)（1.0.0 → 1.0.1 变更明细）
- 目标框架：`netstandard1.6`（.NET Core 1.0/1.1）、`netstandard2.0`（.NET Core 2.0–3.1 / .NET 5–10 / .NET Framework 4.6.1+）、`net8.0`
- 当前版本：`1.0.1`

## 包一览

只有一个包：`YP.Ops`。引用后即获得全部能力——调度、文件/数据库备份还原、存储、保留策略、健康检查、诊断端点和单页看板，无需再按数据库类型或 Web 场景安装额外包。

**代价（请知悉）**：包内 ASP.NET Core 集成通过框架引用实现，因此 `net8.0` 目标会向所有引用项目传递 `Microsoft.AspNetCore.App` 框架依赖。纯控制台程序、Windows 服务、后台 worker 也会被要求安装 ASP.NET Core 8 运行时。若不能接受，应把 Web 集成拆回独立包。

## 兼容矩阵

| 场景 | .NET Core 1.0/1.1 | .NET Core 2.0–3.1 | .NET 5–7 | .NET 8+ |
| --- | --- | --- | --- | --- |
| 文件备份 / 调度 | ✅ `netstandard1.6` | ✅ `netstandard2.0` | ✅ `netstandard2.0` | ✅ `net8.0` |
| 四种数据库备份 | ❌ | ✅ | ✅ | ✅ |
| 健康检查 / 诊断端点 / 看板 | ❌ | ✅ `UseOpsDiagnostics` | ✅ `UseOpsDiagnostics` | ✅ `MapOpsDiagnostics` |

.NET Core 1.x 没有 `IHostedService`，调度器需要显式启动一次；其余 API 与高版本一致：

```csharp
services.AddOps();
var provider = services.BuildServiceProvider();
await provider.StartOpsSchedulerAsync();   // 仅 .NET Core 1.x 需要
```

数据库 Provider 依赖 `netstandard2.0` 驱动与子进程环境变量，因此 .NET Core 1.0/1.1 编译出的 `netstandard1.6` 程序集只包含文件备份与调度能力；数据库备份从 .NET Core 2.0 起可用。加密制品在所有目标框架使用同一份 PBKDF2-HMAC-SHA256 实现，可跨运行时还原。

## 零配置：一行接入

ASP.NET Core 6+（含 .NET 8+/9/10），最简写法：

```csharp
builder.AddOps();
```

Web 宿主会自动在管道最前面注册 `/ops/*` 诊断端点与 `/ops/ui` 看板，因此**无需**再调用 `app.MapOpsDiagnostics()` 或 `app.UseOpsDiagnostics()`。这样即使项目配置了 SPA 兜底路由（如 `MapFallbackToFile`），`/ops/ui` 也不会被当成首页。需要关闭自动注册时用 `services.AddOps(ops => ops.AutoMapDiagnostics = false)`，再手动调用对应端点扩展。

.NET 6+ 的 `WebApplicationBuilder` 会把 `IConfiguration` 注册成工厂而非实例，`builder.AddOps()` 已改为直接读取 `builder.Configuration`。因此标准的 `ConnectionStrings` 配置节会被自动扫描，并为每条连接串生成 `db-{连接串名}` 备份作业。如果看不到数据库作业，请确认连接串写在 `ConnectionStrings` 节，而不是自定义配置节（例如 `Database`）。

其他场景（控制台、Worker Service、旧版 ASP.NET Core）：

```csharp
services.AddOps();          // IServiceCollection 扩展
builder.Services.AddOps();  // WebApplicationBuilder 上也可写全
```

仅这一行即可获得一套合理的默认规则：

| 项目 | 默认行为 |
| --- | --- |
| 文件备份 | 自动发现 `wwwroot`、`App_Data`、`uploads`、`files`、`data`、`content`、`storage` 中的目录；都不存在时备份应用基目录 |
| 排除项 | `bin`、`obj`、`node_modules`、`.git`、`logs`、备份目录自身、`*.dll`、`*.tmp`、`*.log`、`*.zip` 等 |
| 数据库备份 | 自动扫描 `ConnectionStrings`，按连接串特征识别 SQL Server / MySQL / PostgreSQL / SQLite 并建立作业 |
| 调度 | 每天 02:00；启动后 30 秒先执行一次，确保有首份备份 |
| 保留 | 最近 3 天全留，日/周/月快照，最多 7 份 |
| 存储 | 应用基目录下的 `backups/`，带 SHA-256 校验与 `catalog.json` 索引 |

手动触发仍然可用：

```csharp
var ops = serviceProvider.GetRequiredService<IOpsService>();
var result = await ops.BackupAsync("app-files");
```

`ConnectionStrings` 中每条连接串会生成名为 `db-{连接串名}` 的作业。自动识别仅用于快速起步；生产环境建议用下面的显式配置确认语义。

MySQL 备份默认使用**纯托管实现**（MySqlConnector），不再依赖外部 `mysqldump` / `mysql` 命令行工具。备份脚本包含表结构、数据（流式分批 INSERT）、视图、触发器与存储过程/函数，通过一致性快照读取；还原按语句重放该脚本。看板“详情”面板中的执行消息会完整换行显示。

需要官方 mysqldump 的全部导出能力时，可在连接串中显式设置 `UseManagedProvider=false` 回退：

```json
"ConnectionStrings": {
  "WmsMySql": "Server=127.0.0.1;Port=3306;Database=wms;Uid=root;Pwd=***;UseManagedProvider=false;MysqldumpPath=\"C:\\Program Files\\MySQL\\MySQL Server 8.0\\bin\\mysqldump.exe\";MysqlPath=\"C:\\Program Files\\MySQL\\MySQL Server 8.0\\bin\\mysql.exe\""
}
```

纯托管模式的可选参数：`BatchSize`（每批 INSERT 行数，默认 100）、`IncludeViews` / `IncludeTriggers` / `IncludeRoutines`（默认 true）。例：`;BatchSize=200;IncludeRoutines=false`。

**还原的覆盖语义**：看板「还原」按钮以 `overwrite=true` 触发，还原端会在每条 `CREATE` 语句前自动补齐 `DROP {TABLE|VIEW|TRIGGER|PROCEDURE|FUNCTION} IF EXISTS`，因此目标库中已存在的表（如业务自建的 `bak_*` 备份表）不会再导致 `Table 'xxx' already exists`，同一制品可反复还原。备份脚本本身**不写** DROP，便于安全地单独查看或导入到其他实例。若通过代码调用 `RestoreAsync(..., overwrite: false)` 且目标对象已存在，会返回带「请启用 overwrite=true」提示的明确错误。

**进度展示**：点击「立即备份」/「还原」后，看板立即弹出右下角进度卡片，显示进度条、当前阶段、已完成/总步骤数与已用时（通过 `GET /ops/progress?job={作业名}` 每 0.8 秒轮询）。MySQL 还原按已处理字节百分比、备份按表数上报真实进度；文件备份等未上报细粒度进度的提供者显示不确定进度条与计时，避免长时间无反馈被误认为卡死。进度数据为进程内状态，重启后清空。

**大库还原**：还原采用流式切分，边读边执行，不会把数百 MB 脚本整体读入内存再物化出全部语句（旧实现内存放大约 5 倍）。覆盖模式只对以 `CREATE` 开头的语句解析 DROP，避免对数万条 INSERT 无谓地运行正则。单次执行默认超时 4 小时（`TimeoutSeconds` 可调整），超时会给出明确提示而非含糊的 "The operation was canceled."；手动触发不绑定 HTTP 请求生命周期，页面刷新或反向代理断开都不会中断正在进行的作业。

## 按需配置

```csharp
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using YP.Ops;

var host = Host.CreateDefaultBuilder(args)
    .ConfigureServices((ctx, services) =>
    {
        services.AddOps(ops =>
        {
            ops.BackupRoot = "D:/backups/myapp";
            ops.Retention.MaxCount = 7;
            ops.Retention.KeepDailyForDays = 30;
        })
        .AddFileBackup("uploads", f =>
        {
            f.Sources.Add("./wwwroot/uploads");
            f.ExcludePatterns.Add("*.tmp");
        })
        .WithCron("0 2 * * *")       // 每天 02:00
        .WithStartup(delaySeconds: 30)
        .AddSqlServerBackup("main-db", db =>
        {
            db.ConnectionString = ctx.Configuration.GetConnectionString("Main");
            db.Database = "AppDb";
        })
        .WithCron("0 3 * * *");
    })
    .Build();

// 手动触发一次备份
var ops = host.Services.GetRequiredService<IOpsService>();
var result = await ops.BackupAsync("uploads");

await host.RunAsync();
```

ASP.NET Core 中通常无需追加任何代码。只有关闭了 `AutoMapDiagnostics` 或需要自定义前缀时，才显式注册：

```csharp
builder.Services.AddOpsHealthChecks();
builder.Services.AddOps(ops => ops.AutoMapDiagnostics = false);
// .NET 8+（Minimal API）
app.MapOpsDiagnostics("/ops");
// ASP.NET Core 2.1/3.1、.NET 5-7
app.UseOpsDiagnostics("/ops");
// 两者都会暴露 /ops/jobs、/ops/jobs/{name}/backup 等端点；按框架二选一
```

生产环境请为 `/ops/*` 端点挂载认证与授权（包本身不做鉴权假定）。

## 单页看板

Web 项目零配置接入后，直接访问 `/ops/ui` 即可打开单页运维看板（示例的根路径 `/` 会跳转到它）。如果看到的是应用首页，说明该项目关闭了自动注册且未显式注册端点，或存在更早的兜底中间件；恢复 `AutoMapDiagnostics` 或参考上一节显式注册即可。页面包含：

- 顶部汇总：作业数、启用数、备份制品数、成功/失败/跳过执行数
- 作业列表：Provider、类型、Cron、最近执行状态与耗时
- 展开详情：最近 5 条执行记录、最近 5 个备份制品
- 操作：立即备份、按制品还原（带二次确认）、15 秒自动刷新开关

HTML/CSS/JS 全部内嵌在 `YP.Ops` 程序集中，不依赖任何 CDN 或前端构建步骤。新旧两套端点都暴露相同路径：

| 端点 | 用途 |
| --- | --- |
| `/ops/ui` | 单页看板 HTML |
| `/ops/overview` | 看板聚合 JSON（作业 + 最近执行 + 制品） |
| `/ops/jobs` | 作业列表 |
| `/ops/jobs/{name}/history` | 执行历史 |
| `/ops/jobs/{name}/artifacts` | 备份制品 |
| `/ops/jobs/{name}/backup` | 手动触发备份（POST） |
| `/ops/jobs/{name}/restore/{artifactId}` | 手动还原（POST） |

可运行示例：`samples/YP.Ops.WebSample`（net9.0，`dotnet run` 后打开 `/ops/ui`）。该示例自身就是零配置一行接入的完整写法：`builder.AddOps()` 后无需注册任何端点，`/` 仅为了演示跳转到看板。

## 常用 API

```csharp
Task<BackupExecution> BackupAsync(string jobName, CancellationToken ct = default);
Task<RestoreExecution> RestoreAsync(string jobName, string artifactId, bool overwrite = false, CancellationToken ct = default);
Task<IReadOnlyList<StoredArtifact>> ListArtifactsAsync(string jobName, CancellationToken ct = default);
Task<IReadOnlyList<ExecutionRecord>> GetHistoryAsync(string jobName, int take = 50, CancellationToken ct = default);
```

## 配置示例

```json
{
  "Ops": {
    "BackupRoot": "D:/backups/myapp",
    "Retention": {
      "MaxCount": 7,
      "KeepRecentDays": 3,
      "KeepDailyForDays": 30,
      "KeepWeeklyForWeeks": 8,
      "KeepMonthlyForMonths": 12
    }
  }
}
```

也可通过 `services.AddOps(configuration.GetSection("Ops"))` 绑定。

## 还原语义

- 文件备份：还原到原路径或 `TargetPath`，可选覆盖；还原前校验 SHA-256。
- SQL Server：`RESTORE DATABASE ... WITH REPLACE`，注意连接会被断开。
- MySQL / PostgreSQL：通过命令行客户端 `mysql` / `pg_restore` 执行。
- SQLite：`VACUUM INTO` 产出副本；还原子进程需确保无活动连接。

## 本地构建

```bash
dotnet build YP.Ops.sln -c Release
dotnet test YP.Ops.sln -c Release
dotnet pack src/YP.Ops/YP.Ops.csproj -c Release -o ./artifacts
```

## 许可

MIT（示例项目与文档同）。
