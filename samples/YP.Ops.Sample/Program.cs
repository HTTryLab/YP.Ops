using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using YP.Ops;
using YP.Ops.Core.Models;

namespace YP.Ops.Sample
{
    public static class Program
    {
        public static async Task Main(string[] args)
        {
            var root = Path.Combine(Path.GetTempPath(), "yp-ops-sample-" + Guid.NewGuid().ToString("N"));
            var source = Path.Combine(root, "source");
            var database = Path.Combine(source, "sample.db");
            Directory.CreateDirectory(source);
            File.WriteAllText(Path.Combine(source, "note.txt"), "hello ops");
            File.WriteAllText(Path.Combine(source, "ignored.tmp"), "should be excluded");

            using (var connection = new SqliteConnection($"Data Source={database}"))
            {
                connection.Open();
                using (var command = connection.CreateCommand())
                {
                    command.CommandText = "CREATE TABLE IF NOT EXISTS Demo (Id INTEGER PRIMARY KEY, Name TEXT); INSERT INTO Demo(Name) VALUES ('ops');";
                    command.ExecuteNonQuery();
                }
            }

            Console.WriteLine($"示例目录：{root}");

            var host = Host.CreateDefaultBuilder(args)
                .ConfigureServices(services =>
                {
                    services.AddOps(ops =>
                    {
                        ops.BackupRoot = Path.Combine(root, "backups");
                        ops.Retention.MaxCount = 5;
                    })
                    .AddFileBackup("app-files", file =>
                    {
                        file.Sources.Add(source);
                        file.ExcludePatterns.Add("*.tmp");
                    })
                    .WithDescription("业务文件备份")
                    .WithParameter("TargetPath", Path.Combine(root, "restored", "app-files"))
                    .AddSqliteBackup("app-db", db =>
                    {
                        db.DatabasePath = database;
                    })
                    .WithDescription("SQLite 数据库备份")
                    .WithParameter("TargetPath", Path.Combine(root, "restored", "sample-restored.db"));
                })
                .Build();

            // 不启动 Host（避免定时器常驻），直接演示手动触发
            var ops = host.Services.GetRequiredService<IOpsService>();

            foreach (var job in ops.GetJobs())
            {
                var backup = await ops.BackupAsync(job.Name);
                Console.WriteLine($"[{job.Name}] 备份 {(backup.Success ? "成功" : "失败")}：{backup.Message}");

                if (!backup.Success) continue;
                var artifacts = await ops.ListArtifactsAsync(job.Name);
                var artifact = artifacts.First();
                Console.WriteLine($"[{job.Name}] 制品 {artifact.Id}，{artifact.SizeBytes} 字节，SHA256={artifact.ChecksumSha256[..16]}...");

                var restore = await ops.RestoreAsync(job.Name, artifact.Id, overwrite: true);
                Console.WriteLine($"[{job.Name}] 还原 {(restore.Success ? "成功" : "失败")}：{restore.Message}");
            }

            var history = await ops.GetHistoryAsync("app-files");
            Console.WriteLine($"执行记录数：{history.Count}");
            Console.WriteLine("提示：定时调度请调用 host.RunAsync()；ASP.NET Core 端点见 README。");
        }
    }
}
