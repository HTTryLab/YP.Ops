using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using Xunit;

namespace YP.Ops.Tests
{
    public class ManagedMySqlTests
    {
        private static Type SplitterType
        {
            get
            {
                return typeof(YP.Ops.Providers.MySql.MySqlManagedBackupProvider).Assembly
                    .GetType("YP.Ops.Providers.MySql.SqlScriptSplitter");
            }
        }

        private static List<string> Split(string script)
        {
            var method = SplitterType.GetMethod("Split", BindingFlags.Public | BindingFlags.Static);
            return (List<string>)method.Invoke(null, new object[] { script });
        }

        private static List<string> Enumerate(string script)
        {
            var method = SplitterType.GetMethod("Enumerate", BindingFlags.Public | BindingFlags.Static);
            using (var reader = new StringReader(script))
            {
                var result = new List<string>();
                // 迭代器延迟执行，必须在 reader 释放前完成枚举。
                foreach (var statement in (IEnumerable<string>)method.Invoke(null, new object[] { reader, null }))
                {
                    result.Add(statement);
                }
                return result;
            }
        }

        [Fact]
        public void ScriptSplitter_SplitsSimpleStatements()
        {
            var statements = Split("CREATE TABLE `t` (`id` int); INSERT INTO `t` VALUES (1);");
            Assert.Equal(2, statements.Count);
            Assert.Contains("CREATE TABLE", statements[0]);
            Assert.Contains("INSERT INTO", statements[1]);
        }

        [Fact]
        public void ScriptSplitter_KeepsSemicolonsInsideQuotes()
        {
            var statements = Split("INSERT INTO `t` VALUES ('a;b', \"c;d\", `e;f`); SELECT 1;");
            Assert.Equal(2, statements.Count);
            Assert.Contains("'a;b'", statements[0]);
            Assert.Contains("`e;f`", statements[0]);
        }

        [Fact]
        public void ScriptSplitter_HandlesDelimiterAndComments()
        {
            var script = "-- header\nDELIMITER $$\nCREATE PROCEDURE `p`() BEGIN SELECT 1; END;$$\nDELIMITER ;\nSELECT 2;";
            var statements = Split(script);
            Assert.Equal(2, statements.Count);
            Assert.Contains("CREATE PROCEDURE", statements[0]);
            Assert.Contains("END;", statements[0]);
            Assert.Contains("SELECT 2", statements[1]);
        }

        [Fact]
        public void ScriptSplitter_StreamingMatchesSplit()
        {
            var script = "-- header\nDELIMITER $$\nCREATE PROCEDURE `p`() BEGIN SELECT 1; END;$$\n" +
                         "DELIMITER ;\nINSERT INTO `t` VALUES ('a;b');\nSELECT 2;";
            Assert.Equal(Split(script), Enumerate(script));
        }

        [Fact]
        public void ScriptSplitter_LargeScriptWithManyDCharactersIsFast()
        {
            // 回归测试：旧实现在遇到每个 'D'/'d' 时都调用 script.Substring(i)，
            // 在数百 MB 的真实备份脚本上形成 O(n²) 内存复制，导致还原卡死 1 小时后超时。
            var sb = new StringBuilder();
            for (var i = 0; i < 20000; i++)
            {
                sb.Append("INSERT INTO `demo_data` VALUES ('dddd-dddd;dddd', 123456);\n");
            }
            var script = sb.ToString();

            var sw = Stopwatch.StartNew();
            var statements = Split(script);
            sw.Stop();

            Assert.Equal(20000, statements.Count);
            Assert.Contains("dddd-dddd;dddd", statements[0]);
            Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5),
                $"切分 {script.Length} 字符耗时 {sw.Elapsed}，疑似出现 O(n²) 回归");
        }

        [Fact]
        public void ObjectDropper_SkipsNonCreateStatements()
        {
            var type = typeof(YP.Ops.Providers.MySql.MySqlManagedBackupProvider).Assembly
                .GetType("YP.Ops.Providers.MySql.SqlObjectDropper");
            var method = type.GetMethod("BuildDropIfExists", BindingFlags.Public | BindingFlags.Static);

            Assert.Null((string)method.Invoke(null, new object[] { "INSERT INTO `t` (`id`) VALUES (1)" }));
            Assert.Equal("DROP TABLE IF EXISTS `t`",
                (string)method.Invoke(null, new object[] { "CREATE TABLE `t` (`id` int)" }));
            Assert.Equal("DROP VIEW IF EXISTS `v`",
                (string)method.Invoke(null, new object[] { "CREATE OR REPLACE VIEW `v` AS SELECT 1" }));
        }

        [Fact]
        public void ManagedProvider_IsDefaultForMySqlOptions()
        {
            var options = new YP.Ops.Providers.MySql.MySqlBackupOptions();
            Assert.True(options.UseManagedProvider);
            Assert.Equal(100, options.BatchSize);
        }
    }
}
