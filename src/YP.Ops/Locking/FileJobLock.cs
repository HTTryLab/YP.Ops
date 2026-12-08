using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using YP.Ops.Core.Abstractions;
using YP.Ops.Helpers;
using YP.Ops.Options;

namespace YP.Ops.Locking
{
    /// <summary>
    /// 基于独占 FileStream 的跨进程作业互斥锁。同一作业在任意进程内只能有一个实例执行。
    /// 分布式场景请替换 IJobLock 实现。
    /// </summary>
    public class FileJobLock : IJobLock
    {
        private readonly string _lockDirectory;

        public FileJobLock(OpsOptions options)
        {
            var root = PathHelper.ResolveRoot(options ?? new OpsOptions());
            _lockDirectory = Path.Combine(root, ".locks");
            PathHelper.EnsureDirectory(_lockDirectory);
        }

        public Task<IJobLockLease> AcquireAsync(string jobName, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var path = Path.Combine(_lockDirectory, PathHelper.SanitizeFileName(jobName) + ".lock");
            try
            {
                var stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                return Task.FromResult<IJobLockLease>(new FileLease(stream));
            }
            catch (IOException)
            {
                return Task.FromResult<IJobLockLease>(null);
            }
            catch (UnauthorizedAccessException)
            {
                return Task.FromResult<IJobLockLease>(null);
            }
        }

        private sealed class FileLease : IJobLockLease
        {
            private readonly FileStream _stream;
            public FileLease(FileStream stream) { _stream = stream; }
            public void Dispose() { _stream.Dispose(); }
        }
    }
}
