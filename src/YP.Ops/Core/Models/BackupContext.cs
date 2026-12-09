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

        /// <summary>
        /// 可选进度上报：(已完成数, 总数, 阶段消息)。总数未知时传 0，看板显示不确定进度。
        /// 提供者可酌情调用，未设置时不影响执行。
        /// </summary>
        public Action<int, int, string> ProgressReport { get; set; }
    }
}
