using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Cronos;
using Microsoft.Extensions.DependencyInjection;
#if !NETSTANDARD1_6
using Microsoft.Extensions.Hosting;
#endif
using Microsoft.Extensions.Logging;
using YP.Ops.Core.Models;

namespace YP.Ops
{
    /// <summary>
    /// 进程内 Cron 调度器。每次循环计算所有作业的下一次触发时间并等待最近的那个；
    /// 不同作业可并行，同一作业由 IJobLock 串行化。
    /// </summary>
#if NETSTANDARD1_6
    public class OpsScheduler : IDisposable
    {
        private CancellationTokenSource _source;
        private Task _running;
#else
    public class OpsScheduler : BackgroundService
    {
#endif
        private readonly IOpsJobRegistry _registry;
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<OpsScheduler> _logger;

        public OpsScheduler(IOpsJobRegistry registry, IServiceScopeFactory scopeFactory, ILogger<OpsScheduler> logger)
        {
            _registry = registry;
            _scopeFactory = scopeFactory;
            _logger = logger;
        }

#if NETSTANDARD1_6
        /// <summary>.NET Core 1.x 没有 IHostedService：需在应用启动后显式调用此方法。</summary>
        public Task StartAsync(CancellationToken cancellationToken = default)
        {
            if (_running != null) return _running;
            _source = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _running = Task.Run(() => ExecuteAsync(_source.Token));
            return Task.CompletedTask;
        }

        public async Task StopAsync(CancellationToken cancellationToken = default)
        {
            if (_source == null) return;
            _source.Cancel();
            try
            {
                if (_running != null) await _running.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
        }

        public void Dispose()
        {
            _source?.Cancel();
            _source?.Dispose();
            _source = null;
            _running = null;
        }

        private async Task ExecuteAsync(CancellationToken stoppingToken)
#else
        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
#endif
        {
            _logger.LogInformation("YP.Ops 调度器已启动，共 {Count} 个作业", _registry.Jobs.Count);
            var scheduled = new List<ScheduledJob>();

            foreach (var job in _registry.Jobs.Where(j => j.Enabled))
            {
                if (!string.IsNullOrWhiteSpace(job.Cron))
                {
                    try
                    {
                        scheduled.Add(new ScheduledJob(job, CronExpression.Parse(job.Cron)));
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(0, ex, "作业 {JobName} 的 Cron 表达式无效：{Cron}", job.Name, job.Cron);
                    }
                }

                if (job.RunOnStartup)
                {
                    _ = RunStartupAsync(job, stoppingToken);
                }
            }

            while (!stoppingToken.IsCancellationRequested)
            {
                ScheduledJob next = null;
                var nextTime = DateTime.SpecifyKind(DateTime.MaxValue, DateTimeKind.Utc);

                foreach (var item in scheduled)
                {
                    try
                    {
                        var occurrence = item.Expression.GetNextOccurrence(DateTime.UtcNow, TimeZoneInfo.Local);
                        if (occurrence.HasValue && occurrence.Value < nextTime)
                        {
                            nextTime = occurrence.Value;
                            next = item;
                        }
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(0, ex, "计算作业 {JobName} 下次执行时间失败", item.Job.Name);
                    }
                }

                if (next == null)
                {
                    await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken).ConfigureAwait(false);
                    continue;
                }

                var delay = nextTime - DateTime.UtcNow;
                if (delay > TimeSpan.Zero)
                {
                    await Task.Delay(delay, stoppingToken).ConfigureAwait(false);
                }

                try
                {
                    using (var scope = _scopeFactory.CreateScope())
                    {
                        var executor = scope.ServiceProvider.GetRequiredService<JobExecutor>();
                        await executor.BackupAsync(next.Job, TriggerKind.Scheduled, stoppingToken).ConfigureAwait(false);
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(0, ex, "定时作业 {JobName} 执行失败", next.Job.Name);
                }
            }

            _logger.LogInformation("YP.Ops 调度器已停止");
        }

        private async Task RunStartupAsync(OpsJobDefinition job, CancellationToken stoppingToken)
        {
            try
            {
                if (job.StartupDelaySeconds > 0)
                    await Task.Delay(TimeSpan.FromSeconds(job.StartupDelaySeconds), stoppingToken).ConfigureAwait(false);

                using (var scope = _scopeFactory.CreateScope())
                {
                    var executor = scope.ServiceProvider.GetRequiredService<JobExecutor>();
                    await executor.BackupAsync(job, TriggerKind.Startup, stoppingToken).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
            }
            catch (Exception ex)
            {
                _logger.LogError(0, ex, "启动作业 {JobName} 执行失败", job.Name);
            }
        }

        private sealed class ScheduledJob
        {
            public ScheduledJob(OpsJobDefinition job, CronExpression expression)
            {
                Job = job;
                Expression = expression;
            }

            public OpsJobDefinition Job { get; }
            public CronExpression Expression { get; }
        }
    }
}
