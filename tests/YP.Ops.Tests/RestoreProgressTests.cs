using System;
using System.Reflection;
using Xunit;

namespace YP.Ops.Tests
{
    public class RestoreProgressTests
    {
        private static string Drop(string statement)
        {
            var type = typeof(YP.Ops.Providers.MySql.MySqlManagedBackupProvider).Assembly
                .GetType("YP.Ops.Providers.MySql.SqlObjectDropper");
            var method = type.GetMethod("BuildDropIfExists", BindingFlags.Public | BindingFlags.Static);
            return (string)method.Invoke(null, new object[] { statement });
        }

        [Theory]
        [InlineData("CREATE TABLE `bak_wms_container_loc_20261112` (`id` int);", "DROP TABLE IF EXISTS `bak_wms_container_loc_20261112`")]
        [InlineData("-- t1\nCREATE TABLE `t1` (`id` int NOT NULL, PRIMARY KEY (`id`))", "DROP TABLE IF EXISTS `t1`")]
        [InlineData("CREATE TABLE IF NOT EXISTS `t2` (`id` int)", "DROP TABLE IF EXISTS `t2`")]
        [InlineData("CREATE ALGORITHM=UNDEFINED DEFINER=`root`@`%` SQL SECURITY DEFINER VIEW `v_all` AS select 1", "DROP VIEW IF EXISTS `v_all`")]
        [InlineData("CREATE DEFINER=`root`@`%` TRIGGER `trg_t1` BEFORE INSERT ON `t1` FOR EACH ROW BEGIN SET NEW.id = NEW.id; END", "DROP TRIGGER IF EXISTS `trg_t1`")]
        [InlineData("CREATE DEFINER=`root`@`%` PROCEDURE `p1`() BEGIN SELECT 1; END", "DROP PROCEDURE IF EXISTS `p1`")]
        [InlineData("CREATE DEFINER=`root`@`%` FUNCTION `f1`() RETURNS int BEGIN RETURN 1; END", "DROP FUNCTION IF EXISTS `f1`")]
        [InlineData("CREATE OR REPLACE VIEW `v2` AS select 2", "DROP VIEW IF EXISTS `v2`")]
        [InlineData("CREATE TABLE t3 (id int)", "DROP TABLE IF EXISTS `t3`")]
        public void Dropper_BuildsIdempotentDropForCreateStatements(string statement, string expected)
        {
            Assert.Equal(expected, Drop(statement));
        }

        [Theory]
        [InlineData("INSERT INTO `t1` VALUES (1),(2)")]
        [InlineData("SET FOREIGN_KEY_CHECKS=0")]
        [InlineData("SET NAMES utf8mb4")]
        [InlineData("")]
        [InlineData(null)]
        public void Dropper_IgnoresNonCreateStatements(string statement)
        {
            Assert.Null(Drop(statement));
        }

        [Fact]
        public void ProgressStore_TracksRunningUpdateAndFinish()
        {
            var job = "progress-test-" + Guid.NewGuid().ToString("N");
            Assert.Equal("Idle", OpsProgressStore.Get(job).Status);

            OpsProgressStore.Start(job, "Restore", "准备中");
            var running = OpsProgressStore.Get(job);
            Assert.Equal("Running", running.Status);
            Assert.Equal("Restore", running.Operation);

            OpsProgressStore.Update(job, 3, 10, "正在还原：3/10 条语句");
            var updated = OpsProgressStore.Get(job);
            Assert.Equal(3, updated.Completed);
            Assert.Equal(10, updated.Total);
            Assert.Contains("3/10", updated.Message);

            OpsProgressStore.Finish(job, true, "还原成功");
            var finished = OpsProgressStore.Get(job);
            Assert.Equal("Succeeded", finished.Status);
            Assert.Equal(10, finished.Completed);
            Assert.NotNull(finished.FinishedAtUtc);
        }

        [Fact]
        public void ProgressStore_FailureKeepsCompletedCount()
        {
            var job = "progress-fail-" + Guid.NewGuid().ToString("N");
            OpsProgressStore.Start(job, "Backup", "准备中");
            OpsProgressStore.Update(job, 2, 8, "正在备份表");
            OpsProgressStore.Finish(job, false, "连接失败");

            var result = OpsProgressStore.Get(job);
            Assert.Equal("Failed", result.Status);
            Assert.Equal(2, result.Completed);
            Assert.Equal("连接失败", result.Message);
        }
    }
}
