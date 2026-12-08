namespace YP.Ops.Providers.Sqlite
{
    /// <summary>SQLite 备份选项。可用 ConnectionString 或 DatabasePath 指定数据库。</summary>
    public class SqliteBackupOptions
    {
        public string ConnectionString { get; set; }

        public string DatabasePath { get; set; }

        public int CommandTimeoutSeconds { get; set; } = 600;

        /// <summary>还原时是否把现有目标文件另存为 .bak 副本。</summary>
        public bool BackupTargetBeforeRestore { get; set; } = true;
    }
}
