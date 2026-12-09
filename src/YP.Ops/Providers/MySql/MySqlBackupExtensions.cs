using System;
using YP.Ops.Core.Abstractions;
using YP.Ops.Providers.MySql;

namespace YP.Ops
{
    public static class MySqlBackupExtensions
    {
        public static OpsBuilder AddMySqlBackup(this OpsBuilder ops, string name, Action<MySqlBackupOptions> configure)
        {
            return ops.AddJob(name, job => job.AddMySqlBackup(configure));
        }

        public static OpsJobBuilder AddMySqlBackup(this OpsJobBuilder job, Action<MySqlBackupOptions> configure)
        {
            var options = new MySqlBackupOptions();
            configure?.Invoke(options);
            return job.UseProvider(options.UseManagedProvider
                ? (IOpsBackupProvider)new MySqlManagedBackupProvider(options)
                : new MySqlBackupProvider(options));
        }
    }
}
