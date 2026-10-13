using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.Win32;
using SharpCompress.Archives;
using SharpCompress.Common;

namespace ModManager.Services
{
    /// <summary>
    /// 压缩包解压：内置 SharpCompress 优先；遇到其解码器不支持的情况
    /// （典型：WinRAR 7 用超大字典打包的 RAR，报 “invalid window size”或整数溢出）时，
    /// 回退到系统解压器（WinRAR / 7-Zip）。
    /// </summary>
    /// <remarks>
    /// 系统解压器按三级策略尝试，覆盖“路径含特殊字符 / 过长 / 被占用 / 目标目录不可写”这类
    /// 纯环境问题：① 完整路径直接调用；② 切到压缩包所在目录后用文件名调用；
    /// ③ 复制到临时目录的纯 ASCII 短路径下解压，成功后再搬回目标目录。
    /// 只有“打不开压缩包 / 无法创建目标”这类可能与路径环境有关的失败才会继续换招，
    /// 压缩包本身损坏或加密时直接失败，不做无意义的重复解压。
    /// </remarks>
    internal static class ArchiveExtractor
    {
        private enum ExternalToolKind { Unrar, SevenZip }

        private sealed class ToolOutcome
        {
            public bool Success { get; init; }
            public int ExitCode { get; init; } = -1;
            /// <summary>失败原因（退出码释义，尽量附带工具输出）。</summary>
            public string Message { get; init; } = string.Empty;
        }

        /// <summary>进程生命周期内缓存探测结果；Path 为空表示探测过但不存在。</summary>
        private static (string Path, ExternalToolKind Kind)? _externalTool;

        /// <summary>解压超时（大压缩包在机械盘上可能要几分钟）。</summary>
        private static readonly int ExtractionTimeoutMs = 20 * 60 * 1000;

        /// <summary>临时沙箱方案的体积上限，超过则跳过复制（避免为了兜底而搬运几个 GB）。</summary>
        private const long SandboxMaxBytes = 2L * 1024 * 1024 * 1024;

        /// <summary>
        /// 把压缩包解压到 destination。整体成败语义：任一环节失败即视为失败，
        /// 由调用方负责清理 destination 中的残留。
        /// </summary>
        public static bool TryExtract(string archivePath, string destination, out string? error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(archivePath) || !File.Exists(archivePath))
            {
                error = "源压缩包不存在或已被移动";
                return false;
            }

            try
            {
                // SharpCompress 的 WriteToDirectory 要求目标目录已经存在；
                // 外部解压器虽然会自行创建，但先建好可以省掉一次无谓的失败回退。
                Directory.CreateDirectory(destination);
            }
            catch (Exception ex)
            {
                error = $"无法创建目标目录：{ex.Message}";
                return false;
            }

            var problems = new List<string>();

            // 1) 内置解码器
            if (TryExtractWithSharpCompress(archivePath, destination, out var sharpError))
                return true;
            problems.Add($"内置解码器：{sharpError}");

            var tool = FindExternalTool();
            if (tool == null)
            {
                problems.Add("未找到 WinRAR 或 7-Zip");
                error = string.Join("；", problems);
                return false;
            }

            var toolName = tool.Value.Kind == ExternalToolKind.Unrar ? "UnRAR" : "7-Zip";

            // 2) 完整路径直接调用
            var direct = RunExternalTool(tool.Value, archivePath, destination, workingDirectory: null);
            if (direct.Success) return true;
            problems.Add($"{toolName} 直接调用：{direct.Message}");

            // 打不开归档时先确认源文件还在——拖放来源是临时/虚拟文件时，它可能已经被删掉了
            if (!File.Exists(archivePath))
            {
                problems.Add("源压缩包在解压过程中已不可访问");
                error = string.Join("；", problems);
                return false;
            }

            // 归档损坏 / 加密属于内容问题，换路径重试没有意义
            if (!IsPathRelated(direct.ExitCode))
            {
                error = string.Join("；", problems);
                return false;
            }

            // 3) 切到压缩包所在目录，改用文件名调用（规避路径含特殊字符或过长）
            var archiveDir = Path.GetDirectoryName(archivePath);
            if (!string.IsNullOrEmpty(archiveDir) && Directory.Exists(archiveDir))
            {
                var local = RunExternalTool(tool.Value, Path.GetFileName(archivePath), destination, archiveDir);
                if (local.Success)
                {
                    Debug.WriteLine($"[Archive] '{archivePath}' 已改用本地文件名方式解压。");
                    return true;
                }
                problems.Add($"{toolName} 本地文件名调用：{local.Message}");
            }

