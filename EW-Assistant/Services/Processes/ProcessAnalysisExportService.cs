using EW_Assistant.Services.Reports;
using System;
using System.Collections.Generic;
using System.Globalization;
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
            string dateRangeText,
            ProcessAnalysisPdfReportSnapshot snapshot = null)
        {
            BrowserPdfExporter.ExportHtmlToPdf(
                RenderHtml(markdown, processName, variantCode, dateRangeText, snapshot),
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
            string dateRangeText,
            ProcessAnalysisPdfReportSnapshot snapshot)
        {
            var dateChart = BuildDateCoverageChart(snapshot);
            var jumpChart = BuildJumpStructureChart(snapshot);
            var metricChart = BuildMetricVolatilityChart(snapshot);

            var sb = new StringBuilder();
            sb.AppendLine("<!DOCTYPE html>");
            sb.AppendLine("<html lang=\"zh-CN\">");
            sb.AppendLine("<head>");
            sb.AppendLine("<meta charset=\"utf-8\"/>");
            sb.AppendLine("<title>B2B 工艺分析报告</title>");
            sb.AppendLine("<style>");
            sb.AppendLine(@"
*{box-sizing:border-box}
body{margin:0;background:#f5f7fb;color:#172033;font-family:'Microsoft YaHei UI','Segoe UI',sans-serif;line-height:1.56}
.page{max-width:1120px;margin:0 auto;padding:28px 28px 40px}
.hero{background:linear-gradient(135deg,#11243f 0%,#2563eb 58%,#14b8a6 100%);color:#fff;border-radius:18px;padding:24px 28px}
.hero h1{margin:0;font-size:29px;letter-spacing:0}
.hero-sub{margin:9px 0 0;color:rgba(255,255,255,.82);font-size:14px}
.meta{display:flex;flex-wrap:wrap;gap:8px;margin-top:14px}
.chip{display:inline-flex;border:1px solid rgba(255,255,255,.24);background:rgba(255,255,255,.13);border-radius:999px;padding:6px 11px;font-size:12px}
.grid{display:grid;gap:14px}
.kpis{grid-template-columns:repeat(auto-fit,minmax(150px,1fr));margin-top:16px}
.kpi{background:#fff;border:1px solid #dce4ef;border-radius:12px;padding:14px 15px;border-top:4px solid var(--accent,#2563eb)}
.kpi-label{color:#64748b;font-size:12px}
.kpi-value{margin-top:7px;color:#0f172a;font-size:25px;font-weight:700;line-height:1.16}
.kpi-hint{margin-top:6px;color:#64748b;font-size:12px}
.card{background:#fff;border:1px solid #dce4ef;border-radius:12px;padding:18px 20px;margin-top:16px}
.section-title{margin:0 0 10px;color:#0f172a;font-size:20px}
.section-sub{margin:0 0 12px;color:#64748b;font-size:13px}
.charts{grid-template-columns:repeat(2,minmax(0,1fr));margin-top:16px}
.chart-card{break-inside:avoid}
.chart-card.full{grid-column:1/-1}
.chart-head{display:flex;align-items:flex-start;justify-content:space-between;gap:12px;margin-bottom:8px}
.chart-title{margin:0;color:#0f172a;font-size:18px}
.chart-stage{border:1px solid #e5edf6;border-radius:10px;background:#fff;padding:4px;overflow:hidden}
.legend{display:flex;flex-wrap:wrap;gap:7px 12px;margin-top:10px}
.legend-item{display:inline-flex;align-items:center;color:#475569;font-size:12px}
.legend-dot{display:inline-block;width:9px;height:9px;border-radius:999px;margin-right:6px}
.insight-box{margin-top:10px;padding:10px 12px;border-radius:10px;background:#f8fafc;border:1px solid #e5e7eb;color:#334155;font-size:13px}
.insight-grid{grid-template-columns:repeat(auto-fit,minmax(230px,1fr));margin-top:8px}
.insight{border-left:4px solid var(--accent,#2563eb);background:#f8fafc;border-radius:10px;padding:11px 12px}
.insight-title{font-weight:700;color:#0f172a;font-size:14px}
.insight-detail{margin-top:5px;color:#475569;font-size:13px}
.factor-grid{grid-template-columns:repeat(auto-fit,minmax(320px,1fr));margin-top:8px}
.factor{border:1px solid #e5e7eb;border-radius:10px;padding:11px 12px;background:#fbfdff;border-left:4px solid var(--accent,#64748b)}
.factor-name{font-weight:700;color:#0f172a;font-size:14px}
.factor-meta{margin-top:5px;color:#64748b;font-size:12px}
.factor-evidence{margin-top:6px;color:#334155;font-size:13px}
.metric-grid{grid-template-columns:repeat(auto-fit,minmax(260px,1fr));margin-top:8px}
.metric-chip{border:1px solid #e5e7eb;border-radius:10px;background:#fbfdff;padding:10px 12px;border-left:4px solid var(--accent,#f59e0b)}
.metric-name{font-weight:700;color:#0f172a;font-size:13px}
.metric-range{margin-top:5px;color:#334155;font-size:13px}
.metric-category{margin-top:4px;color:#64748b;font-size:12px}
.markdown h1,.markdown h2,.markdown h3{margin:18px 0 9px;color:#0f172a}
.markdown h1{font-size:24px}.markdown h2{font-size:20px}.markdown h3{font-size:16px}
.markdown p{margin:9px 0;color:#25364b}
.markdown ul,.markdown ol{margin:9px 0 9px 24px;padding:0}
.markdown li{margin:5px 0}
.markdown blockquote{margin:12px 0;padding:11px 14px;border-left:4px solid #60a5fa;background:#eff6ff;color:#1e3a8a;border-radius:8px}
.markdown code{padding:2px 5px;border-radius:4px;background:#eef2ff;color:#1d4ed8;font-family:Consolas,monospace}
.footer{margin-top:16px;text-align:right;color:#64748b;font-size:12px}
@media print{body{background:#fff}.page{max-width:none;padding:0}.hero,.card,.kpi{box-shadow:none}.card,.kpi{break-inside:avoid}.charts{gap:12px}.hero{border-radius:0}}
");
            sb.AppendLine("</style>");
            sb.AppendLine("</head>");
            sb.AppendLine("<body>");
            sb.AppendLine("<div class=\"page\">");
            sb.AppendLine("<section class=\"hero\">");
            sb.AppendLine("<h1>B2B 工艺分析报告</h1>");
            sb.AppendLine("<p class=\"hero-sub\">" + Encode(SafeText(snapshot?.ScopeText, "核心样本、压力曲线与过程指标汇总")) + "</p>");
            sb.AppendLine("<div class=\"meta\">");
            sb.AppendLine("<span class=\"chip\">工艺：" + Encode(SafeText(processName, "B2B")) + "</span>");
            sb.AppendLine("<span class=\"chip\">类型：" + Encode(SafeText(variantCode, "未选择")) + "</span>");
            sb.AppendLine("<span class=\"chip\">日期范围：" + Encode(SafeText(dateRangeText, "未选择")) + "</span>");
            sb.AppendLine("</div>");
            sb.AppendLine("</section>");

            AppendKpis(sb, snapshot);
            AppendCharts(sb, dateChart, jumpChart, metricChart, snapshot);
            AppendMetricHighlights(sb, snapshot);
            AppendInsights(sb, snapshot);
            AppendKeyFactors(sb, snapshot);

            sb.AppendLine("<section class=\"card\">");
            sb.AppendLine("<h2 class=\"section-title\">AI 分析正文</h2>");
            sb.AppendLine("<div class=\"markdown\">");
            sb.AppendLine(SimpleMarkdownHtmlConverter.Convert(markdown));
            sb.AppendLine("</div>");
            sb.AppendLine("</section>");
            sb.AppendLine("<div class=\"footer\">生成时间：" + Encode(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")) + "</div>");
            sb.AppendLine("</div>");
            sb.AppendLine("</body>");
            sb.AppendLine("</html>");
            return sb.ToString();
        }

        private static void AppendKpis(StringBuilder sb, ProcessAnalysisPdfReportSnapshot snapshot)
        {
            if (snapshot == null)
                return;

            var kpis = new[]
            {
                new { Label = "对齐 SN", Value = snapshot.UniqueSnText, Hint = "进入核心统计", Color = "#2563EB" },
                new { Label = "出站记录", Value = snapshot.OutboundRecordText, Hint = "有效出站样本", Color = "#0F766E" },
                new { Label = "压力曲线", Value = snapshot.PressureCurveText, Hint = "有效曲线样本", Color = "#14B8A6" },
                new { Label = "有效日期", Value = snapshot.ActiveDateText, Hint = "数据覆盖", Color = "#F59E0B" },
                new { Label = "过程指标", Value = snapshot.MetricCountText, Hint = "可分析字段", Color = "#64748B" }
            }.Where(x => !string.IsNullOrWhiteSpace(x.Value) && !string.Equals(x.Value.Trim(), "--", StringComparison.Ordinal)).ToList();

            if (kpis.Count == 0)
                return;

            sb.AppendLine("<section class=\"grid kpis\">");
            foreach (var kpi in kpis)
            {
                sb.AppendLine("<article class=\"kpi\" style=\"--accent:" + Encode(kpi.Color) + "\">");
                sb.AppendLine("<div class=\"kpi-label\">" + Encode(kpi.Label) + "</div>");
                sb.AppendLine("<div class=\"kpi-value\">" + Encode(kpi.Value) + "</div>");
                sb.AppendLine("<div class=\"kpi-hint\">" + Encode(kpi.Hint) + "</div>");
                sb.AppendLine("</article>");
            }

            sb.AppendLine("</section>");
        }

        private static void AppendMetricHighlights(StringBuilder sb, ProcessAnalysisPdfReportSnapshot snapshot)
        {
            var metrics = snapshot?.MetricItems?
                .Where(x => x != null
                    && !string.IsNullOrWhiteSpace(x.Metric)
                    && !string.IsNullOrWhiteSpace(x.RangeText)
                    && !string.Equals(x.RangeText.Trim(), "暂无可展示统计", StringComparison.Ordinal))
                .Take(6)
                .ToList();
            if (metrics == null || metrics.Count == 0)
                return;

            sb.AppendLine("<section class=\"card\">");
            sb.AppendLine("<h2 class=\"section-title\">指标读数</h2>");
            sb.AppendLine("<p class=\"section-sub\">展示进入核心统计样本的多数样本范围，便于和上方波动图对应查看。</p>");
            sb.AppendLine("<div class=\"grid metric-grid\">");
            foreach (var metric in metrics)
            {
                sb.AppendLine("<article class=\"metric-chip\" style=\"--accent:" + Encode(SafeColor(metric.ColorHex, "#F59E0B")) + "\">");
                sb.AppendLine("<div class=\"metric-name\">" + Encode(metric.Metric) + "</div>");
                sb.AppendLine("<div class=\"metric-range\">" + Encode(metric.RangeText) + "</div>");
                if (!string.IsNullOrWhiteSpace(metric.Category) || !string.IsNullOrWhiteSpace(metric.MedianText))
                    sb.AppendLine("<div class=\"metric-category\">" + Encode(string.Join(" · ", new[] { metric.Category, metric.MedianText }.Where(x => !string.IsNullOrWhiteSpace(x)))) + "</div>");
                sb.AppendLine("</article>");
            }

            sb.AppendLine("</div>");
            sb.AppendLine("</section>");
        }

        private static void AppendCharts(
            StringBuilder sb,
            ReportChartDefinition dateChart,
            ReportChartDefinition jumpChart,
            ReportChartDefinition metricChart,
            ProcessAnalysisPdfReportSnapshot snapshot)
        {
            var charts = new[]
            {
                new { Chart = dateChart, Width = 520, Height = 300, Full = false, Insight = FindModuleInsight(snapshot, "日期覆盖") },
                new { Chart = jumpChart, Width = 520, Height = 300, Full = false, Insight = FindModuleInsight(snapshot, "压力曲线") },
                new { Chart = metricChart, Width = 860, Height = 320, Full = true, Insight = FindModuleInsight(snapshot, "指标波动") ?? FindModuleInsight(snapshot, "关键过程") }
            }.Where(x => x.Chart != null).ToList();

            if (charts.Count == 0)
                return;

            sb.AppendLine("<section class=\"grid charts\">");
            foreach (var item in charts)
            {
                sb.AppendLine("<article class=\"card chart-card" + (item.Full ? " full" : string.Empty) + "\">");
                sb.AppendLine("<div class=\"chart-head\">");
                sb.AppendLine("<div>");
                sb.AppendLine("<h2 class=\"chart-title\">" + Encode(item.Chart.Title) + "</h2>");
                if (!string.IsNullOrWhiteSpace(item.Chart.Subtitle))
                    sb.AppendLine("<p class=\"section-sub\">" + Encode(item.Chart.Subtitle) + "</p>");
                sb.AppendLine("</div>");
                sb.AppendLine("</div>");
                sb.AppendLine("<div class=\"chart-stage\">");
                sb.AppendLine(ReportSvgChartRenderer.Render(item.Chart, item.Width, item.Height));
                sb.AppendLine("</div>");
                AppendLegend(sb, item.Chart);
                if (!string.IsNullOrWhiteSpace(item.Insight))
                    sb.AppendLine("<div class=\"insight-box\">" + Encode(item.Insight) + "</div>");
                sb.AppendLine("</article>");
            }

            sb.AppendLine("</section>");
        }

        private static void AppendLegend(StringBuilder sb, ReportChartDefinition chart)
        {
            if (chart?.Series == null || chart.Series.Count == 0)
                return;

            sb.AppendLine("<div class=\"legend\">");
            foreach (var series in chart.Series.Where(x => !string.IsNullOrWhiteSpace(x?.Name)))
            {
                sb.AppendLine(
                    "<span class=\"legend-item\"><span class=\"legend-dot\" style=\"background:" +
                    Encode(series.ColorHex ?? "#94A3B8") +
                    "\"></span>" +
                    Encode(series.Name) +
                    "</span>");
            }

            sb.AppendLine("</div>");
        }

        private static void AppendInsights(StringBuilder sb, ProcessAnalysisPdfReportSnapshot snapshot)
        {
            var insights = snapshot?.Insights?
                .Where(x => x != null && (!string.IsNullOrWhiteSpace(x.Title) || !string.IsNullOrWhiteSpace(x.Detail)))
                .Take(3)
                .ToList();
            if (insights == null || insights.Count == 0)
                return;

            sb.AppendLine("<section class=\"card\">");
            sb.AppendLine("<h2 class=\"section-title\">关键结论</h2>");
            sb.AppendLine("<div class=\"grid insight-grid\">");
            foreach (var item in insights)
            {
                sb.AppendLine("<article class=\"insight\" style=\"--accent:" + Encode(SafeColor(item.ColorHex, "#2563EB")) + "\">");
                sb.AppendLine("<div class=\"insight-title\">" + Encode(item.Title) + "</div>");
                sb.AppendLine("<div class=\"insight-detail\">" + Encode(item.Detail) + "</div>");
                sb.AppendLine("</article>");
            }

            sb.AppendLine("</div>");
            sb.AppendLine("</section>");
        }

        private static void AppendKeyFactors(StringBuilder sb, ProcessAnalysisPdfReportSnapshot snapshot)
        {
            var factors = snapshot?.KeyFactors?
                .Where(x => x != null && !string.IsNullOrWhiteSpace(x.Factor))
                .Take(6)
                .ToList();
            if (factors == null || factors.Count == 0)
                return;

            sb.AppendLine("<section class=\"card\">");
            sb.AppendLine("<h2 class=\"section-title\">关键影响因素</h2>");
            sb.AppendLine("<p class=\"section-sub\">仅列出当前数据已命中的因素，未命中的工艺库项不写入本报告。</p>");
            sb.AppendLine("<div class=\"grid factor-grid\">");
            foreach (var factor in factors)
            {
                sb.AppendLine("<article class=\"factor\" style=\"--accent:" + Encode(SafeColor(factor.ColorHex, "#64748B")) + "\">");
                sb.AppendLine("<div class=\"factor-name\">" + Encode(factor.Factor) + "</div>");
                if (!string.IsNullOrWhiteSpace(factor.DataSummaryText))
                    sb.AppendLine("<div class=\"factor-meta\">" + Encode(factor.DataSummaryText) + "</div>");
                if (!string.IsNullOrWhiteSpace(factor.EvidenceText))
                    sb.AppendLine("<div class=\"factor-evidence\">" + Encode(factor.EvidenceText) + "</div>");
                sb.AppendLine("</article>");
            }

            sb.AppendLine("</div>");
            sb.AppendLine("</section>");
        }

        private static ReportChartDefinition BuildDateCoverageChart(ProcessAnalysisPdfReportSnapshot snapshot)
        {
            var items = snapshot?.DateCoverageItems?
                .Where(x => x != null && !string.IsNullOrWhiteSpace(x.DateText) && !string.Equals(x.DateText, "暂无数据", StringComparison.Ordinal))
                .ToList();
            if (items == null || items.Count == 0)
                return null;

            return new ReportChartDefinition
            {
                Title = "日期覆盖趋势",
                Subtitle = "最近有效日期内出站记录与压力曲线数量",
                Kind = ReportChartKind.StackedBar,
                ValueFormat = ReportChartValueFormat.Number,
                Labels = items.Select(x => x.DateText).ToList(),
                EmptyHint = "暂无日期覆盖数据",
                Series = new List<ReportChartSeriesDefinition>
                {
                    CreateSeries("出站记录", "#2563EB", items.Select(x => ParseCount(x.OutboundText))),
                    CreateSeries("压力曲线", "#14B8A6", items.Select(x => ParseCount(x.PressureText)))
                }
            };
        }

        private static ReportChartDefinition BuildJumpStructureChart(ProcessAnalysisPdfReportSnapshot snapshot)
        {
            var items = snapshot?.JumpItems?
                .Where(x => x != null && !string.IsNullOrWhiteSpace(x.Name))
                .ToList();
            if (items == null || items.Count == 0)
                return null;

            var total = items.Sum(x => ParseCount(x.CountText));
            return new ReportChartDefinition
            {
                Title = "压力曲线跳变结构",
                Subtitle = "曲线形态识别结果，不等同产品 OKNG 或质量不良率",
                Kind = ReportChartKind.Donut,
                ValueFormat = ReportChartValueFormat.Number,
                CenterText = total > 0 ? total.ToString("N0", CultureInfo.InvariantCulture) : string.Empty,
                CenterSubtext = "曲线样本",
                EmptyHint = "暂无跳变结构数据",
                Series = items
                    .Select(x => CreateSeries(
                        string.IsNullOrWhiteSpace(x.PercentText) ? x.Name : x.Name + " " + x.PercentText,
                        SafeColor(x.ColorHex, "#94A3B8"),
                        new[] { ParseCount(x.CountText) }))
                    .ToList()
            };
        }

        private static ReportChartDefinition BuildMetricVolatilityChart(ProcessAnalysisPdfReportSnapshot snapshot)
        {
            var items = snapshot?.MetricItems?
                .Where(x => x != null && !string.IsNullOrWhiteSpace(x.Metric))
                .Take(6)
                .ToList();
            if (items == null || items.Count == 0)
                return null;

            return new ReportChartDefinition
            {
                Title = "关键过程指标波动",
                Subtitle = "条形长度为当前样本内的相对波动强度，不代表管控上下限",
                Kind = ReportChartKind.Bar,
                ValueFormat = ReportChartValueFormat.Percent,
                Labels = items.Select(x => ShortLabel(x.Metric, 12)).ToList(),
                EmptyHint = "暂无指标波动数据",
                Series = new List<ReportChartSeriesDefinition>
                {
                    CreateSeries("相对波动", "#F59E0B", items.Select(x => Math.Max(0d, x.PercentValue)))
                }
            };
        }

        private static ReportChartSeriesDefinition CreateSeries(string name, string colorHex, IEnumerable<double> values)
        {
            return new ReportChartSeriesDefinition
            {
                Name = name ?? string.Empty,
                ColorHex = SafeColor(colorHex, "#94A3B8"),
                Values = (values ?? Enumerable.Empty<double>()).ToList()
            };
        }

        private static string FindModuleInsight(ProcessAnalysisPdfReportSnapshot snapshot, string moduleNamePart)
        {
            return snapshot?.ModuleInsights?
                .Where(x => x != null && !string.IsNullOrWhiteSpace(x.Text))
                .Where(x => string.IsNullOrWhiteSpace(moduleNamePart)
                    || (!string.IsNullOrWhiteSpace(x.ModuleName) && x.ModuleName.IndexOf(moduleNamePart, StringComparison.OrdinalIgnoreCase) >= 0))
                .Select(x => x.Text.Trim())
                .FirstOrDefault();
        }

        private static double ParseCount(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return 0d;

            var normalized = Regex.Replace(text, @"[^\d.\-]", string.Empty);
            double value;
            return double.TryParse(normalized, NumberStyles.Any, CultureInfo.InvariantCulture, out value)
                ? Math.Max(0d, value)
                : 0d;
        }

        private static string ShortLabel(string text, int maxLength)
        {
            if (string.IsNullOrWhiteSpace(text))
                return string.Empty;

            var trimmed = text.Trim();
            return trimmed.Length <= maxLength ? trimmed : trimmed.Substring(0, maxLength - 1) + "…";
        }

        private static string SafeColor(string colorHex, string fallback)
        {
            if (Regex.IsMatch(colorHex ?? string.Empty, @"^#[0-9A-Fa-f]{6}$"))
                return colorHex;

            return fallback;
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

    public sealed class ProcessAnalysisPdfReportSnapshot
    {
        public ProcessAnalysisPdfReportSnapshot()
        {
            DateCoverageItems = new List<ProcessAnalysisPdfDateCoverageItem>();
            JumpItems = new List<ProcessAnalysisPdfJumpItem>();
            MetricItems = new List<ProcessAnalysisPdfMetricItem>();
            Insights = new List<ProcessAnalysisPdfInsightItem>();
            KeyFactors = new List<ProcessAnalysisPdfKeyFactorItem>();
            ModuleInsights = new List<ProcessAnalysisPdfModuleInsightItem>();
        }

        public string ScopeText { get; set; }
        public string OutboundRecordText { get; set; }
        public string PressureCurveText { get; set; }
        public string UniqueSnText { get; set; }
        public string ActiveDateText { get; set; }
        public string MetricCountText { get; set; }
        public IList<ProcessAnalysisPdfDateCoverageItem> DateCoverageItems { get; set; }
        public IList<ProcessAnalysisPdfJumpItem> JumpItems { get; set; }
        public IList<ProcessAnalysisPdfMetricItem> MetricItems { get; set; }
        public IList<ProcessAnalysisPdfInsightItem> Insights { get; set; }
        public IList<ProcessAnalysisPdfKeyFactorItem> KeyFactors { get; set; }
        public IList<ProcessAnalysisPdfModuleInsightItem> ModuleInsights { get; set; }
    }

    public sealed class ProcessAnalysisPdfDateCoverageItem
    {
        public string DateText { get; set; }
        public string OutboundText { get; set; }
        public string PressureText { get; set; }
    }

    public sealed class ProcessAnalysisPdfJumpItem
    {
        public string Name { get; set; }
        public string CountText { get; set; }
        public string PercentText { get; set; }
        public string ColorHex { get; set; }
    }

    public sealed class ProcessAnalysisPdfMetricItem
    {
        public string Category { get; set; }
        public string Metric { get; set; }
        public string MedianText { get; set; }
        public string RangeText { get; set; }
        public double PercentValue { get; set; }
        public string ColorHex { get; set; }
    }

    public sealed class ProcessAnalysisPdfInsightItem
    {
        public string Title { get; set; }
        public string Detail { get; set; }
        public string ColorHex { get; set; }
    }

    public sealed class ProcessAnalysisPdfKeyFactorItem
    {
        public string Factor { get; set; }
        public string DataSummaryText { get; set; }
        public string EvidenceText { get; set; }
        public string ColorHex { get; set; }
    }

    public sealed class ProcessAnalysisPdfModuleInsightItem
    {
        public string ModuleName { get; set; }
        public string Text { get; set; }
    }
}
