using System;
using YP.Ops.Providers.PostgreSql;

namespace YP.Ops
{
    public static class PostgreSqlBackupExtensions
    {
        public static OpsBuilder AddPostgreSqlBackup(this OpsBuilder ops, string name, Action<PostgreSqlBackupOptions> configure)
        {
            return ops.AddJob(name, job => job.AddPostgreSqlBackup(configure));
        }

        public static OpsJobBuilder AddPostgreSqlBackup(this OpsJobBuilder job, Action<PostgreSqlBackupOptions> configure)
        {
            var options = new PostgreSqlBackupOptions();
            configure?.Invoke(options);
            return job.UseProvider(new PostgreSqlBackupProvider(options));
        }
    }
}
