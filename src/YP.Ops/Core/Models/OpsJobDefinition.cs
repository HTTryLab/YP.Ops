using System.Collections.Generic;
using YP.Ops.Core.Abstractions;

namespace YP.Ops.Core.Models
{
    /// <summary>一个已注册的运维作业定义。</summary>
    public class OpsJobDefinition
    {
        public string Name { get; set; }

        public string Description { get; set; }

        public IOpsBackupProvider Provider { get; set; }

        public IDictionary<string, string> Parameters { get; set; } = new Dictionary<string, string>();

        /// <summary>五段或六段 Cron 表达式；为空表示只手动触发。</summary>
        public string Cron { get; set; }

        public bool Enabled { get; set; } = true;

        public bool RunOnStartup { get; set; }

        public int StartupDelaySeconds { get; set; } = 10;

        /// <summary>单次执行的最长秒数，默认 4 小时；大库逻辑还原需要更长窗口。</summary>
        public int TimeoutSeconds { get; set; } = 14400;
    }
}
