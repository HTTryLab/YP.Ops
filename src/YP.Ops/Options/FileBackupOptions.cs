using System.Collections.Generic;

namespace YP.Ops.Options
{
    /// <summary>文件备份选项。</summary>
    public class FileBackupOptions
    {
        /// <summary>要备份的文件或目录路径（相对路径基于应用基目录）。</summary>
        public List<string> Sources { get; } = new List<string>();

        /// <summary>包含模式（相对文件名的通配符）；为空表示全部包含。</summary>
        public List<string> IncludePatterns { get; } = new List<string>();

        /// <summary>排除模式（相对文件名的通配符，如 *.tmp、logs/**）。</summary>
        public List<string> ExcludePatterns { get; } = new List<string>();

        public bool Recursive { get; set; } = true;

        /// <summary>是否打包为 zip；关闭时归档整个目录树。</summary>
        public bool Compress { get; set; } = true;

        /// <summary>是否对最终制品加密。</summary>
        public bool Encrypt { get; set; }

        /// <summary>加密口令，建议从配置/环境变量注入。</summary>
        public string EncryptionPassword { get; set; }

        /// <summary>还原时默认目标路径；为空时还原到备份记录的原始路径。</summary>
        public string TargetPath { get; set; }
    }
}
