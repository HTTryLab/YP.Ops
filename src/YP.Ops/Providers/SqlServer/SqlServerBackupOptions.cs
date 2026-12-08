using YP.Ops.Core.Models;

namespace YP.Ops.Providers.SqlServer
{
    public enum SqlBackupType
    {
        Full,
        Differential,
        Log
    }

    /// <summary>
    /// SQL Server 备份选项。注意：BACKUP/RESTORE 在数据库服务端执行，
    /// 路径必须对 SQL Server 服务账号可见（本机路径或共享 UNC 路径）。
    /// </summary>
    public class SqlServerBackupOptions
    {
        public string ConnectionString { get; set; }

        public string Database { get; set; }

        public SqlBackupType BackupType { get; set; } = SqlBackupType.Full;

        /// <summary>是否使用 WITH COMPRESSION（SQL Server 2008 Enterprise+）。</summary>
        public bool UseCompression { get; set; } = true;

        public int CommandTimeoutSeconds { get; set; } = 3600;

        /// <summary>追加到 WITH 子句的额外选项，例如 "CHECKSUM, STATS = 10"。</summary>
        public string AdditionalOptions { get; set; }

        /// <summary>还原时是否强制覆盖现有数据库。</summary>
        public bool ReplaceOnRestore { get; set; } = true;

        public BackupKind Kind => BackupKind.Database;
    }
}
