using System;
using System.IO;
using System.Text.RegularExpressions;
using YP.Ops.Options;

namespace YP.Ops.Helpers
{
    /// <summary>路径、通配符与文件清理辅助。</summary>
    public static class PathHelper
    {
        public static string ResolveRoot(OpsOptions options)
        {
            var root = string.IsNullOrWhiteSpace(options.BackupRoot) ? "backups" : options.BackupRoot;
            return Path.GetFullPath(root.StartsWith(AppContext.BaseDirectory, StringComparison.OrdinalIgnoreCase)
                ? root
                : Path.Combine(AppContext.BaseDirectory, root));
        }

        public static void EnsureDirectory(string path)
        {
            if (!string.IsNullOrEmpty(path) && !Directory.Exists(path))
            {
                Directory.CreateDirectory(path);
            }
        }

        public static void SafeDeleteFile(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch (IOException)
            {
                // 忽略：临时文件清理失败不影响主流程
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        public static void SafeDeleteDirectory(string path)
        {
            try
            {
                if (Directory.Exists(path)) Directory.Delete(path, true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        public static string SanitizeFileName(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "unnamed";
            var invalid = Path.GetInvalidFileNameChars();
            var chars = value.ToCharArray();
            for (var i = 0; i < chars.Length; i++)
            {
                if (Array.IndexOf(invalid, chars[i]) >= 0) chars[i] = '_';
            }
            return new string(chars);
        }

        /// <summary>轻量通配符匹配：支持 * 与 ?，不区分大小写。</summary>
        public static bool GlobMatch(string value, string pattern)
        {
            if (string.IsNullOrEmpty(pattern)) return true;
            if (value == null) return false;

            var regex = "^" + Regex.Escape(pattern)
                .Replace("\\*", ".*")
                .Replace("\\?", ".") + "$";
            return Regex.IsMatch(value, regex, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        public static bool MatchesAny(string value, System.Collections.Generic.IEnumerable<string> patterns)
        {
            if (patterns == null) return false;
            foreach (var pattern in patterns)
            {
                if (GlobMatch(value, pattern)) return true;
            }
            return false;
        }

        /// <summary>把基于根目录的绝对路径转换为正斜杠相对路径。</summary>
        public static string ToRelativePath(string root, string fullPath)
        {
            var relative = fullPath.Substring(root.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return relative.Replace(Path.DirectorySeparatorChar, '/').Replace(Path.AltDirectorySeparatorChar, '/');
        }

        public static string FromRelativePath(string root, string relativePath)
        {
            return Path.GetFullPath(Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        }

        public static void CopyDirectory(string source, string destination)
        {
            EnsureDirectory(destination);
            foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
            {
                var relative = file.Substring(source.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                var target = Path.Combine(destination, relative);
                EnsureDirectory(Path.GetDirectoryName(target));
                File.Copy(file, target, true);
            }
        }
    }
}
