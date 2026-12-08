using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Xunit;
using YP.Ops.Core.Models;
using YP.Ops.Helpers;
using YP.Ops.Options;
using YP.Ops.Providers;

namespace YP.Ops.Tests
{
    public class FileBackupProviderTests
    {
        [Fact]
        public async Task Backup_And_Restore_RoundTrip()
        {
            var root = TempDirectory.Create();
            var source = Path.Combine(root, "source");
            Directory.CreateDirectory(source);
            File.WriteAllText(Path.Combine(source, "a.txt"), "hello ops");

            var options = new FileBackupOptions();
            options.Sources.Add(source);
            var provider = new FileBackupProvider(options);
            var backup = await provider.BackupAsync(new BackupContext
            {
                JobName = "files",
                WorkingDirectory = Path.Combine(root, "work"),
                Parameters = new Dictionary<string, string>()
            });

            Assert.True(backup.Success, backup.ErrorMessage);
            Assert.True(File.Exists(backup.ArtifactPath));
            Assert.True(ChecksumHelper.Verify(backup.ArtifactPath, backup.ChecksumSha256));

            var parameters = new Dictionary<string, string>(backup.Metadata)
            {
                ["TargetPath"] = Path.Combine(root, "restored")
            };
            var restore = await provider.RestoreAsync(new RestoreContext
            {
                JobName = "files",
                ArtifactPath = backup.ArtifactPath,
                ArtifactFormat = backup.Format,
                Parameters = parameters,
                Overwrite = true
            });

            Assert.True(restore.Success, restore.Message);
            Assert.Equal("hello ops", File.ReadAllText(Path.Combine(root, "restored", "a.txt")));
        }

        [Fact]
        public async Task ExcludePatterns_Are_Applied()
        {
            var root = TempDirectory.Create();
            var source = Path.Combine(root, "source");
            Directory.CreateDirectory(source);
            File.WriteAllText(Path.Combine(source, "keep.txt"), "keep");
            File.WriteAllText(Path.Combine(source, "drop.tmp"), "drop");

            var options = new FileBackupOptions();
            options.Sources.Add(source);
            options.ExcludePatterns.Add("*.tmp");
            var provider = new FileBackupProvider(options);
            var backup = await provider.BackupAsync(new BackupContext
            {
                JobName = "files",
                WorkingDirectory = Path.Combine(root, "work"),
                Parameters = new Dictionary<string, string>()
            });

            Assert.True(backup.Success);
            Assert.Equal("1", backup.Metadata["FileCount"]);
        }

        [Fact]
        public async Task Encrypted_Backup_Can_Be_Restored_With_Password()
        {
            var root = TempDirectory.Create();
            var source = Path.Combine(root, "source");
            Directory.CreateDirectory(source);
            File.WriteAllText(Path.Combine(source, "secret.txt"), "classified");

            var options = new FileBackupOptions { Encrypt = true, EncryptionPassword = "p@ssw0rd" };
            options.Sources.Add(source);
            var provider = new FileBackupProvider(options);
            var backup = await provider.BackupAsync(new BackupContext
            {
                JobName = "secure",
                WorkingDirectory = Path.Combine(root, "work"),
                Parameters = new Dictionary<string, string>()
            });

            Assert.True(backup.Success, backup.ErrorMessage);
            var parameters = new Dictionary<string, string>(backup.Metadata)
            {
                ["TargetPath"] = Path.Combine(root, "restored")
            };
            var restore = await provider.RestoreAsync(new RestoreContext
            {
                JobName = "secure",
                ArtifactPath = backup.ArtifactPath,
                ArtifactFormat = backup.Format,
                Parameters = parameters,
                Overwrite = true
            });

            Assert.True(restore.Success, restore.Message);
            Assert.Equal("classified", File.ReadAllText(Path.Combine(root, "restored", "secret.txt")));
        }
    }
}
