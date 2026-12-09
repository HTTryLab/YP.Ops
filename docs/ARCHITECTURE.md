# YP.Ops 架构设计

## 1. 设计目标与约束

| 目标 | 说明 |
| --- | --- |
| 一行注册 | 任意 .NET 项目 `services.AddOps(...)` 即获得运维能力 |
| 单一包 | 只有 `YP.Ops` 一个包，引用即获得全部能力，不按场景拆包 |
| 可替换 | 存储、保留策略、通知、锁、提供者全部面向接口，可替换 |
| 兼容旧系统 | 核心包从 `netstandard1.6` 起覆盖全部 .NET Core 版本，数据库 Provider 从 `netstandard2.0` 起 |
| 不侵入业务 | 不修改业务代码，不依赖特定 ORM/数据库驱动版本 |
| 可观测 | 每次执行有记录、有结果、有校验和，可接入健康检查 |

明确不做的事：

- 不做分布式调度中心（单进程/单实例内调度，跨进程用文件锁互斥）。
- 不做异地云存储传输（通过 `IBackupStore` 扩展点由业务方实现）。
- 不做加密密钥托管（密钥由配置提供，库内只做对称加解密）。

## 2. 包矩阵

| 包 | 目标框架 | 职责 | 依赖 |
| --- | --- | --- | --- |
| `YP.Ops` | netstandard1.6;netstandard2.0;net8.0 | 抽象接口与模型、编排、调度、本地存储、保留策略、文件备份、四种数据库 Provider、DI 扩展、健康检查、诊断端点与内嵌单页看板 | DI/Hosting/Options + Cronos；2.0 分支含 Microsoft.Data.SqlClient / Microsoft.Data.Sqlite / ASP.NET Core 2.2 包；net8 分支含两个驱动 + FrameworkReference Microsoft.AspNetCore.App；1.6 分支用 Newtonsoft.Json 且不含数据库 Provider 与 Web 集成 |

全部源码在同一程序集内编译，无内部项目引用。此前拆包导致的程序集循环依赖（Provider 既引用主包又引用 Core）随之消失。

**单包的代价**：`net8.0` 目标的 `FrameworkReference Microsoft.AspNetCore.App` 会向所有引用 `YP.Ops` 的项目传递，纯控制台程序也需要 ASP.NET Core 8 运行时。`netstandard1.6` 分支通过条件编译剔除数据库 Provider 与 Web 集成，保留 .NET Core 1.x 兼容；`netstandard2.0` 分支的三端兼容由同一程序集内的 `#if` 切换 Minimal API 与中间件端点实现。

**Web 端点自动注册**：`AddOps()` 在 `netstandard2.0` / `net8.0` 分支通过 `IStartupFilter` 把 `/ops` 中间件插入管道最前面，避免 SPA 兜底路由把 `/ops/ui` 当首页返回；`OpsOptions.AutoMapDiagnostics = false` 可关闭自动注册，再改用显式 `MapOpsDiagnostics()` / `UseOpsDiagnostics()`。

## 3. 分层与关键类型

```
┌──────────────────────────────────────────────────────────────┐
│ 入口层  AddOps() / OpsBuilder / IOpsService / 自动注册 /ops 端点│
├──────────────────────────────────────────────────────────────┤
│ 编排层  OpsScheduler(IHostedService) → JobExecutor → 结果落库  │
│         IJobLock 防重  ·  IExecutionLog 记录  ·  INotifier 通知 │
├──────────────────────────────────────────────────────────────┤
│ 能力层  IBackupStore / IRetentionPolicy / IOpsBackupProvider   │
│         LocalBackupStore · RetentionPolicy · FileBackupProvider│
│         SqlServer/MySql/PostgreSql/Sqlite Provider             │
├──────────────────────────────────────────────────────────────┤
│ 核心层  BackupContext / BackupResult / StoredArtifact / Models │
└──────────────────────────────────────────────────────────────┘
```

### 3.1 核心契约

