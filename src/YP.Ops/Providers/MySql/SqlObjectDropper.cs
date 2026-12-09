using System;
using System.Text.RegularExpressions;

namespace YP.Ops.Providers.MySql
{
    /// <summary>
    /// 从 SQL 备份脚本里的 CREATE 语句中识别对象类型与名称，生成幂等的 DROP 语句。
    /// 备份脚本本身刻意不写入 DROP（保持制品可安全独立查看/执行），
    /// 由还原端在 overwrite 模式下补齐，从而兼容此前已生成、不含 DROP 的旧制品。
    /// </summary>
    internal static class SqlObjectDropper
    {
        // SHOW CREATE TABLE/VIEW/TRIGGER/PROCEDURE/FUNCTION 输出的对象名一律使用反引号；
        // 同时兼容第三方脚本里的裸标识符与 CREATE OR REPLACE / TEMPORARY / IF NOT EXISTS 写法。
        private static readonly Regex CreateObjectRegex = new Regex(
            @"\bCREATE\b[\s\S]*?\b(TABLE|VIEW|TRIGGER|PROCEDURE|FUNCTION)\s+(?:IF\s+NOT\s+EXISTS\s+)?(?:`([^`]+)`|([A-Za-z_][A-Za-z0-9_$]*))",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        /// <summary>返回形如 "DROP TABLE IF EXISTS `name`" 的语句；非 CREATE 语句返回 null。</summary>
        public static string BuildDropIfExists(string statement)
        {
            if (string.IsNullOrEmpty(statement)) return null;

            var match = CreateObjectRegex.Match(statement);
            if (!match.Success) return null;

            var type = match.Groups[1].Value.ToUpperInvariant();
            var name = match.Groups[2].Success ? match.Groups[2].Value : match.Groups[3].Value;
            if (string.IsNullOrWhiteSpace(name)) return null;

            return "DROP " + type + " IF EXISTS `" + name.Replace("`", "``") + "`";
        }
    }
}
