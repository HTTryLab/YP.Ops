using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using YP.Ops.Core.Models;

namespace YP.Ops.Dashboard
{
    /// <summary>把 IOpsService 的作业、历史与制品聚合为看板快照。</summary>
    internal static class OpsDashboardData
    {
        public static async Task<OpsOverview> BuildAsync(IOpsService ops, CancellationToken cancellationToken = default)
        {
            if (ops == null) throw new ArgumentNullException(nameof(ops));

            var overview = new OpsOverview
            {
                GeneratedAtUtc = DateTimeOffset.UtcNow,
                Summary = new OpsOverviewSummary()
            };

            var jobs = ops.GetJobs() ?? new List<OpsJobDefinition>();
            overview.Summary.TotalJobs = jobs.Count;
            overview.Summary.EnabledJobs = jobs.Count(j => j.Enabled);

            foreach (var job in jobs)
            {
                var history = await ops.GetHistoryAsync(job.Name, 50, cancellationToken).ConfigureAwait(false);
                var artifacts = await ops.ListArtifactsAsync(job.Name, cancellationToken).ConfigureAwait(false);

                if (history != null)
                {
                    overview.Summary.SucceededRuns += history.Count(h => h.Status == ExecutionStatus.Succeeded);
                    overview.Summary.FailedRuns += history.Count(h => h.Status == ExecutionStatus.Failed);
                    overview.Summary.SkippedRuns += history.Count(h => h.Status == ExecutionStatus.Skipped);
                }

                if (artifacts != null) overview.Summary.ArtifactCount += artifacts.Count;

                var last = history?.FirstOrDefault();
                var item = new OpsOverviewJob
                {
                    Name = job.Name,
                    Description = job.Description,
                    Provider = job.Provider?.Name,
                    Kind = job.Provider?.Kind.ToString(),
                    Cron = job.Cron,
                    Enabled = job.Enabled,
                    RunOnStartup = job.RunOnStartup,
                    TimeoutSeconds = job.TimeoutSeconds,
                    LastStatus = last?.Status.ToString(),
                    LastMessage = last?.Message,
                    LastRunUtc = last?.StartUtc,
                    LastDurationMs = last?.DurationMs ?? 0
                };

                if (history != null)
                {
                    item.RecentHistory.AddRange(history.Take(5).Select(h => new OpsOverviewHistory
                    {
                        Id = h.Id,
                        Operation = h.Operation.ToString(),
                        Trigger = h.Trigger.ToString(),
                        Status = h.Status.ToString(),
                        StartUtc = h.StartUtc,
                        EndUtc = h.EndUtc,
                        DurationMs = h.DurationMs,
                        Message = h.Message,
                        ArtifactId = h.ArtifactId
                    }));
                }

                if (artifacts != null)
                {
                    item.RecentArtifacts.AddRange(artifacts.Take(5).Select(a => new OpsOverviewArtifact
                    {
                        Id = a.Id,
                        CreatedAtUtc = a.CreatedAtUtc,
                        RelativePath = a.RelativePath,
                        SizeBytes = a.SizeBytes,
                        ChecksumSha256 = a.ChecksumSha256,
                        Format = a.Format.ToString()
                    }));
                }

                overview.Jobs.Add(item);
            }

            return overview;
        }
    }
}
