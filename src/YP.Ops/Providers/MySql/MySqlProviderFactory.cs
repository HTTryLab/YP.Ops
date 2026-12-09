using System;
using System.Collections.Generic;
using YP.Ops.Core.Abstractions;
using YP.Ops.Helpers;

namespace YP.Ops.Providers.MySql
{
    /// <summary>识别 MySqlConnector / MySQL Connector 风格连接串。</summary>
    public sealed class MySqlProviderFactory : IOpsConnectionStringProviderFactory
    {
        public int Priority => 60;

        public bool TryMatch(string name, string connectionString)
        {
            var values = ConnectionStringHelper.Parse(connectionString);
            if (!ConnectionStringHelper.HasAny(values, "Server", "Host")) return false;
            if (ConnectionStringHelper.HasAny(values, "Integrated Security", "Trusted_Connection")) return false;
            if (ConnectionStringHelper.Get(values, "Port") == "5432") return false;

            if ((name ?? string.Empty).IndexOf("mysql", StringComparison.OrdinalIgnoreCase) >= 0 ||
                ConnectionStringHelper.Get(values, "Port") == "3306" ||
                ConnectionStringHelper.HasAny(values, "Allow User Variables", "SslMode", "Character Set", "Encrypt"))
            {
                return true;
            }

            return ConnectionStringHelper.HasAny(values, "Uid") &&
                   ConnectionStringHelper.HasAny(values, "Database", "Initial Catalog");
        }

        public bool TryCreate(string name, string connectionString, out IOpsBackupProvider provider)
        {
            var values = ConnectionStringHelper.Parse(connectionString);
            var database = ConnectionStringHelper.Get(values, "Database", "Initial Catalog");
            if (string.IsNullOrWhiteSpace(database))
            {
                provider = null;
                return false;
            }

            var options = new MySqlBackupOptions
            {
                Host = ConnectionStringHelper.Get(values, "Server", "Host") ?? "127.0.0.1",
                Port = ParsePort(values, 3306),
                User = ConnectionStringHelper.Get(values, "Uid", "User ID", "User Id", "Username") ?? "root",
                Password = ConnectionStringHelper.Get(values, "Pwd", "Password"),
                Database = database
            };

            // MysqldumpPath / MysqlPath 仅在回退模式生效；保留这些键不会强制回退，
            // 只有在连接串中显式写 UseManagedProvider=false 时才使用外部命令行工具。
            var mysqldumpPath = ConnectionStringHelper.Get(values, "MysqldumpPath");
            if (!string.IsNullOrWhiteSpace(mysqldumpPath)) options.MysqldumpPath = mysqldumpPath;
            var mysqlPath = ConnectionStringHelper.Get(values, "MysqlPath");
            if (!string.IsNullOrWhiteSpace(mysqlPath)) options.MysqlPath = mysqlPath;

            var managed = ConnectionStringHelper.Get(values, "UseManagedProvider");
            if (!string.IsNullOrWhiteSpace(managed) && bool.TryParse(managed, out var useManaged))
                options.UseManagedProvider = useManaged;

            provider = options.UseManagedProvider
                ? (IOpsBackupProvider)new MySqlManagedBackupProvider(options)
                : new MySqlBackupProvider(options);
            return true;
        }

        private static int ParsePort(IDictionary<string, string> values, int fallback)
        {
            var text = ConnectionStringHelper.Get(values, "Port");
            return int.TryParse(text, out var port) ? port : fallback;
        }
    }
}
