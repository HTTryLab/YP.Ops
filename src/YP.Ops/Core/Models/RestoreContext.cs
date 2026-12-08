using System;
using System.Collections.Generic;
using Microsoft.Extensions.Logging;

namespace YP.Ops.Core.Models
{
    /// <summary>还原执行上下文。</summary>
    public class RestoreContext
    {
        public string JobName { get; set; }

        /// <summary>归档制品的本地路径。</summary>
        public string ArtifactPath { get; set; }

        public ArtifactFormat ArtifactFormat { get; set; } = ArtifactFormat.File;

        /// <summary>作业参数 + 制品元数据（含 ArtifactId、ArtifactChecksum）。</summary>
        public IDictionary<string, string> Parameters { get; set; } = new Dictionary<string, string>();

        /// <summary>是否允许覆盖现有目标。</summary>
        public bool Overwrite { get; set; }

        public DateTimeOffset RequestedAtUtc { get; set; } = DateTimeOffset.UtcNow;

        public ILogger Logger { get; set; }
    }
}
