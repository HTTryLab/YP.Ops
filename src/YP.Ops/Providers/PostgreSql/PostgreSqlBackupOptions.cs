namespace YP.Ops.Providers.PostgreSql
{
    public enum PgDumpFormat
    {
        /// <summary>自定义格式（.dump），需 pg_restore 还原。</summary>
        Custom,
        /// <summary>纯 SQL 文本（.sql），需 psql 还原。</summary>
        Plain
    }

    /// <summary>PostgreSQL 备份选项。口令通过 PGPASSWORD 环境变量传递。</summary>
    public class PostgreSqlBackupOptions
    {
        public string PgDumpPath { get; set; } = "pg_dump";

        public string PgRestorePath { get; set; } = "pg_restore";

        public string PsqlPath { get; set; } = "psql";

        public string Host { get; set; } = "127.0.0.1";

        public int Port { get; set; } = 5432;

        public string User { get; set; } = "postgres";

        public string Password { get; set; }

        public string Database { get; set; }

        public PgDumpFormat Format { get; set; } = PgDumpFormat.Custom;

        public int TimeoutSeconds { get; set; } = 3600;

        public string AdditionalDumpArguments { get; set; }

        public string AdditionalRestoreArguments { get; set; }
    }
}
