using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;
using YP.Ops.Core.Models;

namespace YP.Ops.Tests
{
    public class ZeroConfigTests
    {
        [Fact]
        public void AddOps_Without_Arguments_Registers_File_Job_With_Defaults()
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddOps();

            using (var provider = services.BuildServiceProvider())
            {
                var jobs = provider.GetRequiredService<IOpsService>().GetJobs();
                var fileJob = Assert.Single(jobs, j => j.Name == OpsDefaults.FileJobName);

                Assert.Equal(OpsDefaults.Cron, fileJob.Cron);
                Assert.True(fileJob.RunOnStartup);
                Assert.Equal(BackupKind.File, fileJob.Provider.Kind);
            }
        }

        [Fact]
        public void AddOps_Auto_Detects_Sqlite_ConnectionString()
        {
            var root = TempDirectory.Create();
            var database = Path.Combine(root, "app.db");
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string>
                {
                    ["ConnectionStrings:AppDb"] = $"Data Source={database}"
                })
                .Build();

            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton<IConfiguration>(configuration);
            services.AddOps();

            using (var provider = services.BuildServiceProvider())
            {
                var jobs = provider.GetRequiredService<IOpsService>().GetJobs();
                var databaseJob = Assert.Single(jobs, j => j.Name == "db-AppDb");

                Assert.Equal("SQLite", databaseJob.Provider.Name);
                Assert.Equal(OpsDefaults.Cron, databaseJob.Cron);
            }
        }

        [Fact]
        public void AddOps_With_Explicit_Options_Does_Not_Auto_Register_Jobs()
        {
            var root = TempDirectory.Create();
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddOps(ops => ops.BackupRoot = Path.Combine(root, "backups"));

            using (var provider = services.BuildServiceProvider())
            {
                var jobs = provider.GetRequiredService<IOpsService>().GetJobs();
                Assert.Empty(jobs);
            }
        }
    }
}
