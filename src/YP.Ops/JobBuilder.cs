using System;
using System.Collections.Generic;
using YP.Ops.Core.Abstractions;
using YP.Ops.Core.Models;

namespace YP.Ops
{
    /// <summary>单个作业的流式配置入口。</summary>
    public sealed class OpsJobBuilder
    {
        public OpsJobBuilder(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("作业名不能为空", nameof(name));
            Name = name;
        }

        public string Name { get; }

        public string Description { get; set; }

        /// <summary>Cron 表达式，如 "0 2 * * *"；留空表示仅手动触发。</summary>
        public string Cron { get; set; }

        public bool Enabled { get; set; } = true;

        public bool RunOnStartup { get; set; }

        public int StartupDelaySeconds { get; set; } = 10;

        /// <summary>单次执行的最长秒数，默认 4 小时；大库逻辑还原需要更长窗口。</summary>
        public int TimeoutSeconds { get; set; } = 14400;

        public IDictionary<string, string> Parameters { get; } = new Dictionary<string, string>();

        internal IOpsBackupProvider Provider { get; private set; }

        /// <summary>设置该作业使用的备份提供者（各 Provider 包提供对应的 UseXxxBackup 扩展方法）。</summary>
        public OpsJobBuilder UseProvider(IOpsBackupProvider provider)
        {
            Provider = provider ?? throw new ArgumentNullException(nameof(provider));
            return this;
        }

        public OpsJobBuilder WithParameter(string key, string value)
        {
            Parameters[key] = value;
            return this;
        }

        public OpsJobBuilder WithDescription(string description)
        {
            Description = description;
            return this;
        }

        internal OpsJobDefinition Build()
        {
            if (Provider == null)
                throw new InvalidOperationException($"作业 {Name} 未配置备份提供者");

            return new OpsJobDefinition
            {
                Name = Name,
                Description = Description,
                Provider = Provider,
                Parameters = new Dictionary<string, string>(Parameters),
                Cron = Cron,
                Enabled = Enabled,
                RunOnStartup = RunOnStartup,
                StartupDelaySeconds = StartupDelaySeconds,
                TimeoutSeconds = TimeoutSeconds
            };
        }
    }
}
