using System;

namespace YP.Ops.Core.Models
{
    /// <summary>还原执行结果。</summary>
    public class RestoreResult
    {
        public bool Success { get; set; }

        public string Message { get; set; }

        public Exception Error { get; set; }

        public DateTimeOffset RestoredAtUtc { get; set; } = DateTimeOffset.UtcNow;

        public static RestoreResult Ok(string message)
        {
            return new RestoreResult { Success = true, Message = message };
        }

        public static RestoreResult Fail(string message, Exception error = null)
        {
            return new RestoreResult { Success = false, Message = message, Error = error };
        }
    }
}
