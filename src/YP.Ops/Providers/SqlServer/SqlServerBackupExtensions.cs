using System;
using YP.Ops.Providers.SqlServer;

namespace YP.Ops
{
    public static class SqlServerBackupExtensions
    {
        public static OpsBuilder AddSqlServerBackup(this OpsBuilder ops, string name, Action<SqlServerBackupOptions> configure)
        {
            return ops.AddJob(name, job => job.AddSqlServerBackup(configure));
        }

        public static OpsJobBuilder AddSqlServerBackup(this OpsJobBuilder job, Action<SqlServerBackupOptions> configure)
        {
            var options = new SqlServerBackupOptions();
            configure?.Invoke(options);
            return job.UseProvider(new SqlServerBackupProvider(options));
        }
    }
}