- `IOpsBackupProvider.BackupAsync(BackupContext)`：产出临时制品（文件或目录）+ 校验和 + 元数据；**不负责**归档与清理。
- `IOpsBackupProvider.RestoreAsync(RestoreContext)`：从归档制品恢复到目标位置；由具体提供者保证恢复语义（覆盖/替换）。
- `IBackupStore`：制品的落盘、读取、列举、删除。默认实现 `LocalBackupStore` 用「目录 + `catalog.json` 索引」。
- `IRetentionPolicy`：基于制品时间轴执行保留规则（数量 / 天数 / 每日 / 每周 / 每月快照）。
- `IExecutionLog`：记录每次作业的开始、结束、成功/失败、耗时、错误。
- `IJobLock`：跨实例互斥；默认文件锁（对同一作业目录持有独占 `FileStream`）。
- `IOpsNotifier`：可选通知通道，失败时调用，默认空实现。

### 3.2 领域模型

- `BackupContext`：作业名、参数字典、工作目录、触发方式、触发时间、Logger。
- `BackupResult`：成功标记、临时制品路径、格式（文件/目录）、字节数、SHA-256、附加元数据、错误信息。
- `StoredArtifact`：归档 ID、作业名、创建时间、归档路径、大小、校验和、来源类型、标签。
- `RestoreContext`：归档本地路径、目标参数、是否覆盖。
- `OpsJobDefinition`：作业名、提供者实例、参数、Cron 表达式、启动即执行、超时、是否启用。

## 4. 备份 / 还原执行流程

```
定时触发或手动触发
      │
      ▼
IJobLock.Acquire(jobName) ──失败──▶ 记录 SKIPPED（并发冲突）
      │
      ▼
IExecutionLog.Begin
      │
      ▼
IOpsBackupProvider.BackupAsync(context)  → 临时制品
      │
      ▼
IBackupStore.SaveAsync(...)              → 归档制品 + 目录项
      │
      ▼
IRetentionPolicy.ApplyAsync(...)         → 清理过期制品
      │
      ▼
IExecutionLog.End  ──失败──▶ IOpsNotifier.NotifyAsync
```

还原流程：`IOpsService.RestoreAsync(jobName, artifactId)` → `IBackupStore.GetAsync` → 取本地路径 → `IOpsBackupProvider.RestoreAsync` → 记录执行日志。**还原默认不删除归档制品**，且要求显式 `overwrite=true`。

## 5. 调度与并发

- `OpsScheduler` 继承 `BackgroundService`，从 `IOpsJobRegistry` 读取作业定义。
- 使用 Cronos 解析 5/6/7 段 Cron（支持 `0 2 * * *`、`0 0 3 ? * SUN` 等）；每次计算下一次 UTC/本地时间并 `Delay`。
- 同一作业通过 `IJobLock` 串行；不同作业并行。
- 作业超时由 `OpsJobDefinition.Timeout` 控制，`CancellationTokenSource` 取消后仍记录失败。
- `RunOnStartup = true` 的作业在宿主启动后延迟 `StartupDelay` 执行一次。

## 6. 扩展点（二次开发）

| 场景 | 做法 |
| --- | --- |
| 新数据库 | 实现 `IOpsBackupProvider`，提供 `UseXxxBackup()` 扩展方法注册到 `OpsJobBuilder` |
| 云存储 | 实现 `IBackupStore`，`builder.UseStore<CloudBackupStore>()` |
| 自定义保留 | 实现 `IRetentionPolicy`，`builder.UseRetention<MyPolicy>()` |
| 通知 | 实现 `IOpsNotifier`，`builder.AddNotifier(...)` |
| 自定义调度 | 替换 `OpsScheduler` 或用 `IOpsService.TriggerAsync` 外部触发 |

## 7. 安全与可靠性

- 备份文件默认落盘在应用工作目录下的 `backups/`，建议运行时显式配置到独立磁盘。
- 数据库备份连接串、加密口令从配置读取，不写入日志；`BackupContext.Parameters` 中的 `Password`/`PasswordPhrase` 键会被脱敏后记录。
- 校验和（SHA-256）在归档与还原前各校验一次，防止静默损坏。
- 文件备份先写临时目录再打包，避免备份过程中文件变化导致的不一致；可选排除规则。
- 数据库备份不保证应用一致性（非存储快照），业务应在低峰期执行；SQL Server 支持 `Full/Differential/Log` 与 `COMPRESSION`。
- 还原属于高危操作：必须在受控环境验证备份制品后再执行。

