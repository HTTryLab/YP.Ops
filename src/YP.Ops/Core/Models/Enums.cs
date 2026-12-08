namespace YP.Ops.Core.Models
{
    /// <summary>备份对象类别。</summary>
    public enum BackupKind
    {
        File,
        Database,
        Configuration,
        Custom
    }

    /// <summary>制品在文件系统中的形态。</summary>
    public enum ArtifactFormat
    {
        File,
        Directory
    }

    /// <summary>作业触发方式。</summary>
    public enum TriggerKind
    {
        Scheduled,
        Manual,
        Startup,
        Api
    }

    /// <summary>执行状态。</summary>
    public enum ExecutionStatus
    {
        Succeeded,
        Failed,
        Skipped
    }

    /// <summary>执行的操作类型。</summary>
    public enum OperationKind
    {
        Backup,
        Restore
    }
}
