using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using YP.Ops.Core.Abstractions;
using YP.Ops.Core.Models;
using YP.Ops.Helpers;
using YP.Ops.Options;

namespace YP.Ops.Providers
{
    /// <summary>
    /// 文件/目录备份提供者：先复制到临时暂存区再打包（避免备份过程中文件变化），
    /// 支持通配符过滤、zip 压缩与 AES 加密；还原时校验路径穿越并支持覆盖策略。
    /// </summary>
    public class FileBackupProvider : IOpsBackupProvider
    {
        private readonly FileBackupOptions _options;

        public FileBackupProvider(FileBackupOptions options)
        {
            _options = options ?? new FileBackupOptions();
            if (_options.Encrypt && !_options.Compress)
                throw new InvalidOperationException("目录形态的备份无法加密，请启用 Compress");
        }

        public string Name => "FileBackup";

        public BackupKind Kind => BackupKind.File;

        public Task<BackupResult> BackupAsync(BackupContext context, CancellationToken cancellationToken = default)
        {
            string staging = null;
            try
            {
                if (_options.Sources.Count == 0)
                    throw new InvalidOperationException("文件备份至少需要一个 Sources 路径");

                var work = string.IsNullOrEmpty(context.WorkingDirectory) ? Path.GetTempPath() : context.WorkingDirectory;
                PathHelper.EnsureDirectory(work);
                staging = Path.Combine(work, "staging-" + Guid.NewGuid().ToString("N"));
                PathHelper.EnsureDirectory(staging);

                var sourcePaths = new List<string>();
                var fileCount = 0;

                for (var i = 0; i < _options.Sources.Count; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var source = ResolvePath(_options.Sources[i]);
                    if (!File.Exists(source) && !Directory.Exists(source))
                    {
                        context.Logger?.LogWarning("备份源不存在，已跳过：{Source}", source);
                        continue;
                    }

                    var prefix = "s" + i;
                    var targetRoot = Path.Combine(staging, prefix);
                    PathHelper.EnsureDirectory(targetRoot);

                    if (File.Exists(source))
                    {
                        File.Copy(source, Path.Combine(targetRoot, Path.GetFileName(source)), true);
                        fileCount++;
                    }
                    else
                    {
                        var option = _options.Recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
                        foreach (var file in Directory.GetFiles(source, "*", option))
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            var relative = GetRelative(source, file);
                            var normalized = relative.Replace(Path.DirectorySeparatorChar, '/').Replace(Path.AltDirectorySeparatorChar, '/');
                            if (_options.IncludePatterns.Count > 0 && !PathHelper.MatchesAny(normalized, _options.IncludePatterns)) continue;
                            if (PathHelper.MatchesAny(normalized, _options.ExcludePatterns)) continue;

                            var destination = Path.Combine(targetRoot, relative);
                            PathHelper.EnsureDirectory(Path.GetDirectoryName(destination));
                            File.Copy(file, destination, true);
                            fileCount++;
                        }
                    }

                    sourcePaths.Add(source);
                }

                if (sourcePaths.Count == 0) throw new InvalidOperationException("所有备份源均不存在");

                string artifactPath;
                ArtifactFormat format;
                var stamp = DateTimeOffset.UtcNow.ToString("yyyyMMdd-HHmmss");

                if (_options.Compress)
                {
                    artifactPath = Path.Combine(work, PathHelper.SanitizeFileName(context.JobName) + "-" + stamp + ".zip");
                    CreateZip(staging, artifactPath, cancellationToken);
                    PathHelper.SafeDeleteDirectory(staging);

                    if (_options.Encrypt)
                    {
                        var encrypted = artifactPath + ".enc";
                        EncryptionHelper.EncryptFile(artifactPath, encrypted, _options.EncryptionPassword);
                        PathHelper.SafeDeleteFile(artifactPath);
                        artifactPath = encrypted;
                    }
                    format = ArtifactFormat.File;
                }
                else
                {
                    artifactPath = staging;
                    format = ArtifactFormat.Directory;
                    staging = null; // 目录形态由 Store 接管，不在失败时清理
                }

                var checksum = ChecksumHelper.ComputeSha256(artifactPath);
                var size = new FileInfo(artifactPath).Length;
                var result = BackupResult.Ok(artifactPath, format, size, checksum);
                result.Metadata["SourcePaths"] = string.Join("|", sourcePaths);
                result.Metadata["FileCount"] = fileCount.ToString();
                result.Metadata["Compressed"] = _options.Compress.ToString();
                result.Metadata["Encrypted"] = _options.Encrypt.ToString();
                context.Logger?.LogInformation("文件备份完成：{Count} 个文件，{Bytes} 字节", fileCount, size);
                return Task.FromResult(result);
            }
            catch (Exception ex)
            {
                context.Logger?.LogError(0, ex, "文件备份失败");
                return Task.FromResult(BackupResult.Fail(ex.Message, ex));
            }
            finally
            {
                if (staging != null) PathHelper.SafeDeleteDirectory(staging);
            }
        }