            // 4) 临时沙箱兜底：在纯 ASCII 短路径下解压，成功后再搬回目标目录
            var sandbox = RunExternalToolInSandbox(tool.Value, archivePath, destination);
            if (sandbox.Success)
            {
                Debug.WriteLine($"[Archive] '{archivePath}' 已在临时沙箱中解压完成。");
                return true;
            }
            problems.Add($"{toolName} 临时目录解压：{sandbox.Message}");

            error = string.Join("；", problems);
            return false;
        }

        // =========================================================
        // 内置解码器
        // =========================================================

        private static bool TryExtractWithSharpCompress(string archivePath, string destination, out string? error)
        {
            try
            {
                using var archive = ArchiveFactory.OpenArchive(archivePath);
                foreach (var entry in archive.Entries.Where(entry => !entry.IsDirectory))
                {
                    entry.WriteToDirectory(destination, new ExtractionOptions
                    {
                        ExtractFullPath = true,
                        Overwrite = true
                    });
                }

                error = null;
                return true;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[Archive] SharpCompress 解压失败 '{archivePath}': {ex.Message}");
                error = ex.Message;
                return false;
            }
        }

        // =========================================================
        // 系统解压器
        // =========================================================

        /// <summary>这些退出码意味着“打不开压缩包或写不进目标”，可能与路径环境有关，值得换招重试。</summary>
        private static bool IsPathRelated(int exitCode) => exitCode is 5 or 6 or 9 or 10;

