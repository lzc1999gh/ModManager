using System;
using System.IO;

namespace ModManager.Services
{
    /// <summary>
    /// Mod 相关路径在“相对 ModsRoot”与“运行时绝对路径”之间转换。
    /// state.json 只保存相对路径，便于整体复制/迁移 Data 与 Mods 根目录；
    /// 读取旧版本 state.json 中的绝对路径时保持兼容，并在下次保存时自动转为相对路径。
    /// </summary>
    internal static class ModPathHelper
    {
        public static string ToRelative(string? modsRoot, string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return string.Empty;
            var normalized = path.Replace('/', '\\').Trim();

            if (!Path.IsPathRooted(normalized))
                return normalized.TrimStart('\\');

            if (string.IsNullOrWhiteSpace(modsRoot)) return normalized;

            try
            {
                var root = Path.GetFullPath(modsRoot).Replace('/', '\\').TrimEnd('\\');
                var full = Path.GetFullPath(normalized).Replace('/', '\\').TrimEnd('\\');
                var prefix = root + "\\";
                if (full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    return full.Substring(prefix.Length);
            }
            catch
            {
                // 非法路径或驱动器不存在时保留原值，避免破坏数据
            }

            return normalized;
        }

        public static string FromRelative(string? modsRoot, string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return string.Empty;
            var normalized = path.Replace('/', '\\').Trim();
            if (Path.IsPathRooted(normalized)) return normalized;
            if (string.IsNullOrWhiteSpace(modsRoot)) return normalized;

            try
            {
                return Path.GetFullPath(Path.Combine(modsRoot, normalized.TrimStart('\\')));
            }
            catch
            {
                return normalized;
            }
        }

        /// <summary>用于匹配同一 Mod 的稳定键：优先相对 ModsRoot，根外路径退化为绝对路径。</summary>
        public static string NormalizeKey(string? modsRoot, string? path) =>
            ToRelative(modsRoot, path).TrimEnd('\\');
    }
}
