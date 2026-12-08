using System;
using YP.Ops.Core.Abstractions;
using YP.Ops.Helpers;
using Microsoft.Data.SqlClient;

namespace YP.Ops.Providers.SqlServer
{
    /// <summary>识别 SQL Server 连接串；低优先级，避免误抢 MySQL/PostgreSQL。</summary>
    public sealed class SqlServerProviderFactory : IOpsConnectionStringProviderFactory
    {
        public int Priority => 40;

        public bool TryMatch(string name, string connectionString)
        {
            var values = ConnectionStringHelper.Parse(connectionString);
            if (!ConnectionStringHelper.HasAny(values, "Server", "Data Source")) return false;
            if (ConnectionStringHelper.HasAny(values, "Integrated Security", "Trusted_Connection")) return true;
            if (ConnectionStringHelper.Get(values, "Port") == "3306" || ConnectionStringHelper.Get(values, "Port") == "5432") return false;
            if (ConnectionStringHelper.HasAny(values, "Allow User Variables", "SslMode", "Username")) return false;

            return ConnectionStringHelper.HasAny(values, "Initial Catalog", "Database") &&
                   ConnectionStringHelper.HasAny(values, "User Id", "Uid", "User ID");
        }

        public bool TryCreate(string name, string connectionString, out IOpsBackupProvider provider)
        {
            try
            {
                var builder = new SqlConnectionStringBuilder(connectionString);
                if (string.IsNullOrWhiteSpace(builder.InitialCatalog))
                {
                    provider = null;
                    return false;
                }

                provider = new SqlServerBackupProvider(new SqlServerBackupOptions
                {
                    ConnectionString = connectionString,
                    Database = builder.InitialCatalog
                });
                return true;
            }
            catch (Exception)
            {
                provider = null;
                return false;
            }
        }
    }
}
