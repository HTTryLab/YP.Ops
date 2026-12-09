#if NETSTANDARD2_0 || NET8_0_OR_GREATER
using System.Text.Json;

namespace YP.Ops
{
    /// <summary>
    /// 运维接口固定使用 camelCase，避免宿主的全局 JSON 命名策略改变字段大小写，
    /// 导致内嵌看板读不到 jobs/summary 而显示为空。
    /// </summary>
    internal static class OpsJson
    {
        public static readonly JsonSerializerOptions Options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };
    }
}
#endif
