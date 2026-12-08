using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using YP.Ops.Core.Abstractions;
using YP.Ops.Core.Models;
using YP.Ops.Options;

namespace YP.Ops.Retention
{
    /// <summary>
    /// 默认保留策略：先按「最近 N 天全部 + 每日/每周/每月各一个快照」计算保留集合，
    /// 再用 MaxCount 做硬上限裁剪，最后删除不在保留集合中的制品。
    /// </summary>
    public class RetentionPolicy : IRetentionPolicy
    {
        private readonly IBackupStore _store;
        private readonly OpsOptions _options;
        private readonly ILogger<RetentionPolicy> _logger;

        public RetentionPolicy(IBackupStore store, OpsOptions options, ILogger<RetentionPolicy> logger)
        {
            _store = store;
            _options = options ?? new OpsOptions();
            _logger = logger;
        }

        public async Task ApplyAsync(string jobName, IReadOnlyList<StoredArtifact> artifacts, CancellationToken cancellationToken = default)
        {
            var settings = _options.Retention ?? new RetentionOptions();
            var now = DateTimeOffset.UtcNow;
            var keep = new HashSet<string>(StringComparer.Ordinal);
            var days = new HashSet<string>();
            var weeks = new HashSet<string>();
            var months = new HashSet<string>();

            foreach (var artifact in artifacts.OrderByDescending(a => a.CreatedAtUtc))
            {
                var ageDays = (now - artifact.CreatedAtUtc).TotalDays;

                if (settings.KeepRecentDays > 0 && ageDays <= settings.KeepRecentDays)
                {
                    keep.Add(artifact.Id);
                    continue;
                }

                var created = artifact.CreatedAtUtc.UtcDateTime;
                if (settings.KeepDailyForDays > 0 && ageDays <= settings.KeepDailyForDays)
                {
                    var key = created.ToString("yyyy-MM-dd");
                    if (days.Add(key)) { keep.Add(artifact.Id); continue; }
                }

                if (settings.KeepWeeklyForWeeks > 0 && ageDays <= settings.KeepWeeklyForWeeks)
                {
                    var key = GetWeekKey(created);
                    if (weeks.Add(key)) { keep.Add(artifact.Id); continue; }
                }

                if (settings.KeepMonthlyForMonths > 0 && ageDays <= settings.KeepMonthlyForMonths)
                {
                    var key = created.ToString("yyyy-MM");
                    if (months.Add(key)) { keep.Add(artifact.Id); }
                }
            }

            if (settings.MaxCount > 0)
            {
                var trimmed = artifacts
                    .Where(a => keep.Contains(a.Id))
                    .OrderByDescending(a => a.CreatedAtUtc)
                    .Skip(settings.MaxCount)
                    .Select(a => a.Id)
                    .ToList();
                foreach (var id in trimmed) keep.Remove(id);
            }

            foreach (var artifact in artifacts)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (keep.Contains(artifact.Id)) continue;
                try
                {
                    await _store.DeleteAsync(artifact.Id, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(0, ex, "清理备份 {ArtifactId} 失败", artifact.Id);
                }
            }
        }

        private static string GetWeekKey(DateTime utc)
        {
            // ISO 8601 周：以周一为周首
            var date = utc.Date;
            var offset = ((int)date.DayOfWeek + 6) % 7;
            var monday = date.AddDays(-offset);
            return monday.ToString("yyyy-MM-dd");
        }
    }
}
