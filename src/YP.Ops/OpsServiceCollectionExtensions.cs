using System;
using System.Linq;
#if NETSTANDARD1_6
using System.Threading;
using System.Threading.Tasks;
#endif
#if NETSTANDARD2_0 || NET8_0_OR_GREATER
using Microsoft.AspNetCore.Hosting;
#endif
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using YP.Ops.Core.Abstractions;
using YP.Ops.Execution;
using YP.Ops.Locking;
using YP.Ops.Options;
using YP.Ops.Retention;
using YP.Ops.Storage;

namespace YP.Ops
{
    /// <summary>一行注册全部运维能力。</summary>
    public static class OpsServiceCollectionExtensions
    {
        /// <summary>
        /// 零配置入口：使用默认备份目录、每天 02:00 定时、启动后先备份一次，
        /// 自动发现约定数据目录与 ConnectionStrings 中配置的数据库。
        /// 需要精细控制时改用 AddOps(Action&lt;OpsOptions&gt;)。
        /// </summary>
        public static OpsBuilder AddOps(this IServiceCollection services)
        {
            return AddOpsZeroConfig(services, FindConfiguration(services));
        }

        /// <summary>
        /// 零配置入口的内部实现。WebApplicationBuilder 直接传入自身 Configuration，
        /// 避免 .NET 6+ 把 IConfiguration 注册为工厂时 FindConfiguration 拿不到实例。
        /// </summary>
        internal static OpsBuilder AddOpsZeroConfig(IServiceCollection services, IConfiguration configuration)
        {
            if (services == null) throw new ArgumentNullException(nameof(services));

            var options = new OpsOptions { BackupRoot = OpsDefaults.BackupRoot };
            configuration?.GetSection("Ops").Bind(options);

            var builder = AddOpsCore(services, options);
            AutoJobRegistrar.Apply(builder, configuration);
            return builder;
        }

        private static IConfiguration FindConfiguration(IServiceCollection services)
        {
            return services
                .Where(descriptor => descriptor.ServiceType == typeof(IConfiguration))
                .Select(descriptor => descriptor.ImplementationInstance as IConfiguration)
                .LastOrDefault(configuration => configuration != null);
        }

        public static OpsBuilder AddOps(this IServiceCollection services, Action<OpsOptions> configure = null)
        {
            var options = new OpsOptions();
            configure?.Invoke(options);
            return AddOpsCore(services, options);
        }

        public static OpsBuilder AddOps(this IServiceCollection services, IConfiguration configuration)
        {
            var options = new OpsOptions();
            configuration?.Bind(options);
            return AddOpsCore(services, options);
        }

        private static OpsBuilder AddOpsCore(IServiceCollection services, OpsOptions options)
        {
            if (services == null) throw new ArgumentNullException(nameof(services));

            services.AddSingleton(options);
            services.TryAddSingleton<IBackupStore, LocalBackupStore>();
            services.TryAddSingleton<IRetentionPolicy, RetentionPolicy>();
            services.TryAddSingleton<IExecutionLog, InMemoryExecutionLog>();
            services.TryAddSingleton<IJobLock, FileJobLock>();
            services.TryAddSingleton<IOpsNotifier, NullOpsNotifier>();

            var builder = new OpsBuilder(services, options);
            services.AddSingleton<IOpsJobRegistry>(_ => new OpsJobRegistry(builder.Definitions));
            services.AddSingleton<JobExecutor>();
            services.AddSingleton<IOpsService, OpsService>();
#if NETSTANDARD1_6
            services.TryAddSingleton<OpsScheduler>();
#else
            services.AddHostedService<OpsScheduler>();
#endif
#if NETSTANDARD2_0 || NET8_0_OR_GREATER
            if (options.AutoMapDiagnostics)
                services.TryAddEnumerable(ServiceDescriptor.Singleton<IStartupFilter, OpsStartupFilter>());
#endif
            return builder;
        }

#if NETSTANDARD1_6
        /// <summary>
        /// .NET Core 1.x 没有宿主服务机制：在应用启动后调用一次以启动定时调度。
        /// </summary>
        public static Task StartOpsSchedulerAsync(this IServiceProvider provider, CancellationToken cancellationToken = default)
        {
            if (provider == null) throw new ArgumentNullException(nameof(provider));
            return provider.GetRequiredService<OpsScheduler>().StartAsync(cancellationToken);
        }
#endif
    }
}
