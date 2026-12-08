namespace YP.Ops.Core.Abstractions
{
    /// <summary>
    /// 由数据库 Provider 包实现：根据连接串判断是否能处理，并创建对应的备份提供者。
    /// 用于零配置模式下自动发现 ConnectionStrings 中的数据库。
    /// </summary>
    public interface IOpsConnectionStringProviderFactory
    {
        /// <summary>优先级，数值越大越先尝试；SQLite 等特征明确的提供者应设置更高值。</summary>
        int Priority { get; }

        bool TryMatch(string name, string connectionString);

        bool TryCreate(string name, string connectionString, out IOpsBackupProvider provider);
    }
}
