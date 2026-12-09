namespace YP.Ops.Options
{
    /// <summary>全局运维选项。</summary>
    public class OpsOptions
    {
        /// <summary>备份仓库根目录，相对路径基于应用基目录解析。</summary>
        public string BackupRoot { get; set; } = "backups";

        /// <summary>
        /// Web 宿主中是否由 AddOps 自动注册 /ops 诊断端点与看板。
        /// 默认开启，避免 /ops/ui 被 SPA 兜底路由返回首页；设为 false 时可改用显式 MapOpsDiagnostics/UseOpsDiagnostics。
        /// </summary>
        public bool AutoMapDiagnostics { get; set; } = true;

        public RetentionOptions Retention { get; set; } = new RetentionOptions();
    }

    /// <summary>保留策略选项，按时间粒度保留快照，MaxCount 为最终硬上限。</summary>
    public class RetentionOptions
    {
        /// <summary>最多保留的制品数量；小于等于 0 表示不限制。</summary>
        public int MaxCount { get; set; } = 7;

        /// <summary>最近 N 天的所有制品全部保留。</summary>
        public int KeepRecentDays { get; set; } = 3;

        /// <summary>最近 N 天内每天保留一个最新快照。</summary>
        public int KeepDailyForDays { get; set; } = 30;

        /// <summary>最近 N 周内每周保留一个最新快照。</summary>
        public int KeepWeeklyForWeeks { get; set; } = 8;

        /// <summary>最近 N 月内每月保留一个最新快照。</summary>
        public int KeepMonthlyForMonths { get; set; } = 12;
    }
}
