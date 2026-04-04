using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using EW_Assistant.Domain.Reports;
using Newtonsoft.Json;

namespace EW_Assistant.Services.Reports
{
    public enum ReportExportFormat
    {
        Package,
        Html,
        Pdf,
        Markdown
    }

    /// <summary>
    /// 报表导出服务：支持导出图文包、HTML、PDF 和原始 Markdown。
    /// </summary>
    public class ReportExportService
    {
        private readonly ReportStorageService _storage;
        private readonly StructuredReportPreviewBuilder _previewBuilder;

        public ReportExportService(ReportStorageService storage = null, StructuredReportPreviewBuilder previewBuilder = null)
        {
            _storage = storage ?? new ReportStorageService();
            _previewBuilder = previewBuilder ?? new StructuredReportPreviewBuilder(_storage);
        }

        public void Export(ReportInfo info, ReportExportFormat format, string targetPath)
        {
            if (info == null)
            {
                throw new ArgumentNullException("info");
            }

            if (string.IsNullOrWhiteSpace(targetPath))
            {
                throw new ArgumentException("导出路径不能为空。", "targetPath");
            }

            switch (format)
            {
                case ReportExportFormat.Package:
                    ExportPackage(info, targetPath);
                    break;
                case ReportExportFormat.Html:
                    ExportHtml(info, targetPath);
                    break;
                case ReportExportFormat.Pdf:
                    ExportPdf(info, targetPath);
                    break;
                case ReportExportFormat.Markdown:
                    _storage.ExportReportFile(info, targetPath);
                    break;
                default:
                    throw new InvalidOperationException("不支持的导出格式：" + format);
            }
        }

