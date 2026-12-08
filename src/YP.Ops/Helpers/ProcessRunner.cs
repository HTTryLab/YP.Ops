using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace YP.Ops.Helpers
{
    /// <summary>外部命令执行结果。</summary>
    public class ProcessResult
    {
        public int ExitCode { get; set; }
        public string StandardOutput { get; set; }
        public string StandardError { get; set; }
        public bool Success => ExitCode == 0;
    }

    /// <summary>数据库客户端工具（mysqldump / pg_dump 等）的统一进程调用封装。</summary>
    public static class ProcessRunner
    {
        public static async Task<ProcessResult> RunAsync(
            string executable,
            string arguments,
            int timeoutSeconds = 600,
            IDictionary<string, string> environment = null,
            string stdinFilePath = null,
            string stdoutFilePath = null,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(executable)) throw new ArgumentException("可执行文件不能为空", nameof(executable));

            var psi = new ProcessStartInfo
            {
                FileName = executable,
                Arguments = arguments ?? string.Empty,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = stdinFilePath != null,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

#if NETSTANDARD1_6
            if (environment != null && environment.Count > 0)
                throw new NotSupportedException(".NET Core 1.x 不支持为子进程设置环境变量");
#else
            if (environment != null)
            {
                foreach (var kv in environment) psi.EnvironmentVariables[kv.Key] = kv.Value;
            }
#endif

            using (var process = new Process { StartInfo = psi })
            {
                process.Start();

                // 先启动异步读取，避免输出缓冲区写满造成死锁
                var stdout = ReadOutputAsync(process, stdoutFilePath);
                var stderr = process.StandardError.ReadToEndAsync();

                if (stdinFilePath != null)
                {
                    try
                    {
                        using (var input = new FileStream(stdinFilePath, FileMode.Open, FileAccess.Read, FileShare.Read))
                        {
                            await input.CopyToAsync(process.StandardInput.BaseStream).ConfigureAwait(false);
                        }
                    }
                    finally
                    {
                        process.StandardInput.Flush();
                        process.StandardInput.Dispose();
                    }
                }

                var timeout = TimeSpan.FromSeconds(timeoutSeconds <= 0 ? 600 : timeoutSeconds);
                var exited = await Task.Run(() => process.WaitForExit((int)timeout.TotalMilliseconds), cancellationToken).ConfigureAwait(false);
                if (!exited)
                {
                    TryKill(process);
                    throw new TimeoutException($"外部命令超时：{executable}（{timeout.TotalSeconds} 秒）");
                }

                await Task.WhenAll(stdout, stderr).ConfigureAwait(false);
                return new ProcessResult
                {
                    ExitCode = process.ExitCode,
                    StandardOutput = await stdout.ConfigureAwait(false),
                    StandardError = await stderr.ConfigureAwait(false)
                };
            }
        }

        private static async Task<string> ReadOutputAsync(Process process, string filePath)
        {
            if (string.IsNullOrEmpty(filePath)) return await process.StandardOutput.ReadToEndAsync().ConfigureAwait(false);
            using (var stream = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.Read))
            {
                await process.StandardOutput.BaseStream.CopyToAsync(stream).ConfigureAwait(false);
            }
            return string.Empty;
        }

        private static void TryKill(Process process)
        {
            try
            {
                if (!process.HasExited) process.Kill();
            }
            catch (InvalidOperationException)
            {
            }
            catch (System.ComponentModel.Win32Exception)
            {
            }
        }
    }
}
