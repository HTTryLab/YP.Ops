using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.Extensions.Configuration;
using YP.Ops.Core.Abstractions;

namespace YP.Ops
{
    /// <summary>
    /// 零配置模式的约定注册：文件作业扫描常见数据目录，数据库作业扫描 ConnectionStrings。
    /// 显式调用 AddXxxBackup 注册的作业优先，这里只补充未被显式配置的作业。
    /// </summary>
    internal static class AutoJobRegistrar
    {
        public static void Apply(OpsBuilder builder, IConfiguration configuration)
        {
            AddFileJob(builder);
            AddDatabaseJobs(builder, configuration);
        }

        private static void AddFileJob(OpsBuilder builder)
        {
            var baseDirectory = AppContext.BaseDirectory;
            var sources = OpsDefaults.SourceCandidates
                .Select(name => Path.GetFullPath(Path.Combine(baseDirectory, name)))
                .Where(Directory.Exists)
                .ToList();

            if (sources.Count == 0) sources.Add(baseDirectory);

            builder.AddFileBackup(OpsDefaults.FileJobName, file =>
            {
                foreach (var source in sources) file.Sources.Add(source);
                foreach (var pattern in OpsDefaults.ExcludePatterns) file.ExcludePatterns.Add(pattern);
            })
            .WithDescription("零配置文件备份：自动发现数据目录")
            .WithCron(OpsDefaults.Cron)
            .WithStartup(delaySeconds: OpsDefaults.StartupDelaySeconds);
        }

        private static void AddDatabaseJobs(OpsBuilder builder, IConfiguration configuration)
        {
            if (configuration == null) return;

            var factories = LoadFactories();
            if (factories.Count == 0) return;

            foreach (var entry in configuration.GetSection("ConnectionStrings").GetChildren())
            {
                var name = entry.Key;
                var connectionString = entry.Value;
                if (string.IsNullOrWhiteSpace(connectionString)) continue;

                foreach (var factory in factories)
                {
                    if (!factory.TryMatch(name, connectionString)) continue;

                    IOpsBackupProvider provider;
                    try
                    {
                        if (!factory.TryCreate(name, connectionString, out provider) || provider == null) continue;
                    }
                    catch (Exception)
                    {
                        continue;
                    }

                    builder.AddJob(OpsDefaults.DatabaseJobPrefix + name, job => job.UseProvider(provider))
                        .WithDescription("自动发现的数据库备份：" + name)
                        .WithCron(OpsDefaults.Cron)
                        .WithStartup(delaySeconds: OpsDefaults.StartupDelaySeconds + 10);
                    break;
                }
            }
        }

        private static List<Assembly> GetCandidateAssemblies()
        {
#if NETSTANDARD1_6
            // .NET Core 1.x 没有 AppDomain.GetAssemblies()：从本程序集与入口程序集的引用闭包中发现 Provider。
            var assemblies = new List<Assembly>();
            AddAssemblyAndReferences(assemblies, typeof(AutoJobRegistrar).GetTypeInfo().Assembly);
            AddAssemblyAndReferences(assemblies, Assembly.GetEntryAssembly());
            return assemblies;
#else
            return new List<Assembly>(AppDomain.CurrentDomain.GetAssemblies());
#endif
        }

#if NETSTANDARD1_6
        private static void AddAssemblyAndReferences(List<Assembly> assemblies, Assembly assembly)
        {
            if (assembly == null || assemblies.Contains(assembly)) return;
            assemblies.Add(assembly);

            foreach (var name in assembly.GetReferencedAssemblies())
            {
                try
                {
                    AddAssemblyAndReferences(assemblies, Assembly.Load(name));
                }
                catch (Exception)
                {
                    // 无法加载的引用不影响其余 Provider 发现
                }
            }
        }
#endif

        private static IReadOnlyList<IOpsConnectionStringProviderFactory> LoadFactories()
        {
            var assemblies = GetCandidateAssemblies();

#if !NETSTANDARD1_6
            try
            {
                if (Directory.Exists(AppContext.BaseDirectory))
                {
                    foreach (var file in Directory.GetFiles(AppContext.BaseDirectory, "YP.Ops.Providers.*.dll"))
                    {
                        try
                        {
                            var assembly = Assembly.LoadFrom(file);
                            if (!assemblies.Contains(assembly)) assemblies.Add(assembly);
                        }
                        catch (Exception)
                        {
                            // 无法加载的 Provider 程序集不影响其余自动发现
                        }
                    }
                }
            }
            catch (Exception)
            {
            }
#endif

            var factories = new List<IOpsConnectionStringProviderFactory>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var assembly in assemblies)
            {
                Type[] types;
                try
                {
                    types = assembly.GetTypes();
                }
                catch (ReflectionTypeLoadException ex)
                {
                    types = ex.Types.Where(t => t != null).ToArray();
                }
                catch (Exception)
                {
                    continue;
                }

                foreach (var type in types)
                {
                    var typeInfo = type.GetTypeInfo();
                    if (typeInfo.IsAbstract || typeInfo.IsInterface) continue;
                    if (!typeof(IOpsConnectionStringProviderFactory).GetTypeInfo().IsAssignableFrom(type.GetTypeInfo())) continue;
                    if (!seen.Add(type.FullName ?? type.Name)) continue;

                    try
                    {
                        var factory = Activator.CreateInstance(type) as IOpsConnectionStringProviderFactory;
                        if (factory != null) factories.Add(factory);
                    }
                    catch (Exception)
                    {
                    }
                }
            }

            return factories.OrderByDescending(f => f.Priority).ToList().AsReadOnly();
        }
    }
}
