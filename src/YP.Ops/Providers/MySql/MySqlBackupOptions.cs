namespace YP.Ops.Providers.MySql
{
    /// <summary>
    /// MySQL 备份选项。默认使用纯托管实现（MySqlConnector），不依赖外部命令行工具；
    /// 需要官方 mysqldump 的全部导出能力时，可设置 UseManagedProvider = false 回退。
    /// </summary>
    public class MySqlBackupOptions
    {
        /// <summary>是否使用纯托管备份实现，默认 true；设为 false 时回退到 mysqldump / mysql。</summary>
        public bool UseManagedProvider { get; set; } = true;

        /// <summary>回退模式下 mysqldump 可执行文件路径；纯托管模式忽略。</summary>
        public string MysqldumpPath { get; set; } = "mysqldump";

        /// <summary>回退模式下 mysql 可执行文件路径；纯托管模式忽略。</summary>
        public string MysqlPath { get; set; } = "mysql";

        public string Host { get; set; } = "127.0.0.1";

        public int Port { get; set; } = 3306;

        public string User { get; set; } = "root";

        public string Password { get; set; }

        public string Database { get; set; }

        public int TimeoutSeconds { get; set; } = 3600;

        /// <summary>纯托管模式：单个 INSERT 语句最多包含的行数，默认 100。</summary>
        public int BatchSize { get; set; } = 100;

        /// <summary>纯托管模式：是否导出视图，默认 true。</summary>
        public bool IncludeViews { get; set; } = true;

        /// <summary>纯托管模式：是否导出触发器，默认 true。</summary>
        public bool IncludeTriggers { get; set; } = true;

        /// <summary>纯托管模式：是否导出存储过程与函数，默认 true。</summary>
        public bool IncludeRoutines { get; set; } = true;

        /// <summary>追加到 mysqldump 的额外参数，如 "--ignore-table=db.logs"；纯托管模式忽略。</summary>
        public string AdditionalDumpArguments { get; set; }

        /// <summary>追加到 mysql 还原的额外参数；纯托管模式忽略。</summary>
        public string AdditionalRestoreArguments { get; set; }
    }
}
