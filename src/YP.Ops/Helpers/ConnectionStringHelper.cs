using System;
using System.Collections.Generic;

namespace YP.Ops.Helpers
{
    /// <summary>连接串键值解析（不依赖具体数据库驱动）。</summary>
    public static class ConnectionStringHelper
    {
        public static IDictionary<string, string> Parse(string connectionString)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(connectionString)) return result;

            foreach (var part in connectionString.Split(';'))
            {
                var index = part.IndexOf('=');
                if (index <= 0) continue;
                var key = part.Substring(0, index).Trim();
                var value = part.Substring(index + 1).Trim().Trim('"', '\'');
                if (key.Length > 0) result[key] = value;
            }
            return result;
        }

        public static string Get(IDictionary<string, string> values, params string[] keys)
        {
            foreach (var key in keys)
            {
                if (values.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value)) return value;
            }
            return null;
        }

        public static bool HasAny(IDictionary<string, string> values, params string[] keys)
        {
            foreach (var key in keys)
            {
                if (values.ContainsKey(key)) return true;
            }
            return false;
        }
    }
}