        private void ExportPackage(ReportInfo info, string targetPath)
        {
            var bundle = BuildBundle(info);
            var tempDir = CreateTempExportDirectory();

            try
            {
                WriteBundleFiles(tempDir, bundle, usePackageHtml: true, includeChartAssets: true);

                EnsureTargetParentDirectory(targetPath);
                if (File.Exists(targetPath))
                {
                    File.Delete(targetPath);
                }

                ZipFile.CreateFromDirectory(tempDir, targetPath, CompressionLevel.Optimal, false);
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private void ExportHtml(ReportInfo info, string targetPath)
        {
            var bundle = BuildBundle(info);
            EnsureTargetParentDirectory(targetPath);
            File.WriteAllText(targetPath, bundle.StandaloneHtml, new UTF8Encoding(true));
        }

        private void ExportPdf(ReportInfo info, string targetPath)
        {
            var bundle = BuildBundle(info);
            var browserPath = TryResolvePdfBrowserPath();
            if (string.IsNullOrWhiteSpace(browserPath))
            {
                throw new InvalidOperationException("未检测到可用于导出 PDF 的 Edge/Chrome 浏览器。建议先导出 HTML，或在系统中安装 Microsoft Edge。");
            }

            var tempDir = CreateTempExportDirectory();
            try
            {
                var htmlPath = Path.Combine(tempDir, "report.html");
                File.WriteAllText(htmlPath, bundle.StandaloneHtml, new UTF8Encoding(true));

                EnsureTargetParentDirectory(targetPath);
                if (File.Exists(targetPath))
                {
                    File.Delete(targetPath);
                }

                var htmlUri = new Uri(htmlPath).AbsoluteUri;
                var arguments = string.Format(
                    CultureInfo.InvariantCulture,
                    "--headless --disable-gpu --allow-file-access-from-files --print-to-pdf=\"{0}\" \"{1}\"",
                    targetPath,
                    htmlUri);

                using var process = new Process();
                process.StartInfo = new ProcessStartInfo
                {
                    FileName = browserPath,
                    Arguments = arguments,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };

                process.Start();
                if (!process.WaitForExit(45000))
                {
                    try { process.Kill(); } catch { }
                    throw new InvalidOperationException("导出 PDF 超时，浏览器未在预期时间内完成渲染。");
                }

                if (process.ExitCode != 0 || !File.Exists(targetPath))
                {
                    throw new InvalidOperationException("浏览器返回失败，未能生成 PDF 文件。");
                }
            }
            finally
            {
                TryDeleteDirectory(tempDir);
            }
        }

        private ReportExportBundle BuildBundle(ReportInfo info)
        {
            var preview = _previewBuilder.Build(info);
            var sourceMarkdown = SafeRead(() => _storage.ReadReportContent(info));
            var analysisMarkdown = !string.IsNullOrWhiteSpace(preview.AnalysisMarkdown)
                ? preview.AnalysisMarkdown
                : SafeRead(() => _storage.ReadReportAnalysisContent(info));
            var dataJson = SafeRead(() => _storage.ReadReportDataSnapshot(info));

            var chartAssets = new List<ReportChartAsset>();
            AddChartAsset(chartAssets, "primary-chart.svg", preview.PrimaryChart, 860, 320);
            AddChartAsset(chartAssets, "secondary-chart.svg", preview.SecondaryChart, 860, 320);
            AddChartAsset(
                chartAssets,
                "tertiary-chart.svg",
                preview.TertiaryChart,
                preview?.TertiaryChart != null && preview.TertiaryChart.Kind == ReportChartKind.Donut ? 280 : 860,
                preview?.TertiaryChart != null && preview.TertiaryChart.Kind == ReportChartKind.Donut ? 92 : 340);

            return new ReportExportBundle
            {
                Info = info,
                Preview = preview,
                SourceMarkdown = sourceMarkdown,
                AnalysisMarkdown = analysisMarkdown,
                DataJson = dataJson,
                ChartAssets = chartAssets,
                StandaloneHtml = ReportHtmlRenderer.Render(info, preview, chartAssets, true),
                PackageHtml = ReportHtmlRenderer.Render(info, preview, chartAssets, false)
            };
        }

        private static void AddChartAsset(IList<ReportChartAsset> assets, string fileName, ReportChartDefinition chart, int width, int height)
        {
            if (assets == null || chart == null)
            {
                return;
            }

            assets.Add(new ReportChartAsset
            {
                FileName = fileName,
                Chart = chart,
                Svg = ReportSvgChartRenderer.Render(chart, width, height)
            });
        }

        private static string SafeRead(Func<string> reader)
        {
            try
            {
                return reader != null ? (reader() ?? string.Empty) : string.Empty;
            }
            catch
            {
                return string.Empty;
            }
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
            var path = Path.Combine(Path.GetTempPath(), "ew-report-export-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            return path;
        }

        private void WriteBundleFiles(string rootDir, ReportExportBundle bundle, bool usePackageHtml, bool includeChartAssets)
        {
            var htmlPath = Path.Combine(rootDir, "report.html");
            File.WriteAllText(htmlPath, usePackageHtml ? bundle.PackageHtml : bundle.StandaloneHtml, new UTF8Encoding(true));

            if (!string.IsNullOrWhiteSpace(bundle.SourceMarkdown))
            {
                File.WriteAllText(Path.Combine(rootDir, "report.md"), bundle.SourceMarkdown, new UTF8Encoding(true));
            }

            if (!string.IsNullOrWhiteSpace(bundle.AnalysisMarkdown))
            {
                File.WriteAllText(Path.Combine(rootDir, "analysis.md"), bundle.AnalysisMarkdown, new UTF8Encoding(true));
            }

            if (!string.IsNullOrWhiteSpace(bundle.DataJson))
            {
                File.WriteAllText(Path.Combine(rootDir, "data.json"), bundle.DataJson, new UTF8Encoding(true));
            }

            if (includeChartAssets && bundle.ChartAssets != null && bundle.ChartAssets.Count > 0)
            {
                var assetDir = Path.Combine(rootDir, "assets");
                Directory.CreateDirectory(assetDir);
                foreach (var asset in bundle.ChartAssets.Where(a => !string.IsNullOrWhiteSpace(a?.Svg)))
                {
                    File.WriteAllText(Path.Combine(assetDir, asset.FileName), asset.Svg, new UTF8Encoding(true));
                }
            }

            var manifest = new
            {
                title = bundle.Info.Title,
                reportType = bundle.Info.Type.ToString(),
                dateLabel = bundle.Info.DateLabel,
                sourceFileName = bundle.Info.FileName,
                sourceFilePath = bundle.Info.FilePath,
                reportGeneratedAt = bundle.Info.GeneratedAt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                exportedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                includedFiles = BuildIncludedFiles(bundle, includeChartAssets)
            };
            File.WriteAllText(Path.Combine(rootDir, "manifest.json"), JsonConvert.SerializeObject(manifest, Formatting.Indented), new UTF8Encoding(true));
        }

        private static IList<string> BuildIncludedFiles(ReportExportBundle bundle, bool includeChartAssets)
        {
            var files = new List<string> { "report.html" };
            if (!string.IsNullOrWhiteSpace(bundle.SourceMarkdown)) files.Add("report.md");
            if (!string.IsNullOrWhiteSpace(bundle.AnalysisMarkdown)) files.Add("analysis.md");
            if (!string.IsNullOrWhiteSpace(bundle.DataJson)) files.Add("data.json");
            files.Add("manifest.json");

            if (includeChartAssets && bundle.ChartAssets != null)
            {
                foreach (var asset in bundle.ChartAssets.Where(a => !string.IsNullOrWhiteSpace(a?.Svg)))
                {
                    files.Add("assets/" + asset.FileName);
                }
            }

            return files;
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
                // 临时目录删除失败时忽略，避免影响主流程
            }
        }
    }
}
