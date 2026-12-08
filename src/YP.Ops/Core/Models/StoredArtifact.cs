using System;
using System.Collections.Generic;

namespace YP.Ops.Core.Models
{
    /// <summary>已归档的备份制品。</summary>
    public class StoredArtifact
    {
        public string Id { get; set; }

        public string JobName { get; set; }

        public DateTimeOffset CreatedAtUtc { get; set; }

        /// <summary>相对于仓库根目录的路径。</summary>
        public string RelativePath { get; set; }

        public long SizeBytes { get; set; }

        public string ChecksumSha256 { get; set; }

        public BackupKind Kind { get; set; }

        public ArtifactFormat Format { get; set; }

        public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
    }
}