## 8. 零配置模式

`services.AddOps()` 是无参入口，按约定建立作业而不要求任何显式配置：

1. **文件作业**：扫描 `wwwroot`、`App_Data`、`uploads`、`files`、`data`、`content`、`storage`；若均不存在，退化为应用基目录。默认排除构建产物、依赖目录、日志、临时文件与备份制品自身。
2. **数据库作业**：读取 `IConfiguration` 的 `ConnectionStrings` 节点，通过 `IOpsConnectionStringProviderFactory` 让各 Provider 自主识别；优先级为 SQLite(100) > PostgreSQL(80) > MySQL(60) > SQL Server(40)，避免特征相近的连接串被误判。Provider 工厂随 `YP.Ops` 同程序集发布，netstandard2.0 及以上从 AppDomain 已加载程序集发现，并兼容应用基目录中外部 `YP.Ops.Providers.*.dll` 的自定义 Provider；.NET Core 1.x 从入口程序集引用闭包中发现。
3. **默认参数**：每天 02:00 Cron、启动后 30 秒首跑、`MaxCount=7` 的保留策略、`backups/` 本地仓库。
4. **边界**：显式配置入口 `AddOps(Action<OpsOptions>)` / `AddOps(IConfiguration)` 不会自动建立作业，便于精确控制；两种模式可混用。

## 9. 决策记录摘要

1. **单一 NuGet 包**：所有源码编译进 `YP.Ops` 一个程序集，一行引用即可用，且不产生此前 Core/Provider/主包之间的程序集循环依赖。代价是 net8 的 ASP.NET Core 框架引用会传递给所有消费者，数据库驱动也随主包引入；用户已确认接受。netstandard1.6 分支通过条件编译剔除 Provider、驱动与 Web 集成，保留 1.x 兼容。
2. **Cronos 而非 Quartz**：Quartz 需持久化存储且 API 重；本库只需要进程内定时，Cronos 足够且更轻。
3. **制品与元数据同库管理**：`catalog.json` 简单可读，便于直接检查；通过 `IBackupStore` 可替换为数据库索引。
4. **Provider 产出临时制品、Store 负责归档**：职责分离，使同一 Provider 可对接不同存储后端。
5. **跨进程互斥用文件锁**：无外部依赖，适合单机多实例；分布式场景由业务替换 `IJobLock`。
6. **零配置采用约定优于配置**：`AddOps()` 负责快速起步，显式重载保持完全可控；连接串识别交给各 Provider 实现，主包不内置任何数据库方言。
7. **用 netstandard 而非逐版本 netcoreapp**：一套程序集覆盖 .NET Core 2.0–3.1 与 .NET 5–10；额外提供 `netstandard1.6` 覆盖 1.0/1.1。1.x 缺少 `IHostedService`，调度器改为可显式 `StartOpsSchedulerAsync()` 启动。
8. **加密派生跨框架一致**：不再依赖 `Rfc2898DeriveBytes` 构造函数的运行时默认哈希，改为内置 PBKDF2-HMAC-SHA256，避免 netstandard2.0 与 net8.0 制品互不兼容。
9. **看板零前端依赖**：单页 HTML 作为嵌入资源随 `YP.Ops` 发布，由 `/ops/ui` 直接返回；数据只走 `/ops/overview` 一次聚合请求，不引入 CDN 或前端构建链。
10. **进度用进程内状态而非后台任务队列**：`OpsProgressStore` 以作业名为键（`IJobLock` 已保证同作业不并发），`BackupContext` / `RestoreContext` 暴露可选 `ProgressReport` 回调，由 Provider 自行决定是否上报；`JobExecutor` 负责 Start/Finish，`GET /ops/progress` 供看板轮询。不引入任务队列与持久化，重启后进度清空但执行记录仍保留。
11. **DROP 放在还原端而非备份脚本**：备份制品不含破坏性语句，可安全单独查看或导入；覆盖模式还原时按 `CREATE` 语句动态补齐 `DROP ... IF EXISTS`，从而兼容此前已生成、不含 DROP 的旧制品。`overwrite=false` 保持不覆盖语义并给出明确提示。