        private static ToolOutcome RunExternalTool((string Path, ExternalToolKind Kind) tool,
            string archiveArgument, string destination, string? workingDirectory)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = tool.Path,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = GetToolOutputEncoding(),
                    StandardErrorEncoding = GetToolOutputEncoding(),
                };
                if (!string.IsNullOrEmpty(workingDirectory)) psi.WorkingDirectory = workingDirectory;

                psi.ArgumentList.Add("x");
                psi.ArgumentList.Add("-y");
                if (tool.Kind == ExternalToolKind.Unrar)
                {
                    psi.ArgumentList.Add("-o+");
                    psi.ArgumentList.Add(archiveArgument);
                    // UnRAR 依赖目标路径末尾的分隔符识别“解压到该目录”
                    psi.ArgumentList.Add(destination + Path.DirectorySeparatorChar);
                }
                else
                {
                    psi.ArgumentList.Add("-o" + destination);
                    psi.ArgumentList.Add(archiveArgument);
                }

                using var process = Process.Start(psi);
                if (process == null)
                    return new ToolOutcome { Message = "无法启动系统解压工具" };

                // 立即关闭子进程的输入：遇到加密包询问密码时直接拿到 EOF，
                // 而不是挂起等待一个永远不会到来的输入。
                try { process.StandardInput.Close(); } catch { /* 已关闭 */ }

                var output = new StringBuilder();
                process.OutputDataReceived += (_, e) => AppendDiagnosticLine(output, e.Data);
                process.ErrorDataReceived += (_, e) => AppendDiagnosticLine(output, e.Data);
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();

                if (!process.WaitForExit(ExtractionTimeoutMs))
                {
                    try { process.Kill(entireProcessTree: true); } catch { /* 尽力而为 */ }
                    return new ToolOutcome { Message = "解压超时" };
                }

                process.WaitForExit(); // 等待异步输出读取结束

                var produced = Directory.Exists(destination)
                    && Directory.EnumerateFileSystemEntries(destination).Any();
                if (process.ExitCode is 0 or 1 && produced)
                    return new ToolOutcome { Success = true, ExitCode = process.ExitCode };

                return new ToolOutcome
                {
                    ExitCode = process.ExitCode,
                    Message = DescribeExitCode(process.ExitCode, output.ToString())
                };
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[Archive] 系统解压器异常 '{archiveArgument}': {ex}");
                return new ToolOutcome { Message = ex.Message };
            }
        }

        /// <summary>在临时目录里复制一份压缩包就地解压，成功后再把结果搬回目标目录。</summary>
        private static ToolOutcome RunExternalToolInSandbox((string Path, ExternalToolKind Kind) tool,
            string archivePath, string destination)
        {
            var sandboxRoot = Path.Combine(Path.GetTempPath(), "ModManager", "extract", Guid.NewGuid().ToString("N"));
            try
            {
                var source = new FileInfo(archivePath);
                if (source.Length > SandboxMaxBytes)
                    return new ToolOutcome { Message = "压缩包体积过大，已跳过临时目录方案" };

                var inputDir = Path.Combine(sandboxRoot, "in");
                var outputDir = Path.Combine(sandboxRoot, "out");
                Directory.CreateDirectory(inputDir);
                Directory.CreateDirectory(outputDir);

                var sandboxArchive = Path.Combine(inputDir, "archive" + source.Extension);
                File.Copy(archivePath, sandboxArchive, overwrite: true);

                var outcome = RunExternalTool(tool, sandboxArchive, outputDir, inputDir);
                if (!outcome.Success) return outcome;

                FileSystemHelper.CopyDirectory(outputDir, destination);
                var produced = Directory.Exists(destination)
                    && Directory.EnumerateFileSystemEntries(destination).Any();
                return produced
                    ? new ToolOutcome { Success = true }
                    : new ToolOutcome { Message = "临时目录中的解压结果为空" };
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[Archive] 临时沙箱解压失败 '{archivePath}': {ex}");
                return new ToolOutcome { Message = ex.Message };
            }
            finally
            {
                try { FileSystemHelper.DeleteEntry(sandboxRoot); } catch { /* 临时目录清理失败可忽略 */ }
            }
        }

        /// <summary>解压工具（WinRAR 中文版）按系统 OEM 代码页输出，用同一编码读取才不会乱码。</summary>
        private static Encoding? _toolOutputEncoding;

        private static Encoding GetToolOutputEncoding()
        {
            if (_toolOutputEncoding != null) return _toolOutputEncoding;
            try
            {
                Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
                _toolOutputEncoding = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
            }
            catch
            {
                _toolOutputEncoding = Encoding.UTF8; // 取不到系统代码页时退回 UTF-8
            }
            return _toolOutputEncoding;
        }

        /// <summary>把工具输出压成一行诊断信息；进度条与编码错乱的行会被丢掉。</summary>
        private static void AppendDiagnosticLine(StringBuilder buffer, string? line)
        {
            if (string.IsNullOrWhiteSpace(line)) return;
            if (line.Contains('%') || line.Contains('\b')) return; // 进度条
            var clean = new string(line.Where(c => !char.IsControl(c)).ToArray()).Trim();
            if (clean.Length == 0 || clean.Contains('\uFFFD')) return; // 编码错乱
            lock (buffer) buffer.AppendLine(clean);
        }

        private static string DescribeExitCode(int exitCode, string output)
        {
            var reason = exitCode switch
            {
                0 => "已完成",
                1 => "已完成（有警告）",
                2 => "压缩包已损坏或格式不受支持",
                3 => "压缩包数据校验失败（文件已损坏）",
                4 => "压缩包被其它程序锁定",
                5 => "写入目标失败（磁盘空间不足或没有写入权限）",
                6 => "无法打开压缩包（文件被占用或路径不可访问）",
                7 => "解压工具参数错误",
                8 => "内存不足",
                9 => "无法创建目标文件（路径过长或没有权限）",
                10 => "解压工具找不到可解压的内容（压缩包可能已被移动/删除，或路径无法访问）",
                11 => "密码错误，压缩包已加密",
                12 => "读取压缩包时出错（压缩包可能已加密或数据不完整）",
                13 => "压缩包已损坏或不是有效的 RAR 文件",
                255 => "解压被中断",
                _ => $"解压工具返回退出码 {exitCode}",
            };

            var tail = FirstInterestingLine(output);
            var detail = string.IsNullOrEmpty(tail) ? string.Empty : $"，工具提示：{tail}";
            return $"{reason}（退出码 {exitCode}{detail}）";
        }

        private static string FirstInterestingLine(string output)
        {
            if (string.IsNullOrEmpty(output)) return string.Empty;
            foreach (var raw in output.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var line = raw.Trim();
                if (line.Length < 4) continue;
                // 跳过版本横幅一类的噪声
                if (line.Contains("UNRAR", StringComparison.OrdinalIgnoreCase) ||
                    line.Contains("Roshal", StringComparison.OrdinalIgnoreCase) ||
                    line.Contains("Copyright", StringComparison.OrdinalIgnoreCase)) continue;
                return line.Length > 70 ? line[..70] : line;
            }
            return string.Empty;
        }

        // =========================================================
        // 探测系统解压器
        // =========================================================

        private static (string Path, ExternalToolKind Kind)? FindExternalTool()
        {
            if (_externalTool != null)
                return string.IsNullOrEmpty(_externalTool.Value.Path) ? null : _externalTool;

            foreach (var directory in EnumerateCandidateDirectories())
            {
                foreach (var name in new[] { "UnRAR.exe", "Rar.exe" })
                {
                    var rarTool = Path.Combine(directory, name);
                    if (File.Exists(rarTool))
                        return _externalTool = (rarTool, ExternalToolKind.Unrar);
                }

                foreach (var name in new[] { "7z.exe", "7za.exe", "7zz.exe" })
                {
                    var sevenZip = Path.Combine(directory, name);
                    if (File.Exists(sevenZip))
                        return _externalTool = (sevenZip, ExternalToolKind.SevenZip);
                }
            }

            _externalTool = (string.Empty, default);
            return null;
        }

        private static IEnumerable<string> EnumerateCandidateDirectories()
        {
            // 1) 注册表中的 WinRAR 安装信息（便携版装了 shell 扩展也会写 HKLM\SOFTWARE\WinRAR）
            foreach (var directory in WinrarDirectoriesFromRegistry()) yield return directory;

            // 2) .rar 文件关联指向的程序目录
            var associated = WinrarDirectoryFromAssociation();
            if (associated != null) yield return associated;

            // 3) 标准安装位置
            foreach (var programs in new[]
                     {
                         Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                         Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                     })
            {
                if (string.IsNullOrEmpty(programs)) continue;
                yield return Path.Combine(programs, "WinRAR");
                yield return Path.Combine(programs, "7-Zip");
            }

            // 4) 注册表中的 7-Zip 安装路径
            var sevenZipDirectory = SevenZipDirectoryFromRegistry();
            if (sevenZipDirectory != null) yield return sevenZipDirectory;

            // 5) PATH 环境变量
            var pathEnv = Environment.GetEnvironmentVariable("PATH");
            if (!string.IsNullOrEmpty(pathEnv))
                foreach (var dir in pathEnv.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    yield return dir;
        }

        private static IEnumerable<string> WinrarDirectoriesFromRegistry()
        {
            foreach (var root in new[] { Registry.LocalMachine, Registry.CurrentUser })
            {
                string? winrar = null;
                try
                {
                    using var key = root.OpenSubKey(@"SOFTWARE\WinRAR");
                    winrar = (key?.GetValue("exe64") as string) ?? (key?.GetValue("exe") as string);
                }
                catch { /* 注册表不可读时忽略 */ }

                if (!string.IsNullOrWhiteSpace(winrar))
                    yield return Path.GetDirectoryName(winrar)!;
            }
        }

        private static string? WinrarDirectoryFromAssociation()
        {
            try
            {
                using var assocKey = Registry.ClassesRoot.OpenSubKey(".rar");
                var className = assocKey?.GetValue(null) as string;
                if (string.IsNullOrWhiteSpace(className)) return null;

                using var cmdKey = Registry.ClassesRoot.OpenSubKey($"{className}\\shell\\open\\command");
                var executable = ParseExecutable(cmdKey?.GetValue(null) as string);
                return string.IsNullOrWhiteSpace(executable) ? null : Path.GetDirectoryName(executable);
            }
            catch
            {
                return null; // 关联缺失时忽略
            }
        }

        private static string? SevenZipDirectoryFromRegistry()
        {
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\7-Zip");
                var path = (key?.GetValue("Path64") ?? key?.GetValue("Path")) as string;
                return string.IsNullOrWhiteSpace(path) ? null : path;
            }
            catch
            {
                return null; // 忽略
            }
        }

        /// <summary>从关联命令行（如 "D:\...\WinRAR.exe" "%1"）提取可执行文件路径。</summary>
        private static string? ParseExecutable(string? command)
        {
            if (string.IsNullOrWhiteSpace(command)) return null;
            command = command.Trim();
            if (command.StartsWith('"'))
            {
                var end = command.IndexOf('"', 1);
                return end > 1 ? command[1..end] : null;
            }

            var space = command.IndexOf(' ');
            return space > 0 ? command[..space] : command;
        }
    }
}
