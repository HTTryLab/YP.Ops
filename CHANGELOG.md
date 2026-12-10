# YP.Ops Changelog

All notable changes to YP.Ops will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [1.0.1] - 2026-12-10

### Added
- **流式 SQL 切分器**：新增 `SqlScriptSplitter.Enumerate(TextReader)`，逐行读取、逐条产出语句，支持 `DELIMITER` 指令、引号内分号与行注释；还原时边读边执行，内存占用与单条语句大小相关
- **MySQL 纯托管备份实现**：新增 `MySqlManagedBackupProvider`，使用 `MySqlConnector` 实现数据库备份与还原，不再依赖外部 `mysqldump` / `mysql` 命令行工具
- **进度展示机制**：新增 `OpsProgressStore`、`GET /ops/progress?job={作业名}` 端点、看板进度卡片与 0.8 秒轮询，还原时按语句数、备份时按表数上报真实进度
- **还原幂等性**：新增 `SqlObjectDropper`，`overwrite=true` 时自动前置 `DROP ... IF EXISTS`，同一制品可反复还原；`overwrite=false` 时给出明确错误提示
- **MySQL 备份完整性**：备份脚本包含表结构、数据（流式分批 INSERT）、视图、触发器与存储过程/函数，通过一致性快照读取
- **MySQL 备份选项**：新增 `UseManagedProvider`、`BatchSize`、`IncludeViews`、`IncludeTriggers`、`IncludeRoutines` 配置项
- **MySQL 外部工具回退**：保留 `MysqldumpPath` / `MysqlPath` 配置，支持显式回退到外部 `mysqldump` / `mysql` 命令行工具
- **OpsJsonOptions**：新增固定 `camelCase` 序列化配置，解决宿主全局 JSON PascalCase 与看板 JS camelCase 不匹配导致字段读不到的问题
- **看板详情消息换行**：详情面板 `.detail-grid .msg` 支持完整换行显示，解决"报错显示不全"问题
- **OpsOptions.AutoMapDiagnostics**：新增默认 `true` 的自动端点注册开关，避免 SPA `MapFallbackToFile` 把 `/ops/ui` 返回首页

### Fixed
- **大库还原卡死 / "The operation was canceled."**（实测 785 MB 制品还原跑满 61.1 分钟后失败）：根因是 `overwrite=true` 时对**每一条语句**（含数万条 INSERT）都调用 `SqlObjectDropper.BuildDropIfExists`，其正则 `\bCREATE\b[\s\S]*?\b(TABLE|VIEW|...)` 在含 "CREATE" 字样的长 INSERT 上发生灾难性回溯。实测单条 40 KB 语句约 **1.29 秒**，累计远超 1 小时，最终被默认 3600 秒超时取消。改为先用零分配前缀判断（跳过前导注释行）筛选 CREATE 语句，仅对它们解析 DROP；同样输入 200 次耗时从 257.75 s 降到 0.0008 s
- **还原内存放大**：旧实现 `ReadToEndAsync` + 物化全部语句列表，实测 114 MB 脚本峰值内存 **575 MB**（约 5 倍，785 MB 制品约 3.9 GB）。改为流式 `SqlScriptSplitter.Enumerate` 边读边执行，实测 114 MB 仅 **2.42 s / 38 MB**；进度改为按已处理字节百分比上报
- **SQL 切分器重复分配**：消除 `SqlScriptSplitter.Split` 中对每个 `'D'/'d'` 调用 `script.Substring(i)` 的潜在 O(n²) 分配（基准显示 JIT 已大幅缓解，非本次卡死主因，一并改为零分配的定界符匹配）
- **作业超时过短且报错含糊**：默认 `TimeoutSeconds` 由 3600 秒提高到 **14400 秒（4 小时）**；超时时返回「作业执行超时（超过 N 秒）已被取消；请检查数据库性能或增大 TimeoutSeconds」而非 `The operation was canceled.`
- **手动触发被 HTTP 断开中断**：备份/还原端点不再把 `RequestAborted` 传给作业，页面刷新、浏览器或反向代理断开不会取消正在执行的作业，进度与结果仍可通过 `/ops/progress` 与执行记录查看
- **.NET 9/10 IConfiguration factory 兼容**：修复 `builder.AddOps()` 直接传 `builder.Configuration`，解决 .NET 9/10 `IConfiguration` 为 factory 导致读不到 `ConnectionStrings` 的问题
- **Cronos DateTime Kind**：修复 `Cronos DateTime must have Kind Utc` 异常，确保所有 Cron 表达式使用 UTC 时间
- **MySQL SHOW CREATE TRIGGER**：修复 `SHOW CREATE TRIGGER` 的 `Created` DateTime 列被误当 DDL、例程取错列、触发器分号切碎的问题
- **netstandard2.0 File.ReadAllTextAsync**：修复 `File.ReadAllTextAsync` 在 netstandard2.0 不存在的问题，改用 `StreamReader` 兼容写法
- **MySQL 依赖版本冲突**：降级 `Microsoft.Extensions.Logging.Abstractions` 到 2.2.7 并恢复 6.0.0 依赖，避免 net5 警告
- **YP.Wms 完整 build 锁文件冲突**：修复多次因 Visual Studio/运行进程锁 DLL 失败的问题，改用 `dotnet build -t:Compile` 验证

