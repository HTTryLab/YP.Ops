using System;

namespace YP.Ops.Core.Models
{
    /// <summary>一次作业执行记录。</summary>
    public class ExecutionRecord
    {
        public string Id { get; set; }

        public string JobName { get; set; }

        public OperationKind Operation { get; set; }

        public TriggerKind Trigger { get; set; }

        public ExecutionStatus Status { get; set; }

        public DateTimeOffset StartUtc { get; set; }

        public DateTimeOffset EndUtc { get; set; }

        public long DurationMs { get; set; }

        public string Message { get; set; }

        public string Error { get; set; }

        public string ArtifactId { get; set; }
    }
}
