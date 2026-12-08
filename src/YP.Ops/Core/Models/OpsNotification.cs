using System;

namespace YP.Ops.Core.Models
{
    /// <summary>通知消息（仅发送失败或异常状态）。</summary>
    public class OpsNotification
    {
        public string JobName { get; set; }

        public ExecutionStatus Status { get; set; }

        public string Message { get; set; }

        public Exception Error { get; set; }

        public DateTimeOffset OccurredAtUtc { get; set; } = DateTimeOffset.UtcNow;
    }
}
