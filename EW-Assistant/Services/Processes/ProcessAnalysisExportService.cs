using EW_Assistant.Services.Reports;
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace EW_Assistant.Services.Processes
{
    public sealed class ProcessAnalysisExportService
    {
        public void ExportText(
            string markdown,
            string targetPath,
            string processName,
            string variantCode,
            string dateRangeText)
        {
            if (string.IsNullOrWhiteSpace(targetPath))
                throw new ArgumentException("导出路径不能为空。", nameof(targetPath));

            EnsureParentDirectory(targetPath);
            File.WriteAllText(
                targetPath,
                RenderText(markdown, processName, variantCode, dateRangeText),
                new UTF8Encoding(true));
        }

        public void ExportPdf(
            string markdown,
            string targetPath,
            string processName,
            string variantCode,
            string dateRangeText)
        {
            BrowserPdfExporter.ExportHtmlToPdf(
                RenderHtml(markdown, processName, variantCode, dateRangeText),
                targetPath,
                "未检测到可用于导出 PDF 的 Edge/Chrome 浏览器。建议先导出 TXT，或在系统中安装 Microsoft Edge。");
        }

        private static string RenderText(
            string markdown,
            string processName,
            string variantCode,
            string dateRangeText)
        {
            var sb = new StringBuilder();
            sb.AppendLine("B2B 工艺分析结论");
            sb.AppendLine("工艺：" + SafeText(processName, "B2B"));
            sb.AppendLine("数据类型：" + SafeText(variantCode, "未选择"));
            sb.AppendLine("日期范围：" + SafeText(dateRangeText, "未选择"));
            sb.AppendLine("导出时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine();
            sb.AppendLine(ToPlainText(markdown));
            return NormalizeNewLines(sb.ToString().TrimEnd() + Environment.NewLine);
        }

        private static string RenderHtml(
            string markdown,
            string processName,
            string variantCode,
            string dateRangeText)
        {
            var sb = new StringBuilder();
            sb.AppendLine("<!DOCTYPE html>");
            sb.AppendLine("<html lang=\"zh-CN\">");
            sb.AppendLine("<head>");
            sb.AppendLine("<meta charset=\"utf-8\"/>");
            sb.AppendLine("<title>B2B 工艺分析结论</title>");
            sb.AppendLine("<style>");
            sb.AppendLine(@"
*{box-sizing:border-box}
body{margin:0;background:#f6f8fb;color:#142033;font-family:'Microsoft YaHei UI','Segoe UI',sans-serif;line-height:1.62}
.page{max-width:980px;margin:0 auto;padding:30px 28px 44px}
.hero{background:#174274;color:#fff;border-radius:12px;padding:22px 26px}
.hero h1{margin:0;font-size:26px}
.meta{display:flex;flex-wrap:wrap;gap:8px;margin-top:12px}
.chip{display:inline-flex;border:1px solid rgba(255,255,255,.25);background:rgba(255,255,255,.13);border-radius:999px;padding:6px 11px;font-size:12px}
.card{background:#fff;border:1px solid #dce4ef;border-radius:10px;padding:18px 20px;margin-top:16px}
.markdown h1,.markdown h2,.markdown h3{margin:18px 0 9px;color:#0f172a}
.markdown h1{font-size:24px}.markdown h2{font-size:20px}.markdown h3{font-size:16px}
.markdown p{margin:9px 0;color:#25364b}
.markdown ul,.markdown ol{margin:9px 0 9px 24px;padding:0}
.markdown li{margin:5px 0}
.markdown blockquote{margin:12px 0;padding:11px 14px;border-left:4px solid #60a5fa;background:#eff6ff;color:#1e3a8a;border-radius:8px}
.markdown code{padding:2px 5px;border-radius:4px;background:#eef2ff;color:#1d4ed8;font-family:Consolas,monospace}
.footer{margin-top:18px;text-align:right;color:#64748b;font-size:12px}
@media print{body{background:#fff}.page{max-width:none;padding:0}.hero,.card{box-shadow:none;break-inside:avoid}}
");
            sb.AppendLine("</style>");
            sb.AppendLine("</head>");
            sb.AppendLine("<body>");
            sb.AppendLine("<div class=\"page\">");
            sb.AppendLine("<section class=\"hero\">");
            sb.AppendLine("<h1>B2B 工艺分析结论</h1>");
            sb.AppendLine("<div class=\"meta\">");
            sb.AppendLine("<span class=\"chip\">工艺：" + Encode(SafeText(processName, "B2B")) + "</span>");
            sb.AppendLine("<span class=\"chip\">数据类型：" + Encode(SafeText(variantCode, "未选择")) + "</span>");
            sb.AppendLine("<span class=\"chip\">日期范围：" + Encode(SafeText(dateRangeText, "未选择")) + "</span>");
            sb.AppendLine("</div>");
            sb.AppendLine("</section>");
            sb.AppendLine("<section class=\"card\">");
            sb.AppendLine("<div class=\"markdown\">");
            sb.AppendLine(SimpleMarkdownHtmlConverter.Convert(markdown));
            sb.AppendLine("</div>");
            sb.AppendLine("</section>");
            sb.AppendLine("<div class=\"footer\">导出时间：" + Encode(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")) + "</div>");
            sb.AppendLine("</div>");
            sb.AppendLine("</body>");
            sb.AppendLine("</html>");
            return sb.ToString();
        }

        private static string ToPlainText(string markdown)
        {
            if (string.IsNullOrWhiteSpace(markdown))
                return "暂无分析正文。";

            var lines = markdown.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            var sb = new StringBuilder();
            var inCodeBlock = false;
            var pendingBlank = false;

            foreach (var rawLine in lines)
            {
                var line = rawLine ?? string.Empty;
                var trimmed = line.Trim();
                if (trimmed.StartsWith("```", StringComparison.Ordinal))
                {
                    inCodeBlock = !inCodeBlock;
                    continue;
                }

                if (string.IsNullOrWhiteSpace(trimmed))
                {
                    pendingBlank = sb.Length > 0;
                    continue;
                }

                if (pendingBlank && sb.Length > 0)
                {
                    sb.AppendLine();
                    pendingBlank = false;
                }

                if (!inCodeBlock && IsMarkdownTableSeparator(trimmed))
                    continue;

                var text = inCodeBlock ? line.TrimEnd() : ConvertMarkdownLine(trimmed);
                if (!string.IsNullOrWhiteSpace(text))
                    sb.AppendLine(text);
            }

            return sb.ToString().Trim();
        }

        private static string ConvertMarkdownLine(string line)
        {
            if (LooksLikeMarkdownTableRow(line))
                return string.Join("\t", SplitMarkdownTableRow(line).Select(CleanInlineMarkdown).Where(x => !string.IsNullOrWhiteSpace(x)));

            var text = Regex.Replace(line ?? string.Empty, @"^#{1,6}\s+", string.Empty);
            text = Regex.Replace(text, @"^>\s?", string.Empty);
            text = Regex.Replace(text, @"^\s*[-*+]\s+", "- ");
            text = Regex.Replace(text, @"^\s*(\d+)[.)]\s+", "$1. ");
            return CleanInlineMarkdown(text);
        }

        private static string CleanInlineMarkdown(string text)
        {
            text = Regex.Replace(text ?? string.Empty, @"\[(.+?)\]\((https?://.+?)\)", "$1（$2）");
            text = Regex.Replace(text, @"!\[(.*?)\]\((.*?)\)", "$1");
            text = Regex.Replace(text, @"\*\*(.+?)\*\*", "$1");
            text = Regex.Replace(text, @"__(.+?)__", "$1");
            text = Regex.Replace(text, @"`(.+?)`", "$1");
            text = Regex.Replace(text, @"(?<!\*)\*(?!\*)(.+?)(?<!\*)\*(?!\*)", "$1");
            return text.Trim();
        }

        private static bool LooksLikeMarkdownTableRow(string text)
        {
            return !string.IsNullOrWhiteSpace(text)
                && text.Contains("|")
                && text.Trim().Trim('|').Contains("|");
        }

        private static string[] SplitMarkdownTableRow(string text)
        {
            return (text ?? string.Empty)
                .Trim()
                .Trim('|')
                .Split('|')
                .Select(x => x.Trim())
                .ToArray();
        }

        private static bool IsMarkdownTableSeparator(string text)
        {
            if (string.IsNullOrWhiteSpace(text) || !text.Contains("|"))
                return false;

            var normalized = text.Replace("|", string.Empty).Replace(":", string.Empty).Replace("-", string.Empty).Trim();
            return normalized.Length == 0;
        }

        private static string SafeText(string text, string fallback)
        {
            return string.IsNullOrWhiteSpace(text) ? fallback : text.Trim();
        }

        private static string Encode(string text)
        {
            return WebUtility.HtmlEncode(text ?? string.Empty);
        }

        private static string NormalizeNewLines(string text)
        {
            return (text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", Environment.NewLine);
        }

        private static void EnsureParentDirectory(string path)
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(directory))
                Directory.CreateDirectory(directory);
        }
    }
}
