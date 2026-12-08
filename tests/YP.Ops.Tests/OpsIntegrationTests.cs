using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;
using YP.Ops.Core.Models;

namespace YP.Ops.Tests
{
    public class OpsIntegrationTests
    {
        [Fact]
        public async Task AddOps_Can_Backup_List_And_Restore()
        {
            var root = TempDirectory.Create();
            var source = Path.Combine(root, "source");
            Directory.CreateDirectory(source);
            File.WriteAllText(Path.Combine(source, "data.txt"), "payload");
            var target = Path.Combine(root, "restored");

            var services = new ServiceCollection();
            services.AddLogging();
            services.AddOps(ops => ops.BackupRoot = Path.Combine(root, "backups"))
                .AddFileBackup("files", file =>
                {
                    file.Sources.Add(source);
                    file.Compress = true;
                })
                .WithParameter("TargetPath", target);

            using (var provider = services.BuildServiceProvider())
            {
                var ops = provider.GetRequiredService<IOpsService>();

                var backup = await ops.BackupAsync("files");
                Assert.True(backup.Success, backup.Message);

                var artifacts = await ops.ListArtifactsAsync("files");
                Assert.Single(artifacts);

                var restore = await ops.RestoreAsync("files", artifacts[0].Id, overwrite: true);
                Assert.True(restore.Success, restore.Message);
                Assert.Equal("payload", File.ReadAllText(Path.Combine(target, "data.txt")));

                var history = await ops.GetHistoryAsync("files");
                Assert.Equal(2, history.Count);
                Assert.All(history, h => Assert.Equal(ExecutionStatus.Succeeded, h.Status));
            }
        }

        [Fact]
        public async Task Jobs_Without_Cron_Are_Manual_Only()
        {
            var root = TempDirectory.Create();
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddOps(ops => ops.BackupRoot = Path.Combine(root, "backups"))
                .AddFileBackup("manual", file => file.Sources.Add(root));

            using (var provider = services.BuildServiceProvider())
            {
                var ops = provider.GetRequiredService<IOpsService>();
                var job = Assert.Single(ops.GetJobs());
                Assert.Null(job.Cron);
                Assert.Equal("FileBackup", job.Provider.Name);
            }
        }
    }
}
