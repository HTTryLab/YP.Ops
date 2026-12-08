using System;
using System.IO;
using System.Reflection;

namespace YP.Ops.Dashboard
{
    /// <summary>从程序集嵌入资源读取单页看板 HTML。</summary>
    internal static class OpsDashboardHtml
    {
        private const string ResourceName = "YP.Ops.AspNetCore.Dashboard.ops-ui.html";

        private static readonly string Content = Load();

        public static string Html => Content;

        private static string Load()
        {
            var assembly = typeof(OpsDashboardHtml).GetTypeInfo().Assembly;
            using (var stream = assembly.GetManifestResourceStream(ResourceName))
            {
                if (stream == null)
                    throw new InvalidOperationException("单页看板资源缺失：" + ResourceName);

                using (var reader = new StreamReader(stream))
                {
                    return reader.ReadToEnd();
                }
            }
        }
    }
}