        public Task<RestoreResult> RestoreAsync(RestoreContext context, CancellationToken cancellationToken = default)
        {
            var tempFiles = new List<string>();
            try
            {
                if (!File.Exists(context.ArtifactPath) && !Directory.Exists(context.ArtifactPath))
                    throw new FileNotFoundException("备份制品不存在", context.ArtifactPath);

                var encrypted = string.Equals(Get(context, "Encrypted"), bool.TrueString, StringComparison.OrdinalIgnoreCase);
                var package = context.ArtifactPath;
                if (encrypted)
                {
                    var password = Get(context, "EncryptionPassword");
                    if (string.IsNullOrEmpty(password)) password = _options.EncryptionPassword;
                    if (string.IsNullOrEmpty(password)) throw new InvalidOperationException("制品已加密但未提供解密口令");
                    package = Path.Combine(Path.GetTempPath(), "ypops-dec-" + Guid.NewGuid().ToString("N") + ".zip");
                    tempFiles.Add(package);
                    EncryptionHelper.DecryptFile(context.ArtifactPath, package, password);
                }

                var extraction = Path.Combine(Path.GetTempPath(), "ypops-restore-" + Guid.NewGuid().ToString("N"));
                PathHelper.EnsureDirectory(extraction);
                tempFiles.Add(extraction);

                if (context.ArtifactFormat == ArtifactFormat.File || File.Exists(package))
                    ExtractZip(package, extraction, cancellationToken);
                else
                    PathHelper.CopyDirectory(package, extraction);

                var sourcePaths = (Get(context, "SourcePaths") ?? string.Empty)
                    .Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
                var targetPath = Get(context, "TargetPath") ?? _options.TargetPath;
                var restored = 0;

                foreach (var folder in Directory.GetDirectories(extraction))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var name = Path.GetFileName(folder);
                    if (!name.StartsWith("s", StringComparison.OrdinalIgnoreCase) || !int.TryParse(name.Substring(1), out var index))
                        continue;

                    string destination;
                    if (!string.IsNullOrWhiteSpace(targetPath))
                    {
                        // 指定目标路径：单源直接还原到该目录，多源按 s0/s1 子目录区分
                        destination = sourcePaths.Length <= 1 ? ResolvePath(targetPath) : Path.Combine(ResolvePath(targetPath), name);
                    }
                    else if (index < sourcePaths.Length)
                    {
                        destination = sourcePaths[index];
                    }
                    else
                    {
                        throw new InvalidDataException($"制品中的源编号 s{index} 超出原始源数量");
                    }

                    CopyFiles(folder, destination, context.Overwrite, cancellationToken);
                    restored++;
                }

                context.Logger?.LogInformation("文件还原完成：{Count} 个源", restored);
                return Task.FromResult(RestoreResult.Ok($"已还原 {restored} 个备份源"));
            }
            catch (Exception ex)
            {
                context.Logger?.LogError(0, ex, "文件还原失败");
                return Task.FromResult(RestoreResult.Fail(ex.Message, ex));
            }
            finally
            {
                foreach (var file in tempFiles)
                {
                    if (Directory.Exists(file)) PathHelper.SafeDeleteDirectory(file);
                    else PathHelper.SafeDeleteFile(file);
                }
            }
        }

        private static string Get(RestoreContext context, string key)
        {
            return context.Parameters != null && context.Parameters.TryGetValue(key, out var value) ? value : null;
        }

        private static string ResolvePath(string path)
        {
            return Path.IsPathRooted(path) ? Path.GetFullPath(path) : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, path));
        }

        private static string GetRelative(string root, string file)
        {
            return file.Substring(root.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        private static void CreateZip(string sourceDirectory, string zipPath, CancellationToken cancellationToken)
        {
            using (var stream = new FileStream(zipPath, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
            {
                foreach (var file in Directory.GetFiles(sourceDirectory, "*", SearchOption.AllDirectories))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var relative = GetRelative(sourceDirectory, file).Replace(Path.DirectorySeparatorChar, '/');
                    var entry = archive.CreateEntry(relative, CompressionLevel.Optimal);
                    using (var entryStream = entry.Open())
                    using (var fileStream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
                    {
                        fileStream.CopyTo(entryStream);
                    }
                }
            }
        }

        private static void ExtractZip(string zipPath, string destination, CancellationToken cancellationToken)
        {
            var fullDestination = Path.GetFullPath(destination);
            using (var stream = new FileStream(zipPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Read))
            {
                foreach (var entry in archive.Entries)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var target = Path.GetFullPath(Path.Combine(fullDestination, entry.FullName));
                    if (!target.StartsWith(fullDestination, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException($"压缩包含非法路径：{entry.FullName}");

                    if (entry.FullName.EndsWith("/", StringComparison.Ordinal) || entry.Length == 0)
                    {
                        PathHelper.EnsureDirectory(target);
                        continue;
                    }

                    PathHelper.EnsureDirectory(Path.GetDirectoryName(target));
                    using (var source = entry.Open())
                    using (var output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        source.CopyTo(output);
                    }
                }
            }
        }

        private static void CopyFiles(string sourceDirectory, string destinationDirectory, bool overwrite, CancellationToken cancellationToken)
        {
            PathHelper.EnsureDirectory(destinationDirectory);
            foreach (var file in Directory.GetFiles(sourceDirectory, "*", SearchOption.AllDirectories))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var relative = GetRelative(sourceDirectory, file);
                var target = Path.Combine(destinationDirectory, relative);
                PathHelper.EnsureDirectory(Path.GetDirectoryName(target));
                if (File.Exists(target) && !overwrite) continue;
                File.Copy(file, target, true);
            }
        }
    }
}
