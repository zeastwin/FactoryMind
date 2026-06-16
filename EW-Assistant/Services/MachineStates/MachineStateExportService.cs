using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using EW_Assistant.Domain.MachineStates;
using EW_Assistant.Services.Reports;

namespace EW_Assistant.Services.MachineStates
{
    public enum MachineStateExportFormat
    {
        Pdf,
        Markdown,
        Text
    }

    /// <summary>
    /// 状态分析报告导出服务，支持 PDF、Markdown 原文与纯文本报告。
    /// </summary>
    public class MachineStateExportService
    {
        private readonly MachineStateStorageService _storage;

        public MachineStateExportService(MachineStateStorageService storage = null)
        {
            _storage = storage ?? new MachineStateStorageService();
        }

        public void Export(MachineStateReportInfo info, MachineStateExportFormat format, string targetPath)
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
                case MachineStateExportFormat.Pdf:
                    ExportPdf(info, targetPath);
                    break;
                case MachineStateExportFormat.Markdown:
                    _storage.ExportReport(info, targetPath);
                    break;
                case MachineStateExportFormat.Text:
                    ExportText(info, targetPath);
                    break;
                default:
                    throw new InvalidOperationException("不支持的导出格式：" + format);
            }
        }

        private void ExportPdf(MachineStateReportInfo info, string targetPath)
        {
            var html = RenderHtml(info);
            BrowserPdfExporter.ExportHtmlToPdf(
                html,
                targetPath,
                "未检测到可用于导出 PDF 的 Edge/Chrome 浏览器。建议先导出 Markdown，或在系统中安装 Microsoft Edge。");
        }

        private void ExportText(MachineStateReportInfo info, string targetPath)
        {
            var directory = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(targetPath, RenderText(info), new UTF8Encoding(true));
        }

        private string RenderText(MachineStateReportInfo info)
        {
            var data = _storage.ReadDataSnapshot(info);
            var analysisMarkdown = _storage.ReadAnalysisContent(info);
            var sourceMarkdown = _storage.ReadReportContent(info);
            if (string.IsNullOrWhiteSpace(analysisMarkdown))
            {
                analysisMarkdown = sourceMarkdown;
            }

            var sb = new StringBuilder();
            AppendTextTitle(sb, info?.Title ?? "机台状态分析");
            sb.AppendLine("时间范围：" + (info?.DateLabel ?? MachineStateMarkdownFormatter.FormatRange(data)));
            sb.AppendLine("源文件：" + (data?.SourceFileName ?? info?.FileName ?? "未知"));
            sb.AppendLine("导出时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            if (data != null)
            {
                sb.AppendLine("设备/工站/产线：" + data.DeviceCount + " 台 / " + data.StationCount + " 个 / " + data.LineCount + " 条");
                sb.AppendLine("行数/有效片段：" + data.RowCount + " / " + data.ParsedRowCount);
                sb.AppendLine();
                AppendTextTitle(sb, "概览指标");
                AppendTextPair(sb, "总观测时长", FormatDuration(data.TotalObservedSeconds));
                AppendTextPair(sb, "运行率", FormatPercent(data.RunningRate) + "（" + FormatDuration(data.RunningSeconds) + "）");
                AppendTextPair(sb, "待机/空闲率", FormatPercent(data.IdleRate) + "（" + FormatDuration(data.IdleSeconds) + "）");
                AppendTextPair(sb, "异常停机率", FormatPercent(data.AbnormalRate) + "（" + FormatDuration(data.AbnormalSeconds) + "）");
                AppendTextPair(sb, "计划停机占比", FormatPercent(data.PlannedDowntimeRate) + "（" + FormatDuration(data.PlannedDowntimeSeconds) + "）");
                AppendTextPair(sb, "日常维护占比", FormatPercent(data.MaintenanceRate) + "（" + FormatDuration(data.MaintenanceSeconds) + "）");
            }

            sb.AppendLine();
            AppendTextTitle(sb, "AI 分析");
            sb.AppendLine(ToPlainText(analysisMarkdown));

            if (data != null)
            {
                AppendTextStateSummary(sb, data);
                AppendTextTopErrors(sb, data);
                AppendTextTargets(sb, "重点机台", data.TopEntities);
                AppendTextTargets(sb, "重点工站", data.TopStations);
                AppendTextTargets(sb, "重点产线", data.TopLines);
                AppendTextWarnings(sb, data.Warnings);
            }

            return NormalizeTextNewLines(sb.ToString().TrimEnd() + Environment.NewLine);
        }

        private string RenderHtml(MachineStateReportInfo info)
        {
            var data = _storage.ReadDataSnapshot(info);
            var analysisMarkdown = _storage.ReadAnalysisContent(info);
            var sourceMarkdown = _storage.ReadReportContent(info);
            if (string.IsNullOrWhiteSpace(analysisMarkdown))
            {
                analysisMarkdown = sourceMarkdown;
            }

            var sb = new StringBuilder();
            sb.AppendLine("<!DOCTYPE html>");
            sb.AppendLine("<html lang=\"zh-CN\">");
            sb.AppendLine("<head>");
            sb.AppendLine("<meta charset=\"utf-8\"/>");
            sb.AppendLine("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\"/>");
            sb.AppendLine("<title>" + Encode(info.Title) + "</title>");
            sb.AppendLine("<style>");
            sb.AppendLine(@"
*{box-sizing:border-box}
body{margin:0;background:#f3f6fb;color:#142033;font-family:'Source Han Sans SC','Source Han Sans CN','Noto Sans CJK SC','Microsoft YaHei UI','Segoe UI',sans-serif;line-height:1.62}
.page{max-width:1120px;margin:0 auto;padding:28px 24px 42px}
.hero{background:#163d73;color:#fff;border-radius:14px;padding:24px 28px}
.hero h1{margin:0;font-size:28px}
.meta{display:flex;flex-wrap:wrap;gap:8px;margin-top:12px}
.chip{display:inline-flex;border:1px solid rgba(255,255,255,.24);background:rgba(255,255,255,.12);border-radius:999px;padding:6px 11px;font-size:12px}
.grid{display:grid;gap:14px}
.kpis{grid-template-columns:repeat(3,minmax(0,1fr));margin-top:16px}
.card{background:#fff;border:1px solid #dce4ef;border-radius:10px;padding:16px 18px;margin-top:16px}
.kpi{margin-top:0}
.label{font-size:12px;color:#64748b}
.value{margin-top:7px;font-size:24px;font-weight:700;color:#0f172a}
.hint{margin-top:6px;color:#64748b;font-size:12px}
h2{font-size:20px;margin:0 0 12px}
h3{font-size:16px;margin:18px 0 8px}
.markdown h1,.markdown h2,.markdown h3{margin:18px 0 9px}
.markdown p{margin:9px 0;color:#25364b}
.markdown ul,.markdown ol{margin:9px 0 9px 24px;padding:0}
.markdown li{margin:5px 0}
.markdown blockquote{margin:12px 0;padding:11px 14px;border-left:4px solid #60a5fa;background:#eff6ff;color:#1e3a8a;border-radius:8px}
.markdown code{padding:2px 5px;border-radius:4px;background:#eef2ff;color:#1d4ed8;font-family:Consolas,monospace}
table{width:100%;border-collapse:collapse}
th,td{padding:8px 10px;border-bottom:1px solid #e5e7eb;text-align:left;font-size:12px;vertical-align:top}
th{background:#f8fafc;color:#475569}
tr:nth-child(even) td{background:#fbfdff}
.footer{margin-top:18px;text-align:right;color:#64748b;font-size:12px}
@media print{body{background:#fff}.page{max-width:none;padding:0}.hero,.card{box-shadow:none;break-inside:avoid}.card{break-inside:avoid}}
");
            sb.AppendLine("</style>");
            sb.AppendLine("</head>");
            sb.AppendLine("<body>");
            sb.AppendLine("<div class=\"page\">");
            AppendHero(sb, info, data);
            AppendKpis(sb, data);

            sb.AppendLine("<section class=\"card\">");
            sb.AppendLine("<h2>AI 分析</h2>");
            sb.AppendLine("<div class=\"markdown\">");
            sb.AppendLine(SimpleMarkdownHtmlConverter.Convert(analysisMarkdown));
            sb.AppendLine("</div>");
            sb.AppendLine("</section>");

            if (data != null)
            {
                AppendStateSummary(sb, data);
                AppendTopErrors(sb, data);
                AppendTargetTable(sb, "重点机台", data.TopEntities);
                AppendTargetTable(sb, "重点工站", data.TopStations);
                AppendTargetTable(sb, "重点产线", data.TopLines);
                AppendWarnings(sb, data.Warnings);
            }

            sb.AppendLine("<div class=\"footer\">导出时间：" + Encode(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")) + "</div>");
            sb.AppendLine("</div>");
            sb.AppendLine("</body>");
            sb.AppendLine("</html>");
            return sb.ToString();
        }

        private static void AppendHero(StringBuilder sb, MachineStateReportInfo info, MachineStateAnalysisData data)
        {
            sb.AppendLine("<section class=\"hero\">");
            sb.AppendLine("<h1>" + Encode(info?.Title ?? "机台状态分析") + "</h1>");
            sb.AppendLine("<div class=\"meta\">");
            sb.AppendLine("<span class=\"chip\">区间：" + Encode(info?.DateLabel ?? MachineStateMarkdownFormatter.FormatRange(data)) + "</span>");
            sb.AppendLine("<span class=\"chip\">源文件：" + Encode(data?.SourceFileName ?? info?.FileName ?? "未知") + "</span>");
            sb.AppendLine("<span class=\"chip\">设备：" + (data == null ? "0" : data.DeviceCount.ToString()) + " 台</span>");
            sb.AppendLine("<span class=\"chip\">工站：" + (data == null ? "0" : data.StationCount.ToString()) + " 个</span>");
            sb.AppendLine("<span class=\"chip\">产线：" + (data == null ? "0" : data.LineCount.ToString()) + " 条</span>");
            sb.AppendLine("</div>");
            sb.AppendLine("</section>");
        }

        private static void AppendKpis(StringBuilder sb, MachineStateAnalysisData data)
        {
            if (data == null)
            {
                return;
            }

            sb.AppendLine("<section class=\"grid kpis\">");
            AppendKpi(sb, "总观测时长", FormatDuration(data.TotalObservedSeconds), "有效片段 " + data.ParsedRowCount + " / " + data.RowCount);
            AppendKpi(sb, "运行率", FormatPercent(data.RunningRate), FormatDuration(data.RunningSeconds));
            AppendKpi(sb, "待机/空闲率", FormatPercent(data.IdleRate), FormatDuration(data.IdleSeconds));
            AppendKpi(sb, "异常停机率", FormatPercent(data.AbnormalRate), FormatDuration(data.AbnormalSeconds));
            AppendKpi(sb, "计划停机占比", FormatPercent(data.PlannedDowntimeRate), FormatDuration(data.PlannedDowntimeSeconds));
            AppendKpi(sb, "日常维护占比", FormatPercent(data.MaintenanceRate), FormatDuration(data.MaintenanceSeconds));
            sb.AppendLine("</section>");
        }

        private static void AppendKpi(StringBuilder sb, string label, string value, string hint)
        {
            sb.AppendLine("<article class=\"card kpi\">");
            sb.AppendLine("<div class=\"label\">" + Encode(label) + "</div>");
            sb.AppendLine("<div class=\"value\">" + Encode(value) + "</div>");
            sb.AppendLine("<div class=\"hint\">" + Encode(hint) + "</div>");
            sb.AppendLine("</article>");
        }

        private static void AppendStateSummary(StringBuilder sb, MachineStateAnalysisData data)
        {
            var rows = (data.StateSummaries ?? new List<MachineStateStateSummary>()).Take(12).ToList();
            if (rows.Count == 0)
            {
                return;
            }

            sb.AppendLine("<section class=\"card\">");
            sb.AppendLine("<h2>状态占比</h2>");
            sb.AppendLine("<table><thead><tr><th>状态</th><th>代码</th><th>次数</th><th>时长</th><th>占比</th></tr></thead><tbody>");
            foreach (var item in rows)
            {
                sb.AppendLine("<tr><td>" + Encode(item.Category) + "</td><td>" + Encode(item.StateCode) + "</td><td>" + item.Count + "</td><td>" + Encode(FormatDuration(item.DurationSeconds)) + "</td><td>" + Encode(FormatPercent(item.Rate)) + "</td></tr>");
            }
            sb.AppendLine("</tbody></table>");
            sb.AppendLine("</section>");
        }

        private static void AppendTopErrors(StringBuilder sb, MachineStateAnalysisData data)
        {
            var rows = (data.TopErrors ?? new List<MachineStateErrorSummary>()).Take(12).ToList();
            if (rows.Count == 0)
            {
                return;
            }

            sb.AppendLine("<section class=\"card\">");
            sb.AppendLine("<h2>Top 异常/停机</h2>");
            sb.AppendLine("<table><thead><tr><th>类型</th><th>代码</th><th>类别</th><th>次数</th><th>时长</th><th>占比</th></tr></thead><tbody>");
            foreach (var item in rows)
            {
                sb.AppendLine("<tr><td>" + Encode(item.ErrorMessage) + "</td><td>" + Encode(item.ErrorCode) + "</td><td>" + Encode(item.Category) + "</td><td>" + item.Count + "</td><td>" + Encode(FormatDuration(item.DurationSeconds)) + "</td><td>" + Encode(FormatPercent(item.Rate)) + "</td></tr>");
            }
            sb.AppendLine("</tbody></table>");
            sb.AppendLine("</section>");
        }

        private static void AppendTargetTable(StringBuilder sb, string title, IEnumerable<MachineStateTargetSummary> items)
        {
            var rows = (items ?? new List<MachineStateTargetSummary>()).Take(10).ToList();
            if (rows.Count == 0)
            {
                return;
            }

            sb.AppendLine("<section class=\"card\">");
            sb.AppendLine("<h2>" + Encode(title) + "</h2>");
            sb.AppendLine("<table><thead><tr><th>对象</th><th>次数</th><th>总停机</th><th>异常/停机</th><th>计划停机</th><th>日常维护</th></tr></thead><tbody>");
            foreach (var item in rows)
            {
                sb.AppendLine("<tr><td>" + Encode(item.Name) + "</td><td>" + item.Count + "</td><td>" + Encode(FormatDuration(item.DowntimeSeconds)) + "</td><td>" + Encode(FormatDuration(item.AbnormalSeconds)) + "</td><td>" + Encode(FormatDuration(item.PlannedDowntimeSeconds)) + "</td><td>" + Encode(FormatDuration(item.MaintenanceSeconds)) + "</td></tr>");
            }
            sb.AppendLine("</tbody></table>");
            sb.AppendLine("</section>");
        }

        private static void AppendWarnings(StringBuilder sb, IEnumerable<string> warnings)
        {
            var rows = (warnings ?? new List<string>()).Where(w => !string.IsNullOrWhiteSpace(w)).Take(20).ToList();
            if (rows.Count == 0)
            {
                return;
            }

            sb.AppendLine("<section class=\"card\">");
            sb.AppendLine("<h2>数据注意事项</h2>");
            sb.AppendLine("<ul>");
            foreach (var warning in rows)
            {
                sb.AppendLine("<li>" + Encode(warning) + "</li>");
            }
            sb.AppendLine("</ul>");
            sb.AppendLine("</section>");
        }

        private static void AppendTextStateSummary(StringBuilder sb, MachineStateAnalysisData data)
        {
            var rows = (data.StateSummaries ?? new List<MachineStateStateSummary>()).Take(12).ToList();
            if (rows.Count == 0)
            {
                return;
            }

            sb.AppendLine();
            AppendTextTitle(sb, "状态占比");
            foreach (var item in rows)
            {
                sb.AppendLine("- " + item.Category + "（" + item.StateCode + "）：" + item.Count + " 次，" + FormatDuration(item.DurationSeconds) + "，" + FormatPercent(item.Rate));
            }
        }

        private static void AppendTextTopErrors(StringBuilder sb, MachineStateAnalysisData data)
        {
            var rows = (data.TopErrors ?? new List<MachineStateErrorSummary>()).Take(12).ToList();
            if (rows.Count == 0)
            {
                return;
            }

            sb.AppendLine();
            AppendTextTitle(sb, "Top 异常/停机");
            foreach (var item in rows)
            {
                sb.AppendLine("- " + SafeText(item.ErrorMessage) + "：" + item.Count + " 次，" + FormatDuration(item.DurationSeconds) + "，" + FormatPercent(item.Rate) + "，类别 " + SafeText(item.Category) + "，代码 " + SafeText(item.ErrorCode));
            }
        }

        private static void AppendTextTargets(StringBuilder sb, string title, IEnumerable<MachineStateTargetSummary> items)
        {
            var rows = (items ?? new List<MachineStateTargetSummary>()).Take(10).ToList();
            if (rows.Count == 0)
            {
                return;
            }

            sb.AppendLine();
            AppendTextTitle(sb, title);
            foreach (var item in rows)
            {
                sb.AppendLine("- " + SafeText(item.Name) + "：" + item.Count + " 次，总停机 " + FormatDuration(item.DowntimeSeconds) +
                              "，异常/停机 " + FormatDuration(item.AbnormalSeconds) +
                              "，计划停机 " + FormatDuration(item.PlannedDowntimeSeconds) +
                              "，日常维护 " + FormatDuration(item.MaintenanceSeconds));
            }
        }

        private static void AppendTextWarnings(StringBuilder sb, IEnumerable<string> warnings)
        {
            var rows = (warnings ?? new List<string>()).Where(w => !string.IsNullOrWhiteSpace(w)).Take(20).ToList();
            if (rows.Count == 0)
            {
                return;
            }

            sb.AppendLine();
            AppendTextTitle(sb, "数据注意事项");
            foreach (var warning in rows)
            {
                sb.AppendLine("- " + warning.Trim());
            }
        }

        private static void AppendTextTitle(StringBuilder sb, string title)
        {
            sb.AppendLine(title);
            sb.AppendLine(new string('=', Math.Max(4, (title ?? string.Empty).Length * 2)));
        }

        private static void AppendTextPair(StringBuilder sb, string label, string value)
        {
            sb.AppendLine(label + "：" + value);
        }

        private static string ToPlainText(string markdown)
        {
            if (string.IsNullOrWhiteSpace(markdown))
            {
                return "暂无分析正文。";
            }

            var lines = markdown.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            var sb = new StringBuilder();
            var inFence = false;
            var previousBlank = false;

            foreach (var rawLine in lines)
            {
                var line = rawLine ?? string.Empty;
                var trimmed = line.Trim();

                if (trimmed.StartsWith("```", StringComparison.Ordinal))
                {
                    inFence = !inFence;
                    continue;
                }

                if (!inFence && IsMarkdownTableSeparator(trimmed))
                {
                    continue;
                }

                var text = inFence ? line : FormatPlainMarkdownLine(line);
                if (string.IsNullOrWhiteSpace(text))
                {
                    if (!previousBlank)
                    {
                        sb.AppendLine();
                    }

                    previousBlank = true;
                    continue;
                }

                sb.AppendLine(text.TrimEnd());
                previousBlank = false;
            }

            return sb.ToString().Trim();
        }

        private static string FormatPlainMarkdownLine(string line)
        {
            var text = (line ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(text))
            {
                return string.Empty;
            }

            text = Regex.Replace(text, @"^#{1,6}\s+", string.Empty);
            text = Regex.Replace(text, @"^>\s?", string.Empty);
            text = Regex.Replace(text, @"^\s*[-*+]\s+", "- ");
            text = Regex.Replace(text, @"^\s*(\d+)[\.)]\s+", "$1. ");

            if (text.Contains("|"))
            {
                text = text.Trim('|').Replace("|", "    ");
            }

            text = Regex.Replace(text, @"\[(.+?)\]\((https?://.+?)\)", "$1（$2）");
            text = Regex.Replace(text, @"\*\*(.+?)\*\*", "$1");
            text = Regex.Replace(text, @"__(.+?)__", "$1");
            text = Regex.Replace(text, @"`(.+?)`", "$1");
            text = Regex.Replace(text, @"(?<!\*)\*(?!\*)(.+?)(?<!\*)\*(?!\*)", "$1");
            return text.Trim();
        }

        private static bool IsMarkdownTableSeparator(string text)
        {
            if (string.IsNullOrWhiteSpace(text) || !text.Contains("|"))
            {
                return false;
            }

            var normalized = text.Replace("|", string.Empty).Replace(":", string.Empty).Replace("-", string.Empty).Trim();
            return normalized.Length == 0;
        }

        private static string NormalizeTextNewLines(string text)
        {
            return (text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", Environment.NewLine);
        }

        private static string SafeText(string text)
        {
            return string.IsNullOrWhiteSpace(text) ? "无" : text.Trim();
        }

        private static string FormatDuration(double seconds)
        {
            return MachineStateMarkdownFormatter.FormatDuration(seconds);
        }

        private static string FormatPercent(double value)
        {
            return MachineStateMarkdownFormatter.FormatPercent(value);
        }

        private static string Encode(string text)
        {
            return WebUtility.HtmlEncode(text ?? string.Empty);
        }
    }
}
