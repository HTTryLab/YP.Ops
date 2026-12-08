using System;
using YP.Ops.Providers.Sqlite;

namespace YP.Ops
{
    public static class SqliteBackupExtensions
    {
        public static OpsBuilder AddSqliteBackup(this OpsBuilder ops, string name, Action<SqliteBackupOptions> configure)
        {
            return ops.AddJob(name, job => job.AddSqliteBackup(configure));
        }

        public static OpsJobBuilder AddSqliteBackup(this OpsJobBuilder job, Action<SqliteBackupOptions> configure)
        {
            var options = new SqliteBackupOptions();
            configure?.Invoke(options);
            return job.UseProvider(new SqliteBackupProvider(options));
        }
    }
}
