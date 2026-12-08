using System;
using System.Collections.Generic;
using Microsoft.Extensions.DependencyInjection;
using YP.Ops.Core.Abstractions;
using YP.Ops.Core.Models;
using YP.Ops.Options;

namespace YP.Ops
{
    /// <summary>运维能力组装器：注册作业与可替换的基础设施组件。</summary>
    public sealed class OpsBuilder
    {
        internal readonly List<OpsJobDefinition> Definitions = new List<OpsJobDefinition>();

        public OpsBuilder(IServiceCollection services, OpsOptions options)
        {
            Services = services;
            Options = options;
        }

        public IServiceCollection Services { get; }

        public OpsOptions Options { get; }

        public OpsBuilder AddJob(string name, Action<OpsJobBuilder> configure)
        {
            if (Definitions.Exists(d => string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException($"作业 {name} 已注册");

            var builder = new OpsJobBuilder(name);
            configure?.Invoke(builder);
            Definitions.Add(builder.Build());
            return this;
        }

        /// <summary>给最近添加的一个作业设置描述。</summary>
        public OpsBuilder WithDescription(string description)
        {
            Last().Description = description;
            return this;
        }

        /// <summary>给最近添加的一个作业设置参数。</summary>
        public OpsBuilder WithParameter(string key, string value)
        {
            Last().Parameters[key] = value;
            return this;
        }

        /// <summary>给最近添加的一个作业设置 Cron 表达式。</summary>
        public OpsBuilder WithCron(string cron)
        {
            Last().Cron = cron;
            return this;
        }

        /// <summary>让最近添加的一个作业在宿主启动后自动执行一次。</summary>
        public OpsBuilder WithStartup(bool runOnStartup = true, int delaySeconds = 10)
        {
            var job = Last();
            job.RunOnStartup = runOnStartup;
            job.StartupDelaySeconds = delaySeconds;
            return this;
        }

        private OpsJobDefinition Last()
        {
            if (Definitions.Count == 0) throw new InvalidOperationException("请先添加一个作业");
            return Definitions[Definitions.Count - 1];
        }

        public OpsBuilder UseStore<TStore>() where TStore : class, IBackupStore
        {
            Services.AddSingleton<IBackupStore, TStore>();
            return this;
        }

        public OpsBuilder UseRetention<TPolicy>() where TPolicy : class, IRetentionPolicy
        {
            Services.AddSingleton<IRetentionPolicy, TPolicy>();
            return this;
        }

        public OpsBuilder UseLock<TLock>() where TLock : class, IJobLock
        {
            Services.AddSingleton<IJobLock, TLock>();
            return this;
        }

        public OpsBuilder UseExecutionLog<TLog>() where TLog : class, IExecutionLog
        {
            Services.AddSingleton<IExecutionLog, TLog>();
            return this;
        }

        public OpsBuilder AddNotifier<TNotifier>() where TNotifier : class, IOpsNotifier
        {
            Services.AddSingleton<IOpsNotifier, TNotifier>();
            return this;
        }
    }
}
