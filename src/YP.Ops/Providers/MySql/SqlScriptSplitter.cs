using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace YP.Ops.Providers.MySql
{
    /// <summary>
    /// 将 SQL 备份脚本切分为可逐条执行的语句，支持 DELIMITER 指令、
    /// 单/双引号与反引号内的分号、以及 '--' 与 '#' 行注释。
    /// 提供流式 Enumerate：逐行读取、逐条产出，内存占用只与单条语句大小相关，
    /// 不再把数百 MB 的脚本整体读入内存并复制出全部语句列表。
    /// </summary>
    internal static class SqlScriptSplitter
    {
        private const string DelimiterKeyword = "DELIMITER ";

        /// <summary>流式切分脚本；每消耗一行通过 onBytesConsumed 回调一次，用于上报还原进度。</summary>
        public static IEnumerable<string> Enumerate(TextReader reader, Action<long> onBytesConsumed = null)
        {
            if (reader == null) throw new ArgumentNullException(nameof(reader));

            var delimiter = ";";
            var current = new StringBuilder();
            var quote = '\0';
            var lineComment = false;
            string line;

            while ((line = reader.ReadLine()) != null)
            {
                // ReadLine 去掉了行终止符，按 1 个换行符估算消耗字节，仅用于进度显示。
                onBytesConsumed?.Invoke((long)line.Length + 1);

                // DELIMITER 是独立成行的指令，只在语句边界（缓冲区仅有空白）时生效。
                if (IsBlank(current))
                {
                    var trimmed = line.TrimStart();
                    if (IsDelimiterDirective(trimmed))
                    {
                        var value = trimmed.Substring(DelimiterKeyword.Length).Trim();
                        if (value.Length > 0) delimiter = value;
                        current.Clear();
                        continue;
                    }
                }

                // 补回 ReadLine 去掉的换行符，保证语句内换行与行注释的语义。
                var text = line + "\n";
                for (var k = 0; k < text.Length; k++)
                {
                    var c = text[k];

                    if (lineComment)
                    {
                        if (c == '\n') lineComment = false;
                        continue;
                    }

                    if (quote != '\0')
                    {
                        current.Append(c);
                        if (c == '\\' && quote != '`' && k + 1 < text.Length)
                        {
                            current.Append(text[k + 1]);
                            k++;
                            continue;
                        }
                        if (c == quote) quote = '\0';
                        continue;
                    }

                    if (c == '-' && k + 1 < text.Length && text[k + 1] == '-' &&
                        (k + 2 >= text.Length || char.IsWhiteSpace(text[k + 2])))
                    {
                        lineComment = true;
                        k++;
                        continue;
                    }

                    if (c == '#')
                    {
                        lineComment = true;
                        continue;
                    }

                    if (c == '\'' || c == '"' || c == '`')
                    {
                        quote = c;
                        current.Append(c);
                        continue;
                    }

                    // 零分配的定界符匹配：早期版本在此处对每个 'D'/'d' 调用
                    // script.Substring(i)，在数百 MB 脚本上形成 O(n²) 内存复制，
                    // 会导致大库还原长时间卡死并最终触发作业超时。
                    if (MatchesAt(text, k, delimiter))
                    {
                        var statement = Finalize(current);
                        if (statement != null) yield return statement;
                        k += delimiter.Length - 1;
                        continue;
                    }

                    current.Append(c);
                }
            }

            var last = Finalize(current);
            if (last != null) yield return last;
        }

        /// <summary>兼容旧调用：把整段脚本切分为列表。大文件请改用 Enumerate。</summary>
        public static List<string> Split(string script)
        {
            var statements = new List<string>();
            if (string.IsNullOrWhiteSpace(script)) return statements;
            using (var reader = new StringReader(script))
            {
                foreach (var statement in Enumerate(reader)) statements.Add(statement);
            }
            return statements;
        }

        private static bool IsDelimiterDirective(string line)
        {
            if (line == null || line.Length < DelimiterKeyword.Length) return false;
            for (var i = 0; i < DelimiterKeyword.Length; i++)
            {
                if (char.ToUpperInvariant(line[i]) != DelimiterKeyword[i]) return false;
            }
            return true;
        }

        private static bool MatchesAt(string text, int index, string delimiter)
        {
            if (index + delimiter.Length > text.Length) return false;
            for (var i = 0; i < delimiter.Length; i++)
            {
                if (text[index + i] != delimiter[i]) return false;
            }
            return true;
        }

        private static bool IsBlank(StringBuilder sb)
        {
            for (var i = 0; i < sb.Length; i++)
            {
                if (!char.IsWhiteSpace(sb[i])) return false;
            }
            return true;
        }

        private static string Finalize(StringBuilder current)
        {
            var text = current.ToString().Trim();
            current.Clear();
            if (text.Length == 0) return null;

            foreach (var line in text.Split('\n'))
            {
                var trimmed = line.Trim();
                if (trimmed.Length == 0 || trimmed.StartsWith("--", StringComparison.Ordinal) || trimmed.StartsWith("#")) continue;
                return text;
            }
            return null;
        }
    }
}
