using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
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
            AddChartAsset(chartAssets, "tertiary-chart.svg", preview.TertiaryChart, 860, 340);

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

    internal class ReportExportBundle
    {
        public ReportInfo Info { get; set; }
        public StructuredReportPreview Preview { get; set; }
        public string SourceMarkdown { get; set; }
        public string AnalysisMarkdown { get; set; }
        public string DataJson { get; set; }
        public IList<ReportChartAsset> ChartAssets { get; set; }
        public string StandaloneHtml { get; set; }
        public string PackageHtml { get; set; }
    }

    internal class ReportChartAsset
    {
        public string FileName { get; set; }
        public ReportChartDefinition Chart { get; set; }
        public string Svg { get; set; }
    }

    internal static class ReportHtmlRenderer
    {
        public static string Render(ReportInfo info, StructuredReportPreview preview, IList<ReportChartAsset> chartAssets, bool inlineSvg)
        {
            var sb = new StringBuilder();
            sb.AppendLine("<!DOCTYPE html>");
            sb.AppendLine("<html lang=\"zh-CN\">");
            sb.AppendLine("<head>");
            sb.AppendLine("<meta charset=\"utf-8\"/>");
            sb.AppendLine("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\"/>");
            sb.AppendLine("<title>" + Encode(info?.Title ?? "报表") + "</title>");
            sb.AppendLine("<style>");
            sb.AppendLine(@"
:root{
  --bg:#edf2f7;
  --card:#ffffff;
  --line:#dbe3ee;
  --text:#132033;
  --muted:#66758a;
  --blue:#2563eb;
  --orange:#f97316;
  --green:#16a34a;
  --red:#dc2626;
  --shadow:0 12px 32px rgba(15,23,42,.08);
}
*{box-sizing:border-box}
body{
  margin:0;
  background:
    radial-gradient(circle at top left, rgba(37,99,235,.12), transparent 28%),
    linear-gradient(180deg,#f8fbff 0%,var(--bg) 100%);
  color:var(--text);
  font-family:'Microsoft YaHei UI','Segoe UI',sans-serif;
  line-height:1.6;
}
.page{max-width:1180px;margin:0 auto;padding:28px 24px 40px}
.hero{
  background:linear-gradient(135deg,#0f172a 0%,#1d4ed8 58%,#38bdf8 100%);
  color:#fff;border-radius:24px;padding:28px 32px;box-shadow:var(--shadow);position:relative;overflow:hidden
}
.hero:after{
  content:'';position:absolute;right:-70px;top:-70px;width:220px;height:220px;border-radius:50%;
  background:rgba(255,255,255,.12)
}
.hero h1{margin:0;font-size:30px;letter-spacing:.4px}
.hero-meta{display:flex;flex-wrap:wrap;gap:10px;margin-top:14px}
.chip{
  display:inline-flex;align-items:center;padding:7px 12px;border-radius:999px;
  background:rgba(255,255,255,.14);border:1px solid rgba(255,255,255,.2);font-size:13px
}
.grid{display:grid;gap:16px}
.kpis{grid-template-columns:repeat(auto-fit,minmax(220px,1fr));margin-top:18px}
.card{
  background:var(--card);border:1px solid var(--line);border-radius:20px;padding:18px 20px;
  box-shadow:var(--shadow)
}
.section-title{margin:0 0 10px;font-size:20px}
.kpi{position:relative;overflow:hidden}
.kpi:before{
  content:'';position:absolute;left:18px;top:0;width:44px;height:4px;border-radius:999px;background:var(--accent,#2563eb)
}
.kpi-label{margin-top:10px;font-size:12px;color:var(--muted)}
.kpi-value{margin-top:8px;font-size:34px;font-weight:700;line-height:1.15}
.kpi-hint{margin-top:10px;color:var(--muted);font-size:13px}
.charts{grid-template-columns:repeat(2,minmax(0,1fr));margin-top:18px}
.chart-card.full{grid-column:1/-1}
.chart-sub{margin:0 0 12px;color:var(--muted);font-size:13px}
.chart-stage{
  background:linear-gradient(180deg,#ffffff 0%,#f9fbff 100%);
  border:1px solid #e8eef7;border-radius:16px;padding:8px;min-height:220px
}
.analysis,.detail,.notes{margin-top:18px}
.markdown h1,.markdown h2,.markdown h3{margin:20px 0 10px}
.markdown h2{font-size:22px}
.markdown h3{font-size:18px}
.markdown p{margin:10px 0;color:#26364d}
.markdown ul{margin:10px 0 10px 22px;padding:0}
.markdown li{margin:6px 0}
.markdown blockquote{
  margin:12px 0;padding:12px 16px;border-left:4px solid #93c5fd;
  background:#eff6ff;color:#1e3a8a;border-radius:12px
}
.markdown code{
  padding:2px 6px;border-radius:6px;background:#eef2ff;color:#1d4ed8;font-family:Consolas,monospace
}
table{width:100%;border-collapse:collapse}
th,td{padding:10px 12px;border-bottom:1px solid #e5e7eb;text-align:left;font-size:13px;vertical-align:top}
th{background:#f8fafc;color:#475569}
tr:nth-child(even) td{background:#fbfdff}
.notes-list{margin:0;padding-left:20px;color:var(--muted)}
.notes-list li{margin:8px 0}
.footer{margin-top:18px;color:var(--muted);font-size:12px;text-align:right}
@media print{
  body{background:#fff}
  .page{max-width:none;padding:0}
  .hero,.card{box-shadow:none}
}
@media (max-width:860px){
  .page{padding:18px 14px 28px}
  .hero{padding:22px 20px}
  .hero h1{font-size:24px}
  .charts{grid-template-columns:1fr}
  .chart-card.full{grid-column:auto}
}
");
            sb.AppendLine("</style>");
            sb.AppendLine("</head>");
            sb.AppendLine("<body>");
            sb.AppendLine("<div class=\"page\">");
            sb.AppendLine("<section class=\"hero\">");
            sb.AppendLine("<h1>" + Encode(info?.Title ?? "报表") + "</h1>");
            sb.AppendLine("<div class=\"hero-meta\">");
            sb.AppendLine("<span class=\"chip\">类型：" + Encode(info?.TypeDisplayName ?? info?.Type.ToString() ?? "报表") + "</span>");
            sb.AppendLine("<span class=\"chip\">区间：" + Encode(info?.DateLabel ?? "未解析日期") + "</span>");
            sb.AppendLine("<span class=\"chip\">源文件：" + Encode(info?.FileName ?? "未知") + "</span>");
            sb.AppendLine("<span class=\"chip\">更新时间：" + Encode(info != null ? info.GeneratedAt.ToString("yyyy-MM-dd HH:mm") : DateTime.Now.ToString("yyyy-MM-dd HH:mm")) + "</span>");
            sb.AppendLine("</div>");
            sb.AppendLine("</section>");

            if (preview?.Kpis != null && preview.Kpis.Count > 0)
            {
                sb.AppendLine("<section class=\"grid kpis\">");
                foreach (var kpi in preview.Kpis)
                {
                    var accent = EncodeBrushHex(kpi?.AccentBrush, "#2563eb");
                    sb.AppendLine("<article class=\"card kpi\" style=\"--accent:" + accent + "\">");
                    sb.AppendLine("<div class=\"kpi-label\">" + Encode(kpi?.Title) + "</div>");
                    sb.AppendLine("<div class=\"kpi-value\">" + Encode(kpi?.Value) + "</div>");
                    if (!string.IsNullOrWhiteSpace(kpi?.Hint))
                    {
                        sb.AppendLine("<div class=\"kpi-hint\">" + Encode(kpi.Hint) + "</div>");
                    }
                    sb.AppendLine("</article>");
                }
                sb.AppendLine("</section>");
            }

            AppendCharts(sb, preview, chartAssets, inlineSvg);
            AppendAnalysis(sb, preview);
            AppendDetailTable(sb, preview);
            AppendNotes(sb, preview);

            sb.AppendLine("<div class=\"footer\">导出时间：" + Encode(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")) + "</div>");
            sb.AppendLine("</div>");
            sb.AppendLine("</body>");
            sb.AppendLine("</html>");
            return sb.ToString();
        }

        private static void AppendCharts(StringBuilder sb, StructuredReportPreview preview, IList<ReportChartAsset> chartAssets, bool inlineSvg)
        {
            var items = new[]
            {
                new { Chart = preview?.PrimaryChart, Asset = chartAssets?.FirstOrDefault(a => a.FileName == "primary-chart.svg"), Full = false },
                new { Chart = preview?.SecondaryChart, Asset = chartAssets?.FirstOrDefault(a => a.FileName == "secondary-chart.svg"), Full = false },
                new { Chart = preview?.TertiaryChart, Asset = chartAssets?.FirstOrDefault(a => a.FileName == "tertiary-chart.svg"), Full = true }
            }.Where(x => x.Chart != null).ToList();

            if (items.Count == 0)
            {
                return;
            }

            sb.AppendLine("<section class=\"grid charts\">");
            foreach (var item in items)
            {
                sb.AppendLine("<article class=\"card chart-card" + (item.Full ? " full" : string.Empty) + "\">");
                sb.AppendLine("<h2 class=\"section-title\">" + Encode(item.Chart.Title) + "</h2>");
                if (!string.IsNullOrWhiteSpace(item.Chart.Subtitle))
                {
                    sb.AppendLine("<p class=\"chart-sub\">" + Encode(item.Chart.Subtitle) + "</p>");
                }

                sb.AppendLine("<div class=\"chart-stage\">");
                if (inlineSvg)
                {
                    sb.AppendLine(item.Asset != null ? item.Asset.Svg : ReportSvgChartRenderer.Render(item.Chart, item.Full ? 860 : 520, item.Full ? 340 : 320));
                }
                else if (item.Asset != null)
                {
                    sb.AppendLine("<img src=\"assets/" + Encode(item.Asset.FileName) + "\" alt=\"" + Encode(item.Chart.Title) + "\" style=\"width:100%;height:auto;display:block;\"/>");
                }
                else
                {
                    sb.AppendLine(ReportSvgChartRenderer.Render(item.Chart, item.Full ? 860 : 520, item.Full ? 340 : 320));
                }
                sb.AppendLine("</div>");
                sb.AppendLine("</article>");
            }
            sb.AppendLine("</section>");
        }

        private static void AppendAnalysis(StringBuilder sb, StructuredReportPreview preview)
        {
            sb.AppendLine("<section class=\"card analysis\">");
            sb.AppendLine("<h2 class=\"section-title\">AI 分析正文</h2>");
            sb.AppendLine("<div class=\"markdown\">");
            sb.AppendLine(SimpleMarkdownHtmlConverter.Convert(preview?.AnalysisMarkdown));
            sb.AppendLine("</div>");
            sb.AppendLine("</section>");
        }

        private static void AppendDetailTable(StringBuilder sb, StructuredReportPreview preview)
        {
            if (preview?.DetailTable == null || preview.DetailTable.Rows.Count == 0)
            {
                return;
            }

            sb.AppendLine("<section class=\"card detail\">");
            sb.AppendLine("<h2 class=\"section-title\">" + Encode(preview.DetailTitle ?? "明细数据") + "</h2>");
            sb.AppendLine("<table>");
            sb.AppendLine("<thead><tr>");
            foreach (DataColumn column in preview.DetailTable.Columns)
            {
                sb.AppendLine("<th>" + Encode(column.ColumnName) + "</th>");
            }
            sb.AppendLine("</tr></thead>");
            sb.AppendLine("<tbody>");
            foreach (DataRow row in preview.DetailTable.Rows)
            {
                sb.AppendLine("<tr>");
                foreach (DataColumn column in preview.DetailTable.Columns)
                {
                    sb.AppendLine("<td>" + Encode(Convert.ToString(row[column], CultureInfo.InvariantCulture)) + "</td>");
                }
                sb.AppendLine("</tr>");
            }
            sb.AppendLine("</tbody></table>");
            sb.AppendLine("</section>");
        }

        private static void AppendNotes(StringBuilder sb, StructuredReportPreview preview)
        {
            if (preview?.Notes == null || preview.Notes.Count == 0)
            {
                return;
            }

            sb.AppendLine("<section class=\"card notes\">");
            sb.AppendLine("<h2 class=\"section-title\">注意事项</h2>");
            sb.AppendLine("<ul class=\"notes-list\">");
            foreach (var note in preview.Notes.Where(x => !string.IsNullOrWhiteSpace(x)))
            {
                sb.AppendLine("<li>" + Encode(note) + "</li>");
            }
            sb.AppendLine("</ul>");
            sb.AppendLine("</section>");
        }

        private static string Encode(string text)
        {
            return WebUtility.HtmlEncode(text ?? string.Empty);
        }

        private static string EncodeBrushHex(System.Windows.Media.Brush brush, string fallback)
        {
            if (brush is System.Windows.Media.SolidColorBrush solid)
            {
                return string.Format(
                    CultureInfo.InvariantCulture,
                    "#{0:X2}{1:X2}{2:X2}",
                    solid.Color.R,
                    solid.Color.G,
                    solid.Color.B);
            }

            return fallback;
        }
    }

    internal static class SimpleMarkdownHtmlConverter
    {
        public static string Convert(string markdown)
        {
            if (string.IsNullOrWhiteSpace(markdown))
            {
                return "<blockquote>暂无分析正文。</blockquote>";
            }

            var lines = markdown.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            var sb = new StringBuilder();
            var paragraph = new List<string>();
            var inList = false;
            var inQuote = false;

            void FlushParagraph()
            {
                if (paragraph.Count == 0) return;
                var content = string.Join("<br/>", paragraph.Select(FormatInline));
                sb.AppendLine("<p>" + content + "</p>");
                paragraph.Clear();
            }

            void CloseList()
            {
                if (!inList) return;
                sb.AppendLine("</ul>");
                inList = false;
            }

            void CloseQuote()
            {
                if (!inQuote) return;
                sb.AppendLine("</blockquote>");
                inQuote = false;
            }

            foreach (var rawLine in lines)
            {
                var line = rawLine ?? string.Empty;
                var trimmed = line.Trim();

                if (string.IsNullOrWhiteSpace(trimmed))
                {
                    FlushParagraph();
                    CloseList();
                    CloseQuote();
                    continue;
                }

                if (trimmed.StartsWith("### ", StringComparison.Ordinal))
                {
                    FlushParagraph();
                    CloseList();
                    CloseQuote();
                    sb.AppendLine("<h3>" + FormatInline(trimmed.Substring(4)) + "</h3>");
                    continue;
                }

                if (trimmed.StartsWith("## ", StringComparison.Ordinal))
                {
                    FlushParagraph();
                    CloseList();
                    CloseQuote();
                    sb.AppendLine("<h2>" + FormatInline(trimmed.Substring(3)) + "</h2>");
                    continue;
                }

                if (trimmed.StartsWith("# ", StringComparison.Ordinal))
                {
                    FlushParagraph();
                    CloseList();
                    CloseQuote();
                    sb.AppendLine("<h1>" + FormatInline(trimmed.Substring(2)) + "</h1>");
                    continue;
                }

                if (trimmed.StartsWith("- ", StringComparison.Ordinal) || trimmed.StartsWith("* ", StringComparison.Ordinal))
                {
                    FlushParagraph();
                    CloseQuote();
                    if (!inList)
                    {
                        sb.AppendLine("<ul>");
                        inList = true;
                    }
                    sb.AppendLine("<li>" + FormatInline(trimmed.Substring(2)) + "</li>");
                    continue;
                }

                if (trimmed.StartsWith("> ", StringComparison.Ordinal))
                {
                    FlushParagraph();
                    CloseList();
                    if (!inQuote)
                    {
                        sb.AppendLine("<blockquote>");
                        inQuote = true;
                    }
                    sb.AppendLine("<p>" + FormatInline(trimmed.Substring(2)) + "</p>");
                    continue;
                }

                CloseList();
                CloseQuote();
                paragraph.Add(trimmed);
            }

            FlushParagraph();
            CloseList();
            CloseQuote();
            return sb.ToString();
        }

        private static string FormatInline(string text)
        {
            var encoded = WebUtility.HtmlEncode(text ?? string.Empty);
            encoded = Regex.Replace(encoded, @"\[(.+?)\]\((https?://.+?)\)", "<a href=\"$2\" target=\"_blank\" rel=\"noreferrer\">$1</a>");
            encoded = Regex.Replace(encoded, @"\*\*(.+?)\*\*", "<strong>$1</strong>");
            encoded = Regex.Replace(encoded, @"`(.+?)`", "<code>$1</code>");
            encoded = Regex.Replace(encoded, @"(?<!\*)\*(?!\*)(.+?)(?<!\*)\*(?!\*)", "<em>$1</em>");
            return encoded;
        }
    }

    internal static class ReportSvgChartRenderer
    {
        public static string Render(ReportChartDefinition chart, int width, int height)
        {
            if (chart == null || width <= 0 || height <= 0)
            {
                return string.Empty;
            }

            switch (chart.Kind)
            {
                case ReportChartKind.StackedBar:
                    return RenderStackedBar(chart, width, height);
                case ReportChartKind.Bar:
                    return RenderBar(chart, width, height);
                case ReportChartKind.Line:
                    return RenderLine(chart, width, height);
                case ReportChartKind.Donut:
                    return RenderDonut(chart, width, height);
                default:
                    return RenderEmpty(chart.EmptyHint, width, height);
            }
        }

        private static string RenderStackedBar(ReportChartDefinition chart, int width, int height)
        {
            var count = GetPointCount(chart);
            if (count <= 0)
            {
                return RenderEmpty(chart.EmptyHint, width, height);
            }

            var max = 0d;
            for (int i = 0; i < count; i++)
            {
                var sum = chart.Series.Sum(s => GetValue(s, i));
                if (sum > max) max = sum;
            }
            if (max <= 0)
            {
                return RenderEmpty(chart.EmptyHint, width, height);
            }

            var niceMax = GetNiceMax(max, chart.ValueFormat);
            var layout = ChartLayout.Create(width, height);
            var sb = StartSvg(width, height);
            AppendGrid(sb, layout, niceMax, chart.ValueFormat);

            var slotWidth = layout.PlotWidth / Math.Max(1, count);
            var barWidth = Math.Min(34d, slotWidth * 0.58d);
            for (int i = 0; i < count; i++)
            {
                var x = layout.PlotLeft + slotWidth * i + (slotWidth - barWidth) / 2d;
                var bottom = layout.PlotBottom;
                foreach (var series in chart.Series)
                {
                    var value = GetValue(series, i);
                    if (value <= 0) continue;
                    var barHeight = value / niceMax * layout.PlotHeight;
                    var top = bottom - barHeight;
                    sb.AppendFormat(
                        CultureInfo.InvariantCulture,
                        "<rect x=\"{0:F2}\" y=\"{1:F2}\" width=\"{2:F2}\" height=\"{3:F2}\" rx=\"6\" ry=\"6\" fill=\"{4}\"/>",
                        x,
                        top,
                        barWidth,
                        Math.Max(0.1d, bottom - top),
                        Encode(series.ColorHex ?? "#94A3B8"));
                    sb.AppendLine();
                    bottom = top;
                }
            }

            AppendXAxisLabels(sb, layout, chart.Labels, count, true);
            return EndSvg(sb);
        }

        private static string RenderBar(ReportChartDefinition chart, int width, int height)
        {
            var count = GetPointCount(chart);
            var series = chart.Series.FirstOrDefault();
            if (count <= 0 || series == null)
            {
                return RenderEmpty(chart.EmptyHint, width, height);
            }

            var max = series.Values.DefaultIfEmpty(0d).Max();
            if (max <= 0)
            {
                return RenderEmpty(chart.EmptyHint, width, height);
            }

            var niceMax = GetNiceMax(max, chart.ValueFormat);
            var layout = ChartLayout.Create(width, height);
            var sb = StartSvg(width, height);
            AppendGrid(sb, layout, niceMax, chart.ValueFormat);

            var slotWidth = layout.PlotWidth / Math.Max(1, count);
            var barWidth = Math.Min(32d, slotWidth * 0.58d);
            for (int i = 0; i < count; i++)
            {
                var value = GetValue(series, i);
                if (value <= 0) continue;
                var x = layout.PlotLeft + slotWidth * i + (slotWidth - barWidth) / 2d;
                var barHeight = value / niceMax * layout.PlotHeight;
                var y = layout.PlotBottom - barHeight;
                sb.AppendFormat(
                    CultureInfo.InvariantCulture,
                    "<rect x=\"{0:F2}\" y=\"{1:F2}\" width=\"{2:F2}\" height=\"{3:F2}\" rx=\"6\" ry=\"6\" fill=\"{4}\"/>",
                    x,
                    y,
                    barWidth,
                    Math.Max(0.1d, barHeight),
                    Encode(series.ColorHex ?? "#2563EB"));
                sb.AppendLine();
            }

            AppendXAxisLabels(sb, layout, chart.Labels, count, true);
            return EndSvg(sb);
        }

        private static string RenderLine(ReportChartDefinition chart, int width, int height)
        {
            var count = GetPointCount(chart);
            var series = chart.Series.FirstOrDefault();
            if (count <= 0 || series == null)
            {
                return RenderEmpty(chart.EmptyHint, width, height);
            }

            var max = series.Values.DefaultIfEmpty(0d).Max();
            if (chart.ValueFormat == ReportChartValueFormat.Percent)
            {
                max = Math.Max(100d, max);
            }
            if (max <= 0)
            {
                return RenderEmpty(chart.EmptyHint, width, height);
            }

            var niceMax = GetNiceMax(max, chart.ValueFormat);
            var layout = ChartLayout.Create(width, height);
            var sb = StartSvg(width, height);
            AppendGrid(sb, layout, niceMax, chart.ValueFormat);

            var stepX = count > 1 ? layout.PlotWidth / (count - 1d) : 0d;
            var points = new List<Tuple<double, double>>();
            for (int i = 0; i < count; i++)
            {
                var x = count == 1 ? layout.PlotLeft + layout.PlotWidth / 2d : layout.PlotLeft + stepX * i;
                var value = GetValue(series, i);
                var y = layout.PlotBottom - value / niceMax * layout.PlotHeight;
                points.Add(Tuple.Create(x, y));
            }

            var lineColor = series.ColorHex ?? "#16A34A";
            var area = new StringBuilder();
            area.AppendFormat(CultureInfo.InvariantCulture, "M {0:F2} {1:F2} ", points[0].Item1, layout.PlotBottom);
            foreach (var point in points)
            {
                area.AppendFormat(CultureInfo.InvariantCulture, "L {0:F2} {1:F2} ", point.Item1, point.Item2);
            }
            area.AppendFormat(CultureInfo.InvariantCulture, "L {0:F2} {1:F2} Z", points[points.Count - 1].Item1, layout.PlotBottom);
            sb.AppendLine("<path d=\"" + area + "\" fill=\"" + Encode(ToRgba(lineColor, 0.12)) + "\" stroke=\"none\"/>");

            var polyline = string.Join(" ", points.Select(p => string.Format(CultureInfo.InvariantCulture, "{0:F2},{1:F2}", p.Item1, p.Item2)));
            sb.AppendLine("<polyline fill=\"none\" stroke=\"" + Encode(lineColor) + "\" stroke-width=\"3\" stroke-linecap=\"round\" stroke-linejoin=\"round\" points=\"" + polyline + "\"/>");
            foreach (var point in points)
            {
                sb.AppendFormat(CultureInfo.InvariantCulture, "<circle cx=\"{0:F2}\" cy=\"{1:F2}\" r=\"4.5\" fill=\"{2}\"/>", point.Item1, point.Item2, Encode(lineColor));
                sb.AppendLine();
            }

            AppendXAxisLabels(sb, layout, chart.Labels, count, false);
            return EndSvg(sb);
        }

        private static string RenderDonut(ReportChartDefinition chart, int width, int height)
        {
            var series = (chart.Series ?? new List<ReportChartSeriesDefinition>()).Where(s => GetValue(s, 0) > 0).ToList();
            if (series.Count == 0)
            {
                return RenderEmpty(chart.EmptyHint, width, height);
            }

            var total = series.Sum(s => GetValue(s, 0));
            if (total <= 0)
            {
                return RenderEmpty(chart.EmptyHint, width, height);
            }

            var cx = width / 2d;
            var cy = height / 2d;
            var radius = Math.Min(width, height) * 0.28d;
            var strokeWidth = radius * 0.36d;
            var sb = StartSvg(width, height);

            var startAngle = -90d;
            foreach (var item in series)
            {
                var value = GetValue(item, 0);
                var sweep = value / total * 360d;
                if (sweep >= 360d)
                {
                    sweep = 359.99d;
                }

                sb.AppendLine(BuildArcPath(cx, cy, radius, startAngle, sweep, item.ColorHex ?? "#94A3B8", strokeWidth));
                startAngle += sweep;
            }

            sb.AppendFormat(CultureInfo.InvariantCulture,
                "<text x=\"{0:F2}\" y=\"{1:F2}\" text-anchor=\"middle\" font-size=\"28\" font-weight=\"700\" fill=\"#111827\">{2}</text>",
                cx,
                cy + 4d,
                Encode(chart.CenterText ?? FormatValue(total, chart.ValueFormat)));
            sb.AppendLine();
            if (!string.IsNullOrWhiteSpace(chart.CenterSubtext))
            {
                sb.AppendFormat(CultureInfo.InvariantCulture,
                    "<text x=\"{0:F2}\" y=\"{1:F2}\" text-anchor=\"middle\" font-size=\"14\" fill=\"#64748B\">{2}</text>",
                    cx,
                    cy + 30d,
                    Encode(chart.CenterSubtext));
                sb.AppendLine();
            }

            return EndSvg(sb);
        }

        private static string RenderEmpty(string message, int width, int height)
        {
            var sb = StartSvg(width, height);
            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "<rect x=\"18\" y=\"18\" width=\"{0}\" height=\"{1}\" rx=\"18\" ry=\"18\" fill=\"#F8FAFC\" stroke=\"#E5E7EB\"/>",
                Math.Max(0, width - 36),
                Math.Max(0, height - 36));
            sb.AppendLine();
            sb.AppendFormat(
                CultureInfo.InvariantCulture,
                "<text x=\"{0:F2}\" y=\"{1:F2}\" text-anchor=\"middle\" font-size=\"16\" fill=\"#94A3B8\">{2}</text>",
                width / 2d,
                height / 2d,
                Encode(string.IsNullOrWhiteSpace(message) ? "暂无图表数据" : message));
            sb.AppendLine();
            return EndSvg(sb);
        }

        private static StringBuilder StartSvg(int width, int height)
        {
            var sb = new StringBuilder();
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {0} {1}\" width=\"100%\" height=\"auto\" role=\"img\">",
                width,
                height);
            sb.AppendLine();
            sb.AppendLine("<rect x=\"0\" y=\"0\" width=\"100%\" height=\"100%\" fill=\"#FFFFFF\"/>");
            return sb;
        }

        private static string EndSvg(StringBuilder sb)
        {
            sb.AppendLine("</svg>");
            return sb.ToString();
        }

        private static void AppendGrid(StringBuilder sb, ChartLayout layout, double maxValue, ReportChartValueFormat format)
        {
            const int steps = 4;
            for (int i = 0; i <= steps; i++)
            {
                var y = layout.PlotBottom - layout.PlotHeight * i / steps;
                var stroke = i == 0 ? "#CBD5E1" : "#E5E7EB";
                sb.AppendFormat(CultureInfo.InvariantCulture, "<line x1=\"{0:F2}\" y1=\"{1:F2}\" x2=\"{2:F2}\" y2=\"{1:F2}\" stroke=\"{3}\" stroke-width=\"1\"/>", layout.PlotLeft, y, layout.PlotRight, stroke);
                sb.AppendLine();
                sb.AppendFormat(CultureInfo.InvariantCulture,
                    "<text x=\"{0:F2}\" y=\"{1:F2}\" text-anchor=\"end\" font-size=\"12\" fill=\"#64748B\">{2}</text>",
                    layout.PlotLeft - 8d,
                    y + 4d,
                    Encode(FormatValue(maxValue * i / steps, format)));
                sb.AppendLine();
            }

            sb.AppendFormat(CultureInfo.InvariantCulture, "<line x1=\"{0:F2}\" y1=\"{1:F2}\" x2=\"{0:F2}\" y2=\"{2:F2}\" stroke=\"#CBD5E1\" stroke-width=\"1.2\"/>", layout.PlotLeft, layout.PlotTop, layout.PlotBottom);
            sb.AppendLine();
            sb.AppendFormat(CultureInfo.InvariantCulture, "<line x1=\"{0:F2}\" y1=\"{1:F2}\" x2=\"{2:F2}\" y2=\"{1:F2}\" stroke=\"#CBD5E1\" stroke-width=\"1.2\"/>", layout.PlotLeft, layout.PlotBottom, layout.PlotRight);
            sb.AppendLine();
        }

        private static void AppendXAxisLabels(StringBuilder sb, ChartLayout layout, IList<string> labels, int count, bool useSlotCenters)
        {
            if (labels == null || labels.Count == 0 || count <= 0)
            {
                return;
            }

            var maxLabels = Math.Max(4, (int)(layout.PlotWidth / 60d));
            var step = Math.Max(1, (int)Math.Ceiling(count / (double)maxLabels));
            if (count == 1)
            {
                sb.AppendFormat(CultureInfo.InvariantCulture,
                    "<text x=\"{0:F2}\" y=\"{1:F2}\" text-anchor=\"middle\" font-size=\"12\" fill=\"#64748B\">{2}</text>",
                    layout.PlotLeft + layout.PlotWidth / 2d,
                    layout.PlotBottom + 22d,
                    Encode(labels[0]));
                sb.AppendLine();
                return;
            }

            var slotWidth = useSlotCenters
                ? layout.PlotWidth / Math.Max(1, count)
                : layout.PlotWidth / Math.Max(1, count - 1d);

            for (int i = 0; i < count; i++)
            {
                if (i % step != 0 && i != count - 1)
                {
                    continue;
                }

                var x = useSlotCenters
                    ? layout.PlotLeft + slotWidth * i + slotWidth / 2d
                    : layout.PlotLeft + slotWidth * i;
                var label = i < labels.Count ? labels[i] : string.Empty;
                sb.AppendFormat(CultureInfo.InvariantCulture,
                    "<text x=\"{0:F2}\" y=\"{1:F2}\" text-anchor=\"middle\" font-size=\"12\" fill=\"#64748B\">{2}</text>",
                    x,
                    layout.PlotBottom + 22d,
                    Encode(label));
                sb.AppendLine();
            }
        }

        private static string BuildArcPath(double cx, double cy, double radius, double startAngle, double sweepAngle, string color, double strokeWidth)
        {
            var start = Polar(cx, cy, radius, startAngle);
            var end = Polar(cx, cy, radius, startAngle + sweepAngle);
            var largeArc = sweepAngle > 180d ? 1 : 0;
            return string.Format(
                CultureInfo.InvariantCulture,
                "<path d=\"M {0:F2} {1:F2} A {2:F2} {2:F2} 0 {3} 1 {4:F2} {5:F2}\" fill=\"none\" stroke=\"{6}\" stroke-width=\"{7:F2}\" stroke-linecap=\"butt\"/>",
                start.Item1,
                start.Item2,
                radius,
                largeArc,
                end.Item1,
                end.Item2,
                Encode(color),
                strokeWidth);
        }

        private static Tuple<double, double> Polar(double cx, double cy, double radius, double angle)
        {
            var radians = Math.PI * angle / 180d;
            return Tuple.Create(
                cx + radius * Math.Cos(radians),
                cy + radius * Math.Sin(radians));
        }

        private static int GetPointCount(ReportChartDefinition chart)
        {
            if (chart == null)
            {
                return 0;
            }

            var labelCount = chart.Labels != null ? chart.Labels.Count : 0;
            var valueCount = chart.Series != null && chart.Series.Count > 0
                ? chart.Series.Max(s => s != null && s.Values != null ? s.Values.Count : 0)
                : 0;
            return Math.Max(labelCount, valueCount);
        }

        private static double GetValue(ReportChartSeriesDefinition series, int index)
        {
            if (series == null || series.Values == null || index < 0 || index >= series.Values.Count)
            {
                return 0d;
            }

            return series.Values[index];
        }

        private static double GetNiceMax(double value, ReportChartValueFormat format)
        {
            if (format == ReportChartValueFormat.Percent)
            {
                return 100d;
            }

            if (value <= 0)
            {
                return 1d;
            }

            var exponent = Math.Pow(10d, Math.Floor(Math.Log10(value)));
            var normalized = value / exponent;
            if (normalized <= 1d) return exponent;
            if (normalized <= 2d) return 2d * exponent;
            if (normalized <= 5d) return 5d * exponent;
            return 10d * exponent;
        }

        private static string FormatValue(double value, ReportChartValueFormat format)
        {
            switch (format)
            {
                case ReportChartValueFormat.Percent:
                    return value.ToString("0", CultureInfo.InvariantCulture) + "%";
                case ReportChartValueFormat.DurationMinutes:
                    if (value >= 60d)
                    {
                        return (value / 60d).ToString("0.#", CultureInfo.InvariantCulture) + "h";
                    }
                    return value.ToString("0", CultureInfo.InvariantCulture) + "m";
                default:
                    if (value >= 10000d)
                    {
                        return (value / 1000d).ToString("0.#", CultureInfo.InvariantCulture) + "k";
                    }
                    return value.ToString("0", CultureInfo.InvariantCulture);
            }
        }

        private static string ToRgba(string colorHex, double alpha)
        {
            try
            {
                var parsed = colorHex ?? "#16A34A";
                if (parsed.StartsWith("#", StringComparison.Ordinal))
                {
                    parsed = parsed.Substring(1);
                }

                if (parsed.Length == 6)
                {
                    var r = int.Parse(parsed.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    var g = int.Parse(parsed.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    var b = int.Parse(parsed.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    return string.Format(CultureInfo.InvariantCulture, "rgba({0},{1},{2},{3:0.###})", r, g, b, alpha);
                }
            }
            catch
            {
                // ignore
            }

            return "rgba(37,99,235,0.12)";
        }

        private static string Encode(string text)
        {
            return WebUtility.HtmlEncode(text ?? string.Empty);
        }
    }

    internal sealed class ChartLayout
    {
        public double PlotLeft { get; private set; }
        public double PlotTop { get; private set; }
        public double PlotRight { get; private set; }
        public double PlotBottom { get; private set; }
        public double PlotWidth { get { return PlotRight - PlotLeft; } }
        public double PlotHeight { get { return PlotBottom - PlotTop; } }

        public static ChartLayout Create(int width, int height)
        {
            return new ChartLayout
            {
                PlotLeft = 68d,
                PlotTop = 20d,
                PlotRight = Math.Max(80d, width - 20d),
                PlotBottom = Math.Max(80d, height - 44d)
            };
        }
    }
}
