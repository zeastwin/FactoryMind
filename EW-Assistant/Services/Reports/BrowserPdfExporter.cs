using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace EW_Assistant.Services.Reports
{
    internal static class BrowserPdfExporter
    {
        public static void ExportHtmlToPdf(string html, string targetPath, string missingBrowserMessage)
        {
            if (string.IsNullOrWhiteSpace(targetPath))
            {
                throw new ArgumentException("导出路径不能为空。", "targetPath");
            }

            var browserPath = TryResolvePdfBrowserPath();
            if (string.IsNullOrWhiteSpace(browserPath))
            {
                throw new InvalidOperationException(string.IsNullOrWhiteSpace(missingBrowserMessage)
                    ? "未检测到可用于导出 PDF 的 Edge/Chrome 浏览器。"
                    : missingBrowserMessage);
            }

            var tempDir = CreateTempExportDirectory();
            try
            {
                var htmlPath = Path.Combine(tempDir, "report.html");
                var tempPdfPath = Path.Combine(tempDir, "report.pdf");
                var profileDir = Path.Combine(tempDir, "browser-profile");
                Directory.CreateDirectory(profileDir);
                File.WriteAllText(htmlPath, string.IsNullOrWhiteSpace(html) ? BuildEmptyHtml() : html, new UTF8Encoding(true));

                EnsureTargetParentDirectory(targetPath);

                var htmlUri = new Uri(htmlPath).AbsoluteUri;
                var arguments = string.Format(
                    CultureInfo.InvariantCulture,
                    "--headless --disable-gpu --disable-extensions --no-first-run --disable-background-networking --allow-file-access-from-files --user-data-dir=\"{0}\" --print-to-pdf-no-header --no-pdf-header-footer --print-to-pdf=\"{1}\" \"{2}\"",
                    profileDir,
                    tempPdfPath,
                    htmlUri);

                var output = new StringBuilder();
                using (var process = new Process())
                {
                    process.StartInfo = new ProcessStartInfo
                    {
                        FileName = browserPath,
                        Arguments = arguments,
                        UseShellExecute = false,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        CreateNoWindow = true,
                        WindowStyle = ProcessWindowStyle.Hidden
                    };
                    process.OutputDataReceived += (s, e) => AppendProcessOutput(output, e.Data);
                    process.ErrorDataReceived += (s, e) => AppendProcessOutput(output, e.Data);

                    process.Start();
                    process.BeginOutputReadLine();
                    process.BeginErrorReadLine();
                    if (!process.WaitForExit(45000))
                    {
                        try { process.Kill(); } catch { }
                        throw new InvalidOperationException("导出 PDF 超时，浏览器未在预期时间内完成渲染。" + BuildBrowserErrorSuffix(output.ToString()));
                    }

                    process.WaitForExit();

                    if (process.ExitCode != 0 || !IsValidGeneratedPdf(tempPdfPath))
                    {
                        throw new InvalidOperationException("浏览器返回失败，未能生成 PDF 文件。" + BuildBrowserErrorSuffix(output.ToString()));
                    }
                }

                try
                {
                    File.Copy(tempPdfPath, targetPath, true);
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException("PDF 已渲染完成，但写入目标文件失败：" + ex.Message, ex);
                }
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private static string TryResolvePdfBrowserPath()
        {
            var candidates = new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Microsoft", "Edge", "Application", "msedge.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Microsoft", "Edge", "Application", "msedge.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Edge", "Application", "msedge.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Google", "Chrome", "Application", "chrome.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Google", "Chrome", "Application", "chrome.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Google", "Chrome", "Application", "chrome.exe")
            };

            return candidates.FirstOrDefault(File.Exists);
        }

        private static void EnsureTargetParentDirectory(string path)
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }
        }

        private static string CreateTempExportDirectory()
        {
            var path = Path.Combine(Path.GetTempPath(), "ew-pdf-export-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            return path;
        }

        private static void TryDeleteDirectory(string path)
        {
            try
            {
                if (Directory.Exists(path))
                {
                    Directory.Delete(path, true);
                }
            }
            catch
            {
                // 临时目录删除失败时忽略，避免影响主流程。
            }
        }

        private static void AppendProcessOutput(StringBuilder output, string data)
        {
            if (output == null || string.IsNullOrWhiteSpace(data))
            {
                return;
            }

            lock (output)
            {
                if (output.Length > 4000)
                {
                    return;
                }

                output.AppendLine(data.Trim());
            }
        }

        private static string BuildBrowserErrorSuffix(string output)
        {
            if (string.IsNullOrWhiteSpace(output))
            {
                return string.Empty;
            }

            var compact = string.Join(
                "；",
                output
                    .Replace("\r\n", "\n")
                    .Replace('\r', '\n')
                    .Split('\n')
                    .Select(x => x.Trim())
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Take(5));

            return string.IsNullOrWhiteSpace(compact) ? string.Empty : " 浏览器输出：" + compact;
        }

        private static bool IsValidGeneratedPdf(string path)
        {
            try
            {
                return File.Exists(path) && new FileInfo(path).Length > 0;
            }
            catch
            {
                return false;
            }
        }

        private static string BuildEmptyHtml()
        {
            return "<!DOCTYPE html><html><head><meta charset=\"utf-8\"/></head><body>暂无内容</body></html>";
        }
    }
}
