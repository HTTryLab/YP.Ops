using System.Collections.Generic;
using System.Text;

namespace YP.Ops.Providers.MySql
{
    /// <summary>
    /// 将 SQL 备份脚本切分为可逐条执行的语句，支持 DELIMITER 指令、
    /// 单/双引号与反引号内的分号、以及 '--' 与 '#' 行注释。
    /// </summary>
    internal static class SqlScriptSplitter
    {
        public static List<string> Split(string script)
        {
            var statements = new List<string>();
            if (string.IsNullOrWhiteSpace(script)) return statements;

            var delimiter = ";";
            var current = new StringBuilder();
            var quote = '\0';
            var lineComment = false;
            var i = 0;

            while (i < script.Length)
            {
                var c = script[i];

                if (lineComment)
                {
                    current.Append(c);
                    if (c == '\n') lineComment = false;
                    i++;
                    continue;
                }

                if (quote != '\0')
                {
                    current.Append(c);
                    if (c == '\\' && quote != '`' && i + 1 < script.Length)
                    {
                        current.Append(script[i + 1]);
                        i += 2;
                        continue;
                    }
                    if (c == quote) quote = '\0';
                    i++;
                    continue;
                }

                if (c == '-' && i + 1 < script.Length && script[i + 1] == '-' &&
                    (i + 2 >= script.Length || char.IsWhiteSpace(script[i + 2])))
                {
                    lineComment = true;
                    current.Append(c);
                    i++;
                    continue;
                }

                if (c == '#')
                {
                    lineComment = true;
                    current.Append(c);
                    i++;
                    continue;
                }

                if (c == '\'' || c == '"' || c == '`')
                {
                    quote = c;
                    current.Append(c);
                    i++;
                    continue;
                }

                if (c == 'D' || c == 'd')
                {
                    var remaining = script.Substring(i);
                    if (remaining.StartsWith("DELIMITER ", System.StringComparison.OrdinalIgnoreCase))
                    {
                        var end = remaining.IndexOf('\n');
                        var line = end < 0 ? remaining : remaining.Substring(0, end);
                        var value = line.Substring("DELIMITER ".Length).Trim();
                        if (value.Length > 0) delimiter = value;
                        i += line.Length;
                        if (end >= 0) i++;
                        continue;
                    }
                }

                if (i + delimiter.Length <= script.Length &&
                    string.CompareOrdinal(script, i, delimiter, 0, delimiter.Length) == 0)
                {
                    AddStatement(statements, current);
                    i += delimiter.Length;
                    continue;
                }

                current.Append(c);
                i++;
            }

            AddStatement(statements, current);
            return statements;
        }

        private static void AddStatement(List<string> statements, StringBuilder current)
        {
            var text = current.ToString().Trim();
            current.Clear();
            if (text.Length == 0) return;

            // 丢弃纯注释块
            var allComment = true;
            foreach (var line in text.Split('\n'))
            {
                var trimmed = line.Trim();
                if (trimmed.Length == 0 || trimmed.StartsWith("--", System.StringComparison.Ordinal) || trimmed.StartsWith("#")) continue;
                allComment = false;
                break;
            }
            if (!allComment) statements.Add(text);
        }
    }
}
