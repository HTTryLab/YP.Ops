using System;

namespace YP.Ops.Core.Models
{
    /// <summary>一次备份编排的结果。</summary>
    public class BackupExecution
    {
        public bool Success { get; set; }

        public string JobName { get; set; }

        public string ArtifactId { get; set; }

        public string Message { get; set; }

        public Exception Error { get; set; }

        public ExecutionRecord Record { get; set; }
    }

    /// <summary>一次还原编排的结果。</summary>
    public class RestoreExecution
    {
        public bool Success { get; set; }

        public string JobName { get; set; }

        public string ArtifactId { get; set; }

        public string Message { get; set; }

        public Exception Error { get; set; }

        public ExecutionRecord Record { get; set; }
    }
}
