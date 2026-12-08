namespace YP.Ops
{
    /// <summary>零配置模式使用的合理默认值，可通过显式配置覆盖。</summary>
    public static class OpsDefaults
    {
        public const string BackupRoot = "backups";

        /// <summary>每天凌晨 2 点执行备份。</summary>
        public const string Cron = "0 2 * * *";

        /// <summary>启动后 30 秒先做一次，确保新部署也有首份备份。</summary>
        public const int StartupDelaySeconds = 30;

        public const string FileJobName = "app-files";

        public const string DatabaseJobPrefix = "db-";

        /// <summary>约定俗成的数据目录；若都不存在则退化为备份应用基目录。</summary>
        public static readonly string[] SourceCandidates =
        {
            "wwwroot",
            "App_Data",
            "uploads",
            "files",
            "data",
            "content",
            "storage"
        };

        /// <summary>默认排除构建产物、依赖目录、临时文件与备份制品自身。</summary>
        public static readonly string[] ExcludePatterns =
        {
            "bin/**",
            "obj/**",
            "backups/**",
            ".work/**",
            ".locks/**",
            "node_modules/**",
            ".git/**",
            "logs/**",
            "*.tmp",
            "*.log",
            "*.dll",
            "*.pdb",
            "*.cache",
            "*.zip",
            "*.bak",
            "*.enc",
            "*.db-shm",
            "*.db-wal"
        };
    }
}
