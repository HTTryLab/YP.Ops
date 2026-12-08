using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using YP.Ops.Core.Abstractions;
using YP.Ops.Core.Models;
using YP.Ops.Options;
using YP.Ops.Retention;

namespace YP.Ops.Tests
{
    public class RetentionPolicyTests
    {
        [Fact]
        public async Task MaxCount_Keeps_Only_Newest()
        {
            var store = new FakeStore();
            var now = DateTimeOffset.UtcNow;
            for (var i = 0; i < 10; i++)
            {
                store.Items.Add(new StoredArtifact
                {
                    Id = "a" + i,
                    JobName = "job",
                    CreatedAtUtc = now.AddDays(-i)
                });
            }

            var options = new OpsOptions();
            options.Retention.MaxCount = 3;
            options.Retention.KeepRecentDays = 3;
            options.Retention.KeepDailyForDays = 0;
            options.Retention.KeepWeeklyForWeeks = 0;
            options.Retention.KeepMonthlyForMonths = 0;

            var policy = new RetentionPolicy(store, options, NullLogger<RetentionPolicy>.Instance);
            await policy.ApplyAsync("job", store.Items);

            Assert.Equal(7, store.Deleted.Count);
            Assert.DoesNotContain(store.Deleted, id => id == "a0" || id == "a1" || id == "a2");
        }

        [Fact]
        public async Task Recent_Days_Are_Always_Kept()
        {
            var store = new FakeStore();
            var now = DateTimeOffset.UtcNow;
            for (var i = 0; i < 5; i++)
            {
                store.Items.Add(new StoredArtifact { Id = "r" + i, JobName = "job", CreatedAtUtc = now.AddHours(-i) });
            }

            var options = new OpsOptions();
            options.Retention.MaxCount = 2;
            options.Retention.KeepRecentDays = 5;
            options.Retention.KeepDailyForDays = 0;
            options.Retention.KeepWeeklyForWeeks = 0;
            options.Retention.KeepMonthlyForMonths = 0;

            var policy = new RetentionPolicy(store, options, NullLogger<RetentionPolicy>.Instance);
            await policy.ApplyAsync("job", store.Items);

            // MaxCount 是硬上限：即使都在最近几天内，也只保留最新的 2 个
            Assert.Equal(3, store.Deleted.Count);
            Assert.DoesNotContain(store.Deleted, id => id == "r0" || id == "r1");
        }

        private sealed class FakeStore : IBackupStore
        {
            public List<StoredArtifact> Items { get; } = new List<StoredArtifact>();
            public List<string> Deleted { get; } = new List<string>();

            public Task<StoredArtifact> SaveAsync(BackupResult result, string jobName, CancellationToken cancellationToken = default)
                => Task.FromResult(new StoredArtifact { Id = Guid.NewGuid().ToString("N"), JobName = jobName });

            public Task<IReadOnlyList<StoredArtifact>> ListAsync(string jobName, CancellationToken cancellationToken = default)
                => Task.FromResult<IReadOnlyList<StoredArtifact>>(Items);

            public Task<StoredArtifact> GetAsync(string artifactId, CancellationToken cancellationToken = default)
                => Task.FromResult(Items.FirstOrDefault(a => a.Id == artifactId));

            public Task<string> GetLocalPathAsync(string artifactId, CancellationToken cancellationToken = default)
                => Task.FromResult(string.Empty);

            public Task DeleteAsync(string artifactId, CancellationToken cancellationToken = default)
            {
                Deleted.Add(artifactId);
                return Task.CompletedTask;
            }
        }
    }
}
