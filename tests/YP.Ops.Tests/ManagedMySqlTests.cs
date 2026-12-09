using System;
using System.Collections.Generic;
using System.Reflection;
using Xunit;

namespace YP.Ops.Tests
{
    public class ManagedMySqlTests
    {
        private static List<string> Split(string script)
        {
            var type = typeof(YP.Ops.Providers.MySql.MySqlManagedBackupProvider).Assembly
                .GetType("YP.Ops.Providers.MySql.SqlScriptSplitter");
            var method = type.GetMethod("Split", BindingFlags.Public | BindingFlags.Static);
            return (List<string>)method.Invoke(null, new object[] { script });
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
        public void ManagedProvider_IsDefaultForMySqlOptions()
        {
            var options = new YP.Ops.Providers.MySql.MySqlBackupOptions();
            Assert.True(options.UseManagedProvider);
            Assert.Equal(100, options.BatchSize);
        }
    }
}
