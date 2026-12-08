using System;
using System.Collections.Generic;
using System.IO;
using YP.Ops.Core.Abstractions;
using YP.Ops.Helpers;

namespace YP.Ops.Providers.Sqlite
{
    /// <summary>识别 SQLite 连接串：Data Source 指向本地数据库文件。</summary>
    public sealed class SqliteProviderFactory : IOpsConnectionStringProviderFactory
    {
        public int Priority => 100;

        public bool TryMatch(string name, string connectionString)
        {
            var values = ConnectionStringHelper.Parse(connectionString);
            var source = ConnectionStringHelper.Get(values, "Data Source", "DataSource");
            if (string.IsNullOrWhiteSpace(source)) return false;

            if ((name ?? string.Empty).IndexOf("sqlite", StringComparison.OrdinalIgnoreCase) >= 0) return true;

            var extension = Path.GetExtension(source);
            if (extension.Equals(".db", StringComparison.OrdinalIgnoreCase) ||
                extension.Equals(".db3", StringComparison.OrdinalIgnoreCase) ||
                extension.Equals(".sqlite", StringComparison.OrdinalIgnoreCase) ||
                extension.Equals(".sqlite3", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return !ConnectionStringHelper.HasAny(values, "Initial Catalog", "Database", "Integrated Security", "Trusted_Connection");
        }

        public bool TryCreate(string name, string connectionString, out IOpsBackupProvider provider)
        {
            provider = new SqliteBackupProvider(new SqliteBackupOptions { ConnectionString = connectionString });
            return true;
        }
    }
}
