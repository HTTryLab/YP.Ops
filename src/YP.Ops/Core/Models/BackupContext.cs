using System;
using System.Collections.Generic;
using Microsoft.Extensions.Logging;

namespace YP.Ops.Core.Models
{
    /// <summary>备份执行上下文。</summary>
    public class BackupContext
    {
        public string JobName { get; set; }

        public IDictionary<string, string> Parameters { get; set; } = new Dictionary<string, string>();

        public string WorkingDirectory { get; set; }

        public TriggerKind Trigger { get; set; }

        public DateTimeOffset TriggeredAtUtc { get; set; } = DateTimeOffset.UtcNow;

        public ILogger Logger { get; set; }
    }
}
