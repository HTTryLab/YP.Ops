namespace YP.Ops.Providers.MySql
{
    /// <summary>
    /// MySQL 备份选项。使用 mysqldump / mysql 命令行工具，口令通过临时 defaults-file 传递，
    /// 避免出现在进程命令行中。
    /// </summary>
    public class MySqlBackupOptions
    {
        public string MysqldumpPath { get; set; } = "mysqldump";

        public string MysqlPath { get; set; } = "mysql";

        public string Host { get; set; } = "127.0.0.1";

        public int Port { get; set; } = 3306;

        public string User { get; set; } = "root";

        public string Password { get; set; }

        public string Database { get; set; }

        public int TimeoutSeconds { get; set; } = 3600;

        /// <summary>追加到 mysqldump 的额外参数，如 "--ignore-table=db.logs"。</summary>
        public string AdditionalDumpArguments { get; set; }

        /// <summary>追加到 mysql 还原的额外参数。</summary>
        public string AdditionalRestoreArguments { get; set; }
    }
}
