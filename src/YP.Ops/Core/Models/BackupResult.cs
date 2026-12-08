using System;
using System.Collections.Generic;

namespace YP.Ops.Core.Models
{
    /// <summary>提供者产出的临时备份制品。</summary>
    public class BackupResult
    {
        public bool Success { get; set; }

        /// <summary>临时制品路径（文件或目录）。</summary>
        public string ArtifactPath { get; set; }

        public ArtifactFormat Format { get; set; } = ArtifactFormat.File;

        public long SizeBytes { get; set; }

        public string ChecksumSha256 { get; set; }

        public string ErrorMessage { get; set; }

        public Exception Error { get; set; }

        /// <summary>附加元数据，会被写入制品索引并在还原时回传给提供者。</summary>
        public IDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();

        public static BackupResult Ok(string path, ArtifactFormat format, long size, string checksum)
        {
            return new BackupResult
            {
                Success = true,
                ArtifactPath = path,
                Format = format,
                SizeBytes = size,
                ChecksumSha256 = checksum
            };
        }

        public static BackupResult Fail(string message, Exception error = null)
        {
            return new BackupResult
            {
                Success = false,
                ErrorMessage = message,
                Error = error
            };
        }
    }
}
