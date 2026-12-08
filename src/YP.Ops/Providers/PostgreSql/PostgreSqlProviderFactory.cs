using System;
using System.Collections.Generic;
using YP.Ops.Core.Abstractions;
using YP.Ops.Helpers;

namespace YP.Ops.Providers.PostgreSql
{
    /// <summary>识别 Npgsql 风格连接串：Host/Username/Port=5432。</summary>
    public sealed class PostgreSqlProviderFactory : IOpsConnectionStringProviderFactory
    {
        public int Priority => 80;

        public bool TryMatch(string name, string connectionString)
        {
            var values = ConnectionStringHelper.Parse(connectionString);
            if (!ConnectionStringHelper.HasAny(values, "Host", "Server")) return false;
            if (ConnectionStringHelper.HasAny(values, "Integrated Security", "Trusted_Connection")) return false;
            if (ConnectionStringHelper.Get(values, "Port") == "3306") return false;

            if ((name ?? string.Empty).IndexOf("postgres", StringComparison.OrdinalIgnoreCase) >= 0 ||
                (name ?? string.Empty).IndexOf("npgsql", StringComparison.OrdinalIgnoreCase) >= 0 ||
                ConnectionStringHelper.Get(values, "Port") == "5432")
            {
                return true;
            }

            if (!ConnectionStringHelper.HasAny(values, "Host")) return false;
            return ConnectionStringHelper.HasAny(values, "Username", "User Id") &&
                   !ConnectionStringHelper.HasAny(values, "Uid", "Allow User Variables", "SslMode");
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

            provider = new PostgreSqlBackupProvider(new PostgreSqlBackupOptions
            {
                Host = ConnectionStringHelper.Get(values, "Host", "Server") ?? "127.0.0.1",
                Port = ParsePort(values, 5432),
                User = ConnectionStringHelper.Get(values, "Username", "User Id", "Uid") ?? "postgres",
                Password = ConnectionStringHelper.Get(values, "Password", "Pwd"),
                Database = database
            });
            return true;
        }

        private static int ParsePort(IDictionary<string, string> values, int fallback)
        {
            var text = ConnectionStringHelper.Get(values, "Port");
            return int.TryParse(text, out var port) ? port : fallback;
        }
    }
}
