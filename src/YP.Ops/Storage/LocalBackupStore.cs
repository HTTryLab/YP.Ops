using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
#if NETSTANDARD1_6
using Newtonsoft.Json;
#else
using System.Text.Json;
#endif
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using YP.Ops.Core.Abstractions;
using YP.Ops.Core.Models;
using YP.Ops.Helpers;
using YP.Ops.Options;

namespace YP.Ops.Storage
{
    /// <summary>
    /// 默认制品仓库：{BackupRoot}/jobs/{job}/{timestamp}-{id}/{file} + {BackupRoot}/catalog.json。
    /// 索引文件可读、可手工检查；可通过 IBackupStore 替换为数据库或云存储实现。
    /// </summary>
    public class LocalBackupStore : IBackupStore
    {
        private readonly OpsOptions _options;
        private readonly ILogger<LocalBackupStore> _logger;
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
        private readonly string _root;

        public LocalBackupStore(OpsOptions options, ILogger<LocalBackupStore> logger)
        {
            _options = options ?? new OpsOptions();
            _logger = logger;
            _root = PathHelper.ResolveRoot(_options);
            PathHelper.EnsureDirectory(_root);
        }

        private string CatalogPath => Path.Combine(_root, "catalog.json");

        public async Task<StoredArtifact> SaveAsync(BackupResult result, string jobName, CancellationToken cancellationToken = default)
        {
            if (result == null || !result.Success || string.IsNullOrEmpty(result.ArtifactPath))
                throw new ArgumentException("无效的备份结果，无法归档", nameof(result));

            var id = Guid.NewGuid().ToString("N");
            var stamp = DateTimeOffset.UtcNow.ToString("yyyyMMdd-HHmmss");
            var directory = Path.Combine(_root, "jobs", PathHelper.SanitizeFileName(jobName), stamp + "-" + id);
            PathHelper.EnsureDirectory(directory);

            var fileName = result.Format == ArtifactFormat.File
                ? PathHelper.SanitizeFileName(Path.GetFileName(result.ArtifactPath))
                : "artifact";
            var target = Path.Combine(directory, fileName);

            if (result.Format == ArtifactFormat.Directory)
            {
                PathHelper.CopyDirectory(result.ArtifactPath, target);
            }
            else
            {
                File.Copy(result.ArtifactPath, target, true);
            }

            var checksum = string.IsNullOrEmpty(result.ChecksumSha256)
                ? ChecksumHelper.ComputeSha256(target)
                : result.ChecksumSha256;
            var size = result.SizeBytes > 0 ? result.SizeBytes : new FileInfo(target).Length;

            var artifact = new StoredArtifact
            {
                Id = id,
                JobName = jobName,
                CreatedAtUtc = DateTimeOffset.UtcNow,
                RelativePath = PathHelper.ToRelativePath(_root, target),
                SizeBytes = size,
                ChecksumSha256 = checksum,
                Kind = BackupKind.File,
                Format = result.Format,
                Metadata = new Dictionary<string, string>(result.Metadata ?? new Dictionary<string, string>())
            };

            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var catalog = LoadCatalog();
                catalog.Artifacts.Add(artifact);
                SaveCatalog(catalog);
            }
            finally
            {
                _gate.Release();
            }

            _logger.LogInformation("已归档备份 {JobName} -> {Path} ({Bytes} bytes)", jobName, artifact.RelativePath, size);
            return artifact;
        }

        public Task<IReadOnlyList<StoredArtifact>> ListAsync(string jobName, CancellationToken cancellationToken = default)
        {
            var catalog = LoadCatalog();
            var result = catalog.Artifacts
                .Where(a => string.Equals(a.JobName, jobName, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(a => a.CreatedAtUtc)
                .Cast<StoredArtifact>()
                .ToList();
            return Task.FromResult<IReadOnlyList<StoredArtifact>>(result);
        }

        public Task<StoredArtifact> GetAsync(string artifactId, CancellationToken cancellationToken = default)
        {
            var artifact = LoadCatalog().Artifacts.FirstOrDefault(a => a.Id == artifactId);
            return Task.FromResult(artifact);
        }

        public Task<string> GetLocalPathAsync(string artifactId, CancellationToken cancellationToken = default)
        {
            var artifact = LoadCatalog().Artifacts.FirstOrDefault(a => a.Id == artifactId);
            if (artifact == null) throw new FileNotFoundException($"未找到备份制品 {artifactId}");
            return Task.FromResult(PathHelper.FromRelativePath(_root, artifact.RelativePath));
        }

        public async Task DeleteAsync(string artifactId, CancellationToken cancellationToken = default)
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var catalog = LoadCatalog();
                var artifact = catalog.Artifacts.FirstOrDefault(a => a.Id == artifactId);
                if (artifact == null) return;

                var path = PathHelper.FromRelativePath(_root, artifact.RelativePath);
                if (artifact.Format == ArtifactFormat.Directory) PathHelper.SafeDeleteDirectory(path);
                else PathHelper.SafeDeleteFile(path);

                var parent = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(parent) && parent.StartsWith(_root, StringComparison.OrdinalIgnoreCase))
                {
                    PathHelper.SafeDeleteDirectory(parent);
                }

                catalog.Artifacts.Remove(artifact);
                SaveCatalog(catalog);
                _logger.LogInformation("已清理过期备份 {ArtifactId} ({Path})", artifactId, artifact.RelativePath);
            }
            finally
            {
                _gate.Release();
            }
        }

        private CatalogDocument LoadCatalog()
        {
            if (!File.Exists(CatalogPath)) return new CatalogDocument();
            try
            {
                var json = File.ReadAllText(CatalogPath);
#if NETSTANDARD1_6
                return JsonConvert.DeserializeObject<CatalogDocument>(json) ?? new CatalogDocument();
#else
                return JsonSerializer.Deserialize<CatalogDocument>(json) ?? new CatalogDocument();
#endif
            }
            catch (Exception ex)
            {
                _logger.LogWarning(0, ex, "备份索引损坏，已忽略并重建：{CatalogPath}", CatalogPath);
                return new CatalogDocument();
            }
        }

        private void SaveCatalog(CatalogDocument catalog)
        {
            PathHelper.EnsureDirectory(_root);
            var temp = CatalogPath + ".tmp";
#if NETSTANDARD1_6
            var json = JsonConvert.SerializeObject(catalog, Formatting.Indented);
#else
            var json = JsonSerializer.Serialize(catalog, new JsonSerializerOptions { WriteIndented = true });
#endif
            File.WriteAllText(temp, json);
            if (File.Exists(CatalogPath)) File.Delete(CatalogPath);
            File.Move(temp, CatalogPath);
        }

        private class CatalogDocument
        {
            public List<StoredArtifact> Artifacts { get; set; } = new List<StoredArtifact>();
        }
    }
}