### Changed
- **MySQL 备份默认行为**：默认使用纯托管实现（`UseManagedProvider=true`），不再依赖外部 `mysqldump`
- **看板进度展示**：点击「立即备份」/「还原」后立即显示右下角进度卡片，避免长时间无反馈被误认为卡死
- **还原覆盖语义**：看板「还原」按钮以 `overwrite=true` 触发，还原端自动补齐 `DROP ... IF EXISTS`，同一制品可反复还原

## [1.0.0] - 2026-12-09

### Added
- **单包架构**：合并所有运维能力到 `YP.Ops` 单一 NuGet 包，支持 `netstandard1.6` / `netstandard2.0` / `net8.0` 多目标框架
- **零配置一行接入**：ASP.NET Core 6+ 最简写法 `builder.AddOps()`，自动发现数据目录、扫描 `ConnectionStrings`、默认 Cron `0 2 * * *`、启动后 30 秒首跑
- **自动端点注册**：新增 `OpsStartupFilter` 自动前置 `/ops` 中间件，避免 SPA 兜底路由把 `/ops/ui` 返回首页
- **单页运维看板**：内嵌无 CDN HTML/CSS/JS，提供 `/ops/ui`、`/ops/overview`、`/ops/jobs`、`/ops/progress?job=` 等端点
- **四种数据库备份**：支持 SQLite、MySQL、PostgreSQL、SQL Server，通过 `ConnectionStringHelper` 与 Factory 自动识别
- **文件备份**：自动发现 `wwwroot`、`App_Data`、`uploads`、`files`、`data`、`content`、`storage` 目录，排除 `bin`、`obj`、`.git` 等常见目录
- **保留策略**：最近 3 天全留，日/周/月快照，最多 7 份，可配置 `MaxCount`、`KeepRecentDays`、`KeepDailyForDays`、`KeepWeeklyForWeeks`、`KeepMonthlyForMonths`
- **健康检查**：`GET /ops/health` 端点，返回调度器状态、最近执行统计、备份存储状态
- **执行记录**：按作业名存储最近 50 条执行记录，包含 `startedAtUtc`、`finishedAtUtc`、`durationSeconds`、`status`、`message`、`error`
- **备份制品索引**：`catalog.json` 索引所有备份制品，包含 `jobName`、`artifactId`、`createdAtUtc`、`sizeBytes`、`checksumSha256`、`files` / `tables` / `views` / `triggers` / `routines`
- **命令行 API**：`YP.Ops.Cli` 工具，支持 `backup`、`restore`、`list`、`history`、`cleanup` 命令
- **示例项目**：`samples/YP.Ops.WebSample`，net9.0，零配置一行接入完整演示

### Changed
- **包命名空间**：统一使用 `YP.Ops` 命名空间，兼容旧引用
- **默认保留策略**：最近 3 天全留，日/周/月快照，最多 7 份

### Fixed
- **ASP.NET Core 2.1/3.1 兼容**：`UseOpsDiagnostics` 正确注册中间件
- **SQLite 备份**：`VACUUM INTO` 产出副本，还原子进程需确保无活动连接
- **SQL Server 备份**：`RESTORE DATABASE ... WITH REPLACE`，注意连接会被断开
- **PostgreSQL 备份**：通过命令行客户端 `pg_restore` 执行
- **文件备份还原**：还原到原路径或 `TargetPath`，可选覆盖；还原前校验 SHA-256

[1.0.1]: https://github.com/HTTryLab/YP.Ops/releases/tag/1.0.1
[1.0.0]: https://github.com/HTTryLab/YP.Ops/releases/tag/1.0.0
