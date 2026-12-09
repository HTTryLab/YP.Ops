using System;
using System.Collections.Generic;

namespace YP.Ops
{
    /// <summary>单次备份/还原操作的进度快照，供内嵌看板轮询。</summary>
    public class OpsOperationProgress
    {
        public string JobName { get; set; }

        /// <summary>Backup / Restore。</summary>
        public string Operation { get; set; }

        /// <summary>Running / Succeeded / Failed / Idle。</summary>
        public string Status { get; set; }

        /// <summary>总步骤数；0 表示未知，看板显示不确定进度。</summary>
        public int Total { get; set; }

        /// <summary>已完成步骤数。</summary>
        public int Completed { get; set; }

        /// <summary>当前阶段描述。</summary>
        public string Message { get; set; }

        public DateTimeOffset StartedAtUtc { get; set; }

        public DateTimeOffset? FinishedAtUtc { get; set; }
    }

    /// <summary>
    /// 进程内进度存储。以作业名为索引，IJobLock 保证同一作业不会并发执行。
    /// 采用 lock + Dictionary 而非并发集合，确保 netstandard1.6 也能编译。
    /// </summary>
    public static class OpsProgressStore
    {
        private static readonly object Sync = new object();
        private static readonly Dictionary<string, OpsOperationProgress> Items =
            new Dictionary<string, OpsOperationProgress>(StringComparer.OrdinalIgnoreCase);

        public static void Start(string jobName, string operation, string message)
        {
            if (string.IsNullOrEmpty(jobName)) return;
            lock (Sync)
            {
                Items[jobName] = new OpsOperationProgress
                {
                    JobName = jobName,
                    Operation = operation,
                    Status = "Running",
                    Message = message,
                    StartedAtUtc = DateTimeOffset.UtcNow
                };
            }
        }

        public static void Update(string jobName, int completed, int total, string message)
        {
            if (string.IsNullOrEmpty(jobName)) return;
            lock (Sync)
            {
                OpsOperationProgress current;
                if (!Items.TryGetValue(jobName, out current) || current.Status != "Running") return;
                current.Completed = completed < 0 ? 0 : completed;
                current.Total = total < 0 ? 0 : total;
                if (!string.IsNullOrEmpty(message)) current.Message = message;
            }
        }

        public static void Finish(string jobName, bool success, string message)
        {
            if (string.IsNullOrEmpty(jobName)) return;
            lock (Sync)
            {
                OpsOperationProgress current;
                if (!Items.TryGetValue(jobName, out current)) return;
                current.Status = success ? "Succeeded" : "Failed";
                current.Message = message;
                current.FinishedAtUtc = DateTimeOffset.UtcNow;
                if (success && current.Total > 0) current.Completed = current.Total;
            }
        }

        /// <summary>返回进度副本；未开始过的作业返回 Idle 空快照，避免调用方处理 null。</summary>
        public static OpsOperationProgress Get(string jobName)
        {
            lock (Sync)
            {
                OpsOperationProgress current;
                if (string.IsNullOrEmpty(jobName) || !Items.TryGetValue(jobName, out current))
                {
                    return new OpsOperationProgress
                    {
                        JobName = jobName ?? string.Empty,
                        Status = "Idle",
                        Message = "暂无进行中的操作"
                    };
                }

                return new OpsOperationProgress
                {
                    JobName = current.JobName,
                    Operation = current.Operation,
                    Status = current.Status,
                    Total = current.Total,
                    Completed = current.Completed,
                    Message = current.Message,
                    StartedAtUtc = current.StartedAtUtc,
                    FinishedAtUtc = current.FinishedAtUtc
                };
            }
        }
    }
}
