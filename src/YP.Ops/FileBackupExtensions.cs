using System;
using YP.Ops.Options;
using YP.Ops.Providers;

namespace YP.Ops
{
    /// <summary>文件备份的注册扩展。</summary>
    public static class FileBackupExtensions
    {
        public static OpsBuilder AddFileBackup(this OpsBuilder ops, string name, Action<FileBackupOptions> configure = null)
        {
            return ops.AddJob(name, job => job.AddFileBackup(configure));
        }

        public static OpsJobBuilder AddFileBackup(this OpsJobBuilder job, Action<FileBackupOptions> configure = null)
        {
            var options = new FileBackupOptions();
            configure?.Invoke(options);
            return job.UseProvider(new FileBackupProvider(options));
        }
    }
}
