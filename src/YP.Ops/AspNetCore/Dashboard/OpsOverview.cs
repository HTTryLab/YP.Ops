using System;
using System.Collections.Generic;

namespace YP.Ops.Dashboard
{
    /// <summary>单页看板的一次聚合快照。</summary>
    public class OpsOverview
    {
        public DateTimeOffset GeneratedAtUtc { get; set; }
        public OpsOverviewSummary Summary { get; set; } = new OpsOverviewSummary();
        public List<OpsOverviewJob> Jobs { get; set; } = new List<OpsOverviewJob>();
    }

    public class OpsOverviewSummary
    {
        public int TotalJobs { get; set; }
        public int EnabledJobs { get; set; }
        public int ArtifactCount { get; set; }
        public int SucceededRuns { get; set; }
        public int FailedRuns { get; set; }
        public int SkippedRuns { get; set; }
    }

    public class OpsOverviewJob
    {
        public string Name { get; set; }
        public string Description { get; set; }
        public string Provider { get; set; }
        public string Kind { get; set; }
        public string Cron { get; set; }
        public bool Enabled { get; set; }
        public bool RunOnStartup { get; set; }
        public int TimeoutSeconds { get; set; }
        public string LastStatus { get; set; }
        public string LastMessage { get; set; }
        public DateTimeOffset? LastRunUtc { get; set; }
        public long LastDurationMs { get; set; }
        public List<OpsOverviewHistory> RecentHistory { get; set; } = new List<OpsOverviewHistory>();
        public List<OpsOverviewArtifact> RecentArtifacts { get; set; } = new List<OpsOverviewArtifact>();
    }

    public class OpsOverviewHistory
    {
        public string Id { get; set; }
        public string Operation { get; set; }
        public string Trigger { get; set; }
        public string Status { get; set; }
        public DateTimeOffset StartUtc { get; set; }
        public DateTimeOffset EndUtc { get; set; }
        public long DurationMs { get; set; }
        public string Message { get; set; }
        public string ArtifactId { get; set; }
    }

    public class OpsOverviewArtifact
    {
        public string Id { get; set; }
        public DateTimeOffset CreatedAtUtc { get; set; }
        public string RelativePath { get; set; }
        public long SizeBytes { get; set; }
        public string ChecksumSha256 { get; set; }
        public string Format { get; set; }
    }
}
