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
            var recentTrendChart = BuildRecentTrendChart(snapshot);
            var anomalyChart = BuildRecentAnomalyChart(snapshot);
            var focusObjectChart = BuildFocusObjectChart(snapshot);
            var jumpChart = BuildJumpStructureChart(snapshot);
            var metricChart = BuildMetricVolatilityChart(snapshot);
            var factorChart = BuildKeyFactorEvidenceChart(snapshot);

            var sb = new StringBuilder();
            sb.AppendLine("<!DOCTYPE html>");
            sb.AppendLine("<html lang=\"zh-CN\">");
            sb.AppendLine("<head>");
            sb.AppendLine("<meta charset=\"utf-8\"/>");
            sb.AppendLine("<title>B2B 工艺分析报告</title>");
            sb.AppendLine("<style>");
            sb.AppendLine(@"
*{box-sizing:border-box}
body{margin:0;background:#f5f7fb;color:#172033;font-family:'Segoe UI Variable','Microsoft YaHei UI','Segoe UI','Microsoft YaHei',sans-serif;line-height:1.56}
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
.signal-grid{grid-template-columns:repeat(3,minmax(0,1fr));margin-top:16px}
.signal{background:#fff;border:1px solid #dce4ef;border-radius:12px;padding:16px 18px;border-left:5px solid var(--accent,#2563eb);break-inside:avoid}
.signal-label{color:#64748b;font-size:12px}
.signal-value{margin-top:7px;color:var(--accent,#2563eb);font-size:25px;font-weight:800;line-height:1.15}
.signal-detail{margin-top:7px;color:#334155;font-size:13px}
.section-grid{display:grid;grid-template-columns:1fr 1fr;gap:14px;margin-top:16px}
.sample-grid{display:grid;grid-template-columns:1fr 1fr 1fr;gap:10px;margin-top:12px}
.sample-day{border:1px solid #e5e7eb;border-radius:10px;background:#fbfdff;padding:10px 11px;break-inside:avoid}
.sample-day.recent{background:#eff6ff;border-color:#bfdbfe}
.sample-date{display:flex;justify-content:space-between;gap:8px;color:#0f172a;font-size:13px;font-weight:700}
.sample-tag{color:#2563eb;font-size:11px;font-weight:700}
.sample-bar{height:7px;border-radius:99px;background:#e2e8f0;margin-top:8px;overflow:hidden}
.sample-fill{height:100%;border-radius:99px;background:#2563eb;width:var(--value,0%)}
.sample-meta{margin-top:7px;color:#64748b;font-size:12px}
.risk-grid{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:12px;margin-top:12px}
.risk-card{border:1px solid #e5e7eb;border-radius:10px;background:#fff;padding:12px 13px;border-left:5px solid var(--accent,#dc2626);break-inside:avoid}
.risk-rank{color:var(--accent,#dc2626);font-size:12px;font-weight:800}
.risk-title{margin-top:5px;color:#0f172a;font-size:14px;font-weight:700}
.risk-meta{margin-top:6px;color:#64748b;font-size:12px}
.risk-detail{margin-top:7px;color:#334155;font-size:13px}
.action-grid{grid-template-columns:repeat(3,minmax(0,1fr));margin-top:12px}
.action{border:1px solid #e5e7eb;border-radius:10px;background:#fbfdff;padding:12px 13px;border-top:4px solid var(--accent,#2563eb);break-inside:avoid}
.action-step{display:inline-flex;align-items:center;justify-content:center;width:24px;height:24px;border-radius:99px;background:var(--accent,#2563eb);color:#fff;font-size:12px;font-weight:800}
.action-title{margin-top:7px;color:#0f172a;font-size:14px;font-weight:700}
.action-detail{margin-top:6px;color:#334155;font-size:13px}
.report-summary{display:grid;grid-template-columns:1.2fr .8fr;gap:14px;margin-top:16px}
.summary-main{background:#fff;border:1px solid #dce4ef;border-radius:12px;padding:18px 20px;border-left:5px solid #2563eb}
.summary-side{background:#fff;border:1px solid #dce4ef;border-radius:12px;padding:18px 20px}
.section-title{margin:0 0 10px;color:#0f172a;font-size:20px}
.section-sub{margin:0 0 12px;color:#64748b;font-size:13px}
.summary-title{margin:0;color:#0f172a;font-size:20px}
.summary-text{margin:8px 0 0;color:#334155;font-size:14px}
.summary-points{margin:12px 0 0;padding:0;list-style:none}
.summary-points li{margin:7px 0;padding-left:14px;position:relative;color:#334155;font-size:13px}
.summary-points li:before{content:'';position:absolute;left:0;top:.72em;width:5px;height:5px;border-radius:999px;background:#2563eb}
.charts{grid-template-columns:repeat(2,minmax(0,1fr));margin-top:16px}
.chart-card{break-inside:avoid}
.chart-card.full{grid-column:1/-1}
.chart-head{display:flex;align-items:flex-start;justify-content:space-between;gap:12px;margin-bottom:8px}
.chart-title{margin:0;color:#0f172a;font-size:18px}
.chart-stage{border:1px solid #e5edf6;border-radius:10px;background:#fff;padding:4px;overflow:hidden}
.chart-note{margin-top:10px;color:#334155;font-size:13px}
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
.table{width:100%;border-collapse:collapse;font-size:12px}
.table th{background:#f8fafc;color:#475569;text-align:left;font-weight:700}
.table th,.table td{border-bottom:1px solid #e5e7eb;padding:7px 7px;vertical-align:top}
.table td{color:#334155}
.tag{display:inline-block;border-radius:999px;background:#eef2ff;color:#1d4ed8;padding:2px 7px;font-size:11px}
.markdown h1,.markdown h2,.markdown h3{margin:18px 0 9px;color:#0f172a}
.markdown h1{font-size:24px}.markdown h2{font-size:20px}.markdown h3{font-size:16px}
.markdown p{margin:9px 0;color:#25364b}
.markdown ul,.markdown ol{margin:9px 0 9px 24px;padding:0}
.markdown li{margin:5px 0}
.markdown blockquote{margin:12px 0;padding:11px 14px;border-left:4px solid #60a5fa;background:#eff6ff;color:#1e3a8a;border-radius:8px}
.markdown code{padding:2px 5px;border-radius:4px;background:#eef2ff;color:#1d4ed8;font-family:Consolas,monospace}
.footer{margin-top:16px;text-align:right;color:#64748b;font-size:12px}
@media print{body{background:#fff}.page{max-width:none;padding:0}.hero,.card,.kpi,.summary-main,.summary-side,.signal,.risk-card,.sample-day,.action{box-shadow:none}.card,.kpi,.summary-main,.summary-side,.signal,.risk-card,.sample-day,.action{break-inside:avoid}.charts{gap:12px}.hero{border-radius:0}.report-summary{grid-template-columns:1fr 1fr}}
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

            AppendExecutiveSummary(sb, snapshot);
            AppendBossSignals(sb, snapshot);
            AppendSampleCoverage(sb, recentTrendChart, snapshot);
            AppendRiskFocus(sb, anomalyChart, focusObjectChart, snapshot);
            AppendKeyFactors(sb, snapshot);
            AppendEvidenceChain(sb, jumpChart, metricChart, factorChart, snapshot);
            AppendMetricHighlights(sb, snapshot);
            AppendInsights(sb, snapshot);

            sb.AppendLine("<section class=\"card\">");
            sb.AppendLine("<h2 class=\"section-title\">AI 补充分析</h2>");
            sb.AppendLine("<p class=\"section-sub\">以下为 AI 原始分析正文，前面的图表与证据块已抽取核心结构，正文用于补充解释。</p>");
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

        private static void AppendExecutiveSummary(StringBuilder sb, ProcessAnalysisPdfReportSnapshot snapshot)
        {
            if (snapshot == null)
                return;

            var status = SafeText(snapshot.BossHeadlineText, SafeText(snapshot.RecentStatusText, "本轮工艺判断"));
            var detail = SafeText(snapshot.BossSubHeadlineText, SafeText(snapshot.RecentStatusDetailText, "当前报告基于完整对齐样本、压力曲线与过程指标生成。"));
            var topAnomaly = snapshot.RecentAnomalies?
                .Where(x => x != null && !string.IsNullOrWhiteSpace(x.Issue))
                .FirstOrDefault();

            sb.AppendLine("<section class=\"report-summary\">");
            sb.AppendLine("<article class=\"summary-main\">");
            sb.AppendLine("<h2 class=\"summary-title\">决策摘要</h2>");
            sb.AppendLine("<p class=\"summary-text\"><strong>" + Encode(status) + "</strong>。 " + Encode(detail) + "</p>");
            sb.AppendLine("<ul class=\"summary-points\">");
            if (!string.IsNullOrWhiteSpace(snapshot.RecentConcernRateText) || !string.IsNullOrWhiteSpace(snapshot.PeriodConcernRateText))
            {
                sb.AppendLine("<li>近期关注率 "
                    + Encode(SafeText(snapshot.RecentConcernRateText, "--"))
                    + "，全周期基线 "
                    + Encode(SafeText(snapshot.PeriodConcernRateText, "--"))
                    + "。</li>");
            }
            if (topAnomaly != null)
            {
                sb.AppendLine("<li>首要异常为 "
                    + Encode(topAnomaly.DateText)
                    + " · "
                    + Encode(topAnomaly.Issue)
                    + "，当前值 "
                    + Encode(SafeText(topAnomaly.CurrentValueText, "--"))
                    + "。</li>");
            }
            if ((snapshot.KeyFactors?.Count ?? 0) > 0)
                sb.AppendLine("<li>关键因子关注项 " + Encode((snapshot.KeyFactors.Count).ToString("N0", CultureInfo.InvariantCulture)) + " 个，按证据组数和关注等级在下方展开。</li>");
            if ((snapshot.BossActions?.Count ?? 0) > 0)
                sb.AppendLine("<li>优先关注动作 " + Encode(snapshot.BossActions.Count.ToString("N0", CultureInfo.InvariantCulture)) + " 项，按当前风险和关键因子证据生成。</li>");
            sb.AppendLine("</ul>");
            sb.AppendLine("</article>");

            sb.AppendLine("<article class=\"summary-side\">");
            sb.AppendLine("<h2 class=\"summary-title\">数据口径</h2>");
            sb.AppendLine("<p class=\"summary-text\">"
                + Encode(SafeText(snapshot.ScopeText, "完整样本、压力曲线与过程指标"))
                + "</p>");
            if (!string.IsNullOrWhiteSpace(snapshot.RecentWindowText))
                sb.AppendLine("<p class=\"summary-text\">近期窗口：" + Encode(snapshot.RecentWindowText) + "</p>");
            sb.AppendLine("</article>");
            sb.AppendLine("</section>");
        }

        private static void AppendKpis(StringBuilder sb, ProcessAnalysisPdfReportSnapshot snapshot)
        {
            if (snapshot == null)
                return;

            var kpis = new[]
            {
                new { Label = "有效样本", Value = snapshot.UniqueSnText, Hint = "出站与曲线均完整", Color = "#2563EB" },
                new { Label = "有效生产日", Value = snapshot.ActiveDateText, Hint = "数据覆盖", Color = "#F59E0B" },
                new { Label = "出站记录", Value = snapshot.OutboundRecordText, Hint = "数据源拆解", Color = "#0F766E" },
                new { Label = "曲线文件", Value = snapshot.PressureCurveText, Hint = "数据源拆解", Color = "#14B8A6" },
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

        private static void AppendBossSignals(StringBuilder sb, ProcessAnalysisPdfReportSnapshot snapshot)
        {
            var signals = snapshot?.BossSignals?
                .Where(x => x != null && (!string.IsNullOrWhiteSpace(x.Title) || !string.IsNullOrWhiteSpace(x.Value)))
                .Take(3)
                .ToList();
            if (signals == null || signals.Count == 0)
                return;

            sb.AppendLine("<section class=\"grid signal-grid\">");
            foreach (var signal in signals)
            {
                sb.AppendLine("<article class=\"signal\" style=\"--accent:" + Encode(SafeColor(signal.ColorHex, "#2563EB")) + "\">");
                sb.AppendLine("<div class=\"signal-label\">" + Encode(signal.Title) + "</div>");
                sb.AppendLine("<div class=\"signal-value\">" + Encode(SafeText(signal.Value, "--")) + "</div>");
                if (!string.IsNullOrWhiteSpace(signal.Detail))
                    sb.AppendLine("<div class=\"signal-detail\">" + Encode(signal.Detail) + "</div>");
                sb.AppendLine("</article>");
            }

            sb.AppendLine("</section>");
        }

        private static void AppendSampleCoverage(
            StringBuilder sb,
            ReportChartDefinition recentTrendChart,
            ProcessAnalysisPdfReportSnapshot snapshot)
        {
            if (snapshot == null)
                return;

            var trends = snapshot.RecentTrends?
                .Where(x => x != null && !string.IsNullOrWhiteSpace(x.DateText))
                .ToList() ?? new List<ProcessAnalysisPdfRecentTrendItem>();
            var maxSample = Math.Max(1, trends.Select(x => Math.Max(0, x.SampleCount)).DefaultIfEmpty(0).Max());

            sb.AppendLine("<section class=\"card\">");
            sb.AppendLine("<h2 class=\"section-title\">可信样本</h2>");
            sb.AppendLine("<p class=\"section-sub\">只统计出站记录和压力曲线均可对齐的 SN，用来说明本轮判断的数据基础。</p>");
            AppendKpis(sb, snapshot);

            if (recentTrendChart != null)
            {
                sb.AppendLine("<div class=\"section-grid\">");
                AppendChartArticle(sb, recentTrendChart, 520, 260, BuildRecentTrendNarrative(snapshot));
                sb.AppendLine("<article class=\"chart-card\">");
                sb.AppendLine("<h3 class=\"chart-title\">每日样本</h3>");
                if (trends.Count > 0)
                {
                    sb.AppendLine("<div class=\"sample-grid\">");
                    foreach (var item in trends.Take(9))
                    {
                        var percent = Math.Max(4d, Math.Min(100d, Math.Max(0, item.SampleCount) * 100d / maxSample));
                        sb.AppendLine("<div class=\"sample-day" + (item.IsRecentWindow ? " recent" : string.Empty) + "\">");
                        sb.AppendLine("<div class=\"sample-date\"><span>" + Encode(item.DateText) + "</span><span class=\"sample-tag\">" + Encode(item.IsRecentWindow ? "近期" : "历史") + "</span></div>");
                        sb.AppendLine("<div class=\"sample-bar\"><div class=\"sample-fill\" style=\"--value:" + percent.ToString("0.#", CultureInfo.InvariantCulture) + "%\"></div></div>");
                        sb.AppendLine("<div class=\"sample-meta\">" + Encode(SafeText(item.SampleText, "--")) + " · 关注率 " + Encode(SafeText(item.ConcernRateText, "--")) + "</div>");
                        sb.AppendLine("<div class=\"sample-meta\">关注曲线 " + Encode(item.ConcernCurveCount.ToString("N0", CultureInfo.InvariantCulture)) + " / " + Encode(item.PressureCurveCount.ToString("N0", CultureInfo.InvariantCulture)) + "</div>");
                        sb.AppendLine("</div>");
                    }

                    sb.AppendLine("</div>");
                }
                else
                {
                    sb.AppendLine("<div class=\"insight-box\">暂无有效生产日样本趋势。</div>");
                }

                sb.AppendLine("</article>");
                sb.AppendLine("</div>");
            }
            else if (trends.Count > 0)
            {
                sb.AppendLine("<div class=\"sample-grid\">");
                foreach (var item in trends.Take(9))
                {
                    var percent = Math.Max(4d, Math.Min(100d, Math.Max(0, item.SampleCount) * 100d / maxSample));
                    sb.AppendLine("<div class=\"sample-day" + (item.IsRecentWindow ? " recent" : string.Empty) + "\">");
                    sb.AppendLine("<div class=\"sample-date\"><span>" + Encode(item.DateText) + "</span><span class=\"sample-tag\">" + Encode(item.IsRecentWindow ? "近期" : "历史") + "</span></div>");
                    sb.AppendLine("<div class=\"sample-bar\"><div class=\"sample-fill\" style=\"--value:" + percent.ToString("0.#", CultureInfo.InvariantCulture) + "%\"></div></div>");
                    sb.AppendLine("<div class=\"sample-meta\">" + Encode(SafeText(item.SampleText, "--")) + " · 关注率 " + Encode(SafeText(item.ConcernRateText, "--")) + "</div>");
                    sb.AppendLine("</div>");
                }

                sb.AppendLine("</div>");
            }

            sb.AppendLine("</section>");
        }

        private static void AppendRiskFocus(
            StringBuilder sb,
            ReportChartDefinition anomalyChart,
            ReportChartDefinition focusObjectChart,
            ProcessAnalysisPdfReportSnapshot snapshot)
        {
            var anomalies = snapshot?.RecentAnomalies?
                .Where(x => x != null && !string.IsNullOrWhiteSpace(x.Issue))
                .ToList();
            if (anomalies == null || anomalies.Count == 0)
                return;

            sb.AppendLine("<section class=\"card\">");
            sb.AppendLine("<h2 class=\"section-title\">风险关注</h2>");
            sb.AppendLine("<p class=\"section-sub\">优先展示具体风险项，分布图只用于说明风险来源和关注对象结构。</p>");

            sb.AppendLine("<div class=\"risk-grid\">");
            foreach (var item in anomalies.Take(3).Select((x, index) => new { Item = x, Index = index }))
            {
                sb.AppendLine("<article class=\"risk-card\" style=\"--accent:" + Encode(SafeColor(item.Item.ColorHex, "#DC2626")) + "\">");
                sb.AppendLine("<div class=\"risk-rank\">TOP " + (item.Index + 1).ToString(CultureInfo.InvariantCulture) + " · " + Encode(SafeText(item.Item.Severity, "关注")) + "</div>");
                sb.AppendLine("<div class=\"risk-title\">" + Encode(item.Item.Issue) + "</div>");
                sb.AppendLine("<div class=\"risk-meta\">" + Encode(SafeText(item.Item.DateText, "--")) + " · " + Encode(SafeText(item.Item.Dimension, "--")) + "</div>");
                sb.AppendLine("<div class=\"risk-detail\">" + Encode(BuildRiskFocusExportDetail(item.Item)) + "</div>");
                sb.AppendLine("</article>");
            }

            sb.AppendLine("</div>");

            if (anomalyChart != null || focusObjectChart != null)
            {
                sb.AppendLine("<div class=\"section-grid\">");
                if (anomalyChart != null)
                    AppendChartArticle(sb, anomalyChart, 520, 250, BuildAnomalyNarrative(snapshot));
                if (focusObjectChart != null)
                    AppendChartArticle(sb, focusObjectChart, 520, 250, string.Empty);
                sb.AppendLine("</div>");
            }

            AppendRiskFocusTable(sb, anomalies);
            sb.AppendLine("</section>");
        }

        private static void AppendEvidenceChain(
            StringBuilder sb,
            ReportChartDefinition jumpChart,
            ReportChartDefinition metricChart,
            ReportChartDefinition factorChart,
            ProcessAnalysisPdfReportSnapshot snapshot)
        {
            if (jumpChart == null && metricChart == null && factorChart == null)
                return;

            sb.AppendLine("<section class=\"card\">");
            sb.AppendLine("<h2 class=\"section-title\">证据链</h2>");
            sb.AppendLine("<p class=\"section-sub\">用压力曲线、过程指标和关键因子证据解释前面的判断。</p>");
            sb.AppendLine("<div class=\"section-grid\">");
            if (jumpChart != null)
                AppendChartArticle(sb, jumpChart, 520, 250, FindModuleInsight(snapshot, "压力曲线"));
            if (metricChart != null)
                AppendChartArticle(sb, metricChart, 520, 250, FindModuleInsight(snapshot, "指标波动") ?? FindModuleInsight(snapshot, "关键过程"));
            sb.AppendLine("</div>");
            if (factorChart != null)
            {
                sb.AppendLine("<div class=\"grid charts\">");
                AppendChartArticle(sb, factorChart, 860, 280, BuildKeyFactorNarrative(snapshot));
                sb.AppendLine("</div>");
            }

            sb.AppendLine("</section>");
        }

        private static void AppendChartArticle(
            StringBuilder sb,
            ReportChartDefinition chart,
            int width,
            int height,
            string insight)
        {
            if (chart == null)
                return;

            sb.AppendLine("<article class=\"chart-card\">");
            sb.AppendLine("<div class=\"chart-head\"><div>");
            sb.AppendLine("<h3 class=\"chart-title\">" + Encode(chart.Title) + "</h3>");
            if (!string.IsNullOrWhiteSpace(chart.Subtitle))
                sb.AppendLine("<p class=\"section-sub\">" + Encode(chart.Subtitle) + "</p>");
            sb.AppendLine("</div></div>");
            sb.AppendLine("<div class=\"chart-stage\">");
            sb.AppendLine(ReportSvgChartRenderer.Render(chart, width, height));
            sb.AppendLine("</div>");
            AppendLegend(sb, chart);
            if (!string.IsNullOrWhiteSpace(insight))
                sb.AppendLine("<div class=\"chart-note\">" + Encode(insight) + "</div>");
            sb.AppendLine("</article>");
        }

        private static void AppendRiskFocusTable(StringBuilder sb, IList<ProcessAnalysisPdfRecentAnomalyItem> anomalies)
        {
            var items = anomalies?
                .Where(x => x != null && !string.IsNullOrWhiteSpace(x.Issue))
                .Take(8)
                .ToList();
            if (items == null || items.Count == 0)
                return;

            sb.AppendLine("<table class=\"table\" style=\"margin-top:14px\">");
            sb.AppendLine("<thead><tr><th>日期</th><th>等级</th><th>维度</th><th>风险项</th><th>当前/基线</th><th>样本</th><th>关注对象</th></tr></thead>");
            sb.AppendLine("<tbody>");
            foreach (var item in items)
            {
                sb.AppendLine("<tr>");
                sb.AppendLine("<td>" + Encode(item.DateText) + "</td>");
                sb.AppendLine("<td><span class=\"tag\">" + Encode(SafeText(item.Severity, "--")) + "</span></td>");
                sb.AppendLine("<td>" + Encode(SafeText(item.Dimension, "--")) + "</td>");
                sb.AppendLine("<td>" + Encode(item.Issue) + "</td>");
                sb.AppendLine("<td>" + Encode(string.Join(" / ", new[]
                {
                    SafeText(item.CurrentValueText, string.Empty),
                    string.IsNullOrWhiteSpace(item.BaselineText) ? string.Empty : "基线 " + item.BaselineText
                }.Where(x => !string.IsNullOrWhiteSpace(x)))) + "</td>");
                sb.AppendLine("<td>" + Encode(SafeText(item.SampleText, "--")) + "</td>");
                sb.AppendLine("<td>" + Encode(SafeText(item.FocusObjectText, "--")) + "</td>");
                sb.AppendLine("</tr>");
            }

            sb.AppendLine("</tbody>");
            sb.AppendLine("</table>");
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
            ReportChartDefinition recentTrendChart,
            ReportChartDefinition anomalyChart,
            ReportChartDefinition jumpChart,
            ReportChartDefinition metricChart,
            ReportChartDefinition factorChart,
            ProcessAnalysisPdfReportSnapshot snapshot)
        {
            var charts = new[]
            {
                new { Chart = recentTrendChart, Width = 860, Height = 300, Full = true, Insight = BuildRecentTrendNarrative(snapshot) },
                new { Chart = anomalyChart, Width = 520, Height = 280, Full = false, Insight = BuildAnomalyNarrative(snapshot) },
                new { Chart = jumpChart, Width = 520, Height = 280, Full = false, Insight = FindModuleInsight(snapshot, "压力曲线") },
                new { Chart = metricChart, Width = 860, Height = 320, Full = true, Insight = FindModuleInsight(snapshot, "指标波动") ?? FindModuleInsight(snapshot, "关键过程") },
                new { Chart = factorChart, Width = 860, Height = 300, Full = true, Insight = BuildKeyFactorNarrative(snapshot) }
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
                    sb.AppendLine("<div class=\"chart-note\">" + Encode(item.Insight) + "</div>");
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

        private static void AppendRecentAnomalies(StringBuilder sb, ProcessAnalysisPdfReportSnapshot snapshot)
        {
            var anomalies = snapshot?.RecentAnomalies?
                .Where(x => x != null && !string.IsNullOrWhiteSpace(x.Issue))
                .Take(8)
                .ToList();
            if (anomalies == null || anomalies.Count == 0)
                return;

            sb.AppendLine("<section class=\"card\">");
            sb.AppendLine("<h2 class=\"section-title\">近期异常证据</h2>");
            sb.AppendLine("<p class=\"section-sub\">列出进入报告的主要异常项，和上方异常维度分布、趋势图对应查看。</p>");
            sb.AppendLine("<table class=\"table\">");
            sb.AppendLine("<thead><tr><th>日期</th><th>维度</th><th>异常项</th><th>当前值</th><th>基线</th><th>样本</th><th>关注对象</th></tr></thead>");
            sb.AppendLine("<tbody>");
            foreach (var item in anomalies)
            {
                sb.AppendLine("<tr>");
                sb.AppendLine("<td>" + Encode(item.DateText) + "</td>");
                sb.AppendLine("<td><span class=\"tag\">" + Encode(item.Dimension) + "</span></td>");
                sb.AppendLine("<td>" + Encode(item.Issue) + "</td>");
                sb.AppendLine("<td>" + Encode(SafeText(item.CurrentValueText, "--")) + "</td>");
                sb.AppendLine("<td>" + Encode(SafeText(item.BaselineText, "--")) + "</td>");
                sb.AppendLine("<td>" + Encode(SafeText(item.SampleText, "--")) + "</td>");
                sb.AppendLine("<td>" + Encode(SafeText(item.FocusObjectText, "--")) + "</td>");
                sb.AppendLine("</tr>");
            }

            sb.AppendLine("</tbody>");
            sb.AppendLine("</table>");
            sb.AppendLine("</section>");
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
                .ToList();
            if (factors == null || factors.Count == 0)
                return;

            sb.AppendLine("<section class=\"card\">");
            sb.AppendLine("<h2 class=\"section-title\">AI 关键判断</h2>");
            sb.AppendLine("<p class=\"section-sub\">展示当前数据形成的关注项、证据摘要和命中证据数量。</p>");
            sb.AppendLine("<div class=\"grid factor-grid\">");
            foreach (var factor in factors)
            {
                sb.AppendLine("<article class=\"factor\" style=\"--accent:" + Encode(SafeColor(factor.ColorHex, "#64748B")) + "\">");
                sb.AppendLine("<div class=\"factor-name\">" + Encode(factor.Factor) + "</div>");
                if (!string.IsNullOrWhiteSpace(factor.FocusLevel))
                    sb.AppendLine("<div class=\"factor-meta\">关注等级：" + Encode(factor.FocusLevel) + "</div>");
                if (!string.IsNullOrWhiteSpace(factor.DataSummaryText))
                    sb.AppendLine("<div class=\"factor-meta\">" + Encode(factor.DataSummaryText) + "</div>");
                sb.AppendLine("<div class=\"factor-meta\">证据组数：" + Encode(Math.Max(0, factor.EvidenceCount).ToString("N0", CultureInfo.InvariantCulture)) + "</div>");
                if (!string.IsNullOrWhiteSpace(factor.EvidenceText))
                    sb.AppendLine("<div class=\"factor-evidence\">" + Encode(factor.EvidenceText) + "</div>");
                sb.AppendLine("</article>");
            }

            sb.AppendLine("</div>");
            sb.AppendLine("</section>");
        }

        private static ReportChartDefinition BuildRecentTrendChart(ProcessAnalysisPdfReportSnapshot snapshot)
        {
            var items = snapshot?.RecentTrends?
                .Where(x => x != null && !string.IsNullOrWhiteSpace(x.DateText))
                .ToList();
            if (items == null || items.Count < 2)
                return null;

            var baseline = ParsePercent(snapshot?.PeriodConcernRateText);
            var series = new List<ReportChartSeriesDefinition>
            {
                CreateSeries("近期关注率", "#2563EB", items.Select(x => Math.Max(0d, x.ConcernRateValue)))
            };
            if (baseline.HasValue)
                series.Add(CreateSeries("全周期基线", "#94A3B8", items.Select(_ => baseline.Value)));

            return new ReportChartDefinition
            {
                Title = "近期关注率趋势",
                Subtitle = "按有效生产日展示压力曲线关注率，并与全周期基线对照",
                Kind = ReportChartKind.Line,
                ValueFormat = ReportChartValueFormat.Percent,
                Labels = items.Select(x => ShortLabel(x.DateText, 10)).ToList(),
                EmptyHint = "暂无近期趋势数据",
                Series = series
            };
        }

        private static ReportChartDefinition BuildRecentAnomalyChart(ProcessAnalysisPdfReportSnapshot snapshot)
        {
            var groups = snapshot?.RecentAnomalies?
                .Where(x => x != null && !string.IsNullOrWhiteSpace(x.Dimension))
                .GroupBy(x => x.Dimension, StringComparer.OrdinalIgnoreCase)
                .Select(x => new
                {
                    Dimension = x.Key,
                    Count = x.Count()
                })
                .OrderByDescending(x => x.Count)
                .ThenBy(x => x.Dimension, StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (groups == null || groups.Count == 0)
                return null;

            return new ReportChartDefinition
            {
                Title = "近期异常维度分布",
                Subtitle = "按实际异常项维度统计数量，避免固定写死风险项",
                Kind = ReportChartKind.Bar,
                ValueFormat = ReportChartValueFormat.Number,
                Labels = groups.Select(x => ShortLabel(x.Dimension, 10)).ToList(),
                EmptyHint = "暂无近期异常项",
                Series = new List<ReportChartSeriesDefinition>
                {
                    CreateSeries("异常项", "#DC2626", groups.Select(x => (double)x.Count))
                }
            };
        }

        private static ReportChartDefinition BuildFocusObjectChart(ProcessAnalysisPdfReportSnapshot snapshot)
        {
            var rows = (snapshot?.RecentAnomalies ?? new List<ProcessAnalysisPdfRecentAnomalyItem>())
                .Where(x => x != null)
                .SelectMany(x =>
                {
                    var labels = ExtractFocusObjectLabels(x.FocusObjectText).ToList();
                    if (labels.Count == 0)
                        labels.Add(SafeText(x.Dimension, "未分类"));

                    return labels.Select(label => new
                    {
                        Label = label,
                        Color = SafeColor(x.ColorHex, "#F59E0B")
                    });
                })
                .Where(x => !string.IsNullOrWhiteSpace(x.Label))
                .GroupBy(x => x.Label, StringComparer.OrdinalIgnoreCase)
                .Select(x => new
                {
                    Label = x.Key,
                    Count = x.Count(),
                    Color = x.Select(item => item.Color).FirstOrDefault() ?? "#F59E0B"
                })
                .OrderByDescending(x => x.Count)
                .ThenBy(x => x.Label, StringComparer.OrdinalIgnoreCase)
                .Take(8)
                .ToList();

            if (rows.Count == 0)
                return null;

            return new ReportChartDefinition
            {
                Title = "关注对象分布",
                Subtitle = "按具体风险项中的关注对象聚合，反映复核对象集中度",
                Kind = ReportChartKind.Donut,
                ValueFormat = ReportChartValueFormat.Number,
                CenterText = rows.Sum(x => x.Count).ToString("N0", CultureInfo.InvariantCulture),
                CenterSubtext = "对象证据",
                EmptyHint = "暂无关注对象数据",
                Series = rows
                    .Select(x => CreateSeries(x.Label + " " + x.Count.ToString("N0", CultureInfo.InvariantCulture), x.Color, new[] { (double)x.Count }))
                    .ToList()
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

        private static ReportChartDefinition BuildKeyFactorEvidenceChart(ProcessAnalysisPdfReportSnapshot snapshot)
        {
            var items = snapshot?.KeyFactors?
                .Where(x => x != null && !string.IsNullOrWhiteSpace(x.Factor))
                .ToList();
            if (items == null || items.Count == 0)
                return null;

            return new ReportChartDefinition
            {
                Title = "关键因子证据组数",
                Subtitle = "按关键因子统计本轮实际命中的证据组数，不固定关注项数量",
                Kind = ReportChartKind.Bar,
                ValueFormat = ReportChartValueFormat.Number,
                Labels = items.Select(x => ShortLabel(x.Factor, 12)).ToList(),
                EmptyHint = "暂无关键因子证据",
                Series = new List<ReportChartSeriesDefinition>
                {
                    CreateSeries("证据组数", "#0F766E", items.Select(x => (double)Math.Max(0, x.EvidenceCount)))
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

        private static string BuildRecentTrendNarrative(ProcessAnalysisPdfReportSnapshot snapshot)
        {
            var trends = snapshot?.RecentTrends?.Where(x => x != null).ToList();
            if (trends == null || trends.Count == 0)
                return string.Empty;

            var last = trends.LastOrDefault();
            var max = trends.OrderByDescending(x => x.ConcernRateValue).FirstOrDefault();
            var parts = new List<string>();
            if (last != null)
                parts.Add("最近有效日关注率为 " + SafeText(last.ConcernRateText, "--") + "，样本 " + SafeText(last.SampleText, "--") + "。");
            if (max != null)
                parts.Add("窗口内最高值出现在 " + SafeText(max.DateText, "--") + "，为 " + SafeText(max.ConcernRateText, "--") + "。");
            if (!string.IsNullOrWhiteSpace(snapshot?.PeriodConcernRateText))
                parts.Add("虚线基线为全周期 " + snapshot.PeriodConcernRateText + "。");
            return string.Join(" ", parts);
        }

        private static string BuildAnomalyNarrative(ProcessAnalysisPdfReportSnapshot snapshot)
        {
            var anomalies = snapshot?.RecentAnomalies?.Where(x => x != null).ToList();
            if (anomalies == null || anomalies.Count == 0)
                return string.Empty;

            var topGroup = anomalies
                .GroupBy(x => SafeText(x.Dimension, "未分类"), StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(x => x.Count())
                .FirstOrDefault();
            var top = anomalies.FirstOrDefault();
            var parts = new List<string>
            {
                "近期异常共 " + anomalies.Count.ToString("N0", CultureInfo.InvariantCulture) + " 项。"
            };
            if (topGroup != null)
                parts.Add("最多集中在 " + topGroup.Key + "，共 " + topGroup.Count().ToString("N0", CultureInfo.InvariantCulture) + " 项。");
            if (top != null && !string.IsNullOrWhiteSpace(top.Issue))
                parts.Add("首项异常为 " + SafeText(top.DateText, "--") + " · " + top.Issue + "。");
            return string.Join(" ", parts);
        }

        private static string BuildRiskFocusExportDetail(ProcessAnalysisPdfRecentAnomalyItem anomaly)
        {
            if (anomaly == null)
                return string.Empty;

            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(anomaly.CurrentValueText))
                parts.Add("当前 " + anomaly.CurrentValueText);
            if (!string.IsNullOrWhiteSpace(anomaly.BaselineText))
                parts.Add("基线 " + anomaly.BaselineText);
            if (!string.IsNullOrWhiteSpace(anomaly.SampleText))
                parts.Add("样本 " + anomaly.SampleText);
            if (!string.IsNullOrWhiteSpace(anomaly.FocusObjectText))
                parts.Add("对象 " + anomaly.FocusObjectText);
            if (parts.Count == 0 && !string.IsNullOrWhiteSpace(anomaly.Evidence))
                parts.Add(anomaly.Evidence);

            return string.Join(" / ", parts);
        }

        private static string BuildKeyFactorNarrative(ProcessAnalysisPdfReportSnapshot snapshot)
        {
            var factors = snapshot?.KeyFactors?.Where(x => x != null).ToList();
            if (factors == null || factors.Count == 0)
                return string.Empty;

            var totalEvidence = factors.Sum(x => Math.Max(0, x.EvidenceCount));
            var top = factors.OrderByDescending(x => x.EvidenceCount).FirstOrDefault();
            var parts = new List<string>
            {
                "关键因子关注项 " + factors.Count.ToString("N0", CultureInfo.InvariantCulture) + " 个，合计证据 "
                    + totalEvidence.ToString("N0", CultureInfo.InvariantCulture) + " 组。"
            };
            if (top != null)
                parts.Add("证据最多的是 " + top.Factor + "，命中 " + Math.Max(0, top.EvidenceCount).ToString("N0", CultureInfo.InvariantCulture) + " 组。");
            return string.Join(" ", parts);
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

        private static IEnumerable<string> ExtractFocusObjectLabels(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                yield break;

            var normalized = Regex.Replace(text, @"关注对象[:：]?", string.Empty);
            foreach (var rawPart in Regex.Split(normalized, @"[,，;；/、]+"))
            {
                var part = (rawPart ?? string.Empty).Trim();
                if (string.IsNullOrWhiteSpace(part))
                    continue;

                part = Regex.Replace(part, @"\s*\d+(?:\.\d+)?\s*(条|项|个|组)?", string.Empty).Trim();
                part = Regex.Replace(part, @"\s+", " ").Trim();
                if (!string.IsNullOrWhiteSpace(part) && part.Length <= 24)
                    yield return part;
            }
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

        private static double? ParsePercent(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return null;

            var normalized = Regex.Replace(text, @"[^\d.\-]", string.Empty);
            double value;
            return double.TryParse(normalized, NumberStyles.Any, CultureInfo.InvariantCulture, out value)
                ? (double?)Math.Max(0d, value)
                : null;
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
            RecentTrends = new List<ProcessAnalysisPdfRecentTrendItem>();
            RecentAnomalies = new List<ProcessAnalysisPdfRecentAnomalyItem>();
            JumpItems = new List<ProcessAnalysisPdfJumpItem>();
            MetricItems = new List<ProcessAnalysisPdfMetricItem>();
            Insights = new List<ProcessAnalysisPdfInsightItem>();
            KeyFactors = new List<ProcessAnalysisPdfKeyFactorItem>();
            ModuleInsights = new List<ProcessAnalysisPdfModuleInsightItem>();
            BossSignals = new List<ProcessAnalysisPdfBossSignalItem>();
            BossActions = new List<ProcessAnalysisPdfBossActionItem>();
        }

        public string ScopeText { get; set; }
        public string OutboundRecordText { get; set; }
        public string PressureCurveText { get; set; }
        public string UniqueSnText { get; set; }
        public string ActiveDateText { get; set; }
        public string MetricCountText { get; set; }
        public string RecentStatusText { get; set; }
        public string RecentStatusDetailText { get; set; }
        public string RecentWindowText { get; set; }
        public string RecentConcernRateText { get; set; }
        public string PeriodConcernRateText { get; set; }
        public string BossHeadlineText { get; set; }
        public string BossSubHeadlineText { get; set; }
        public IList<ProcessAnalysisPdfBossSignalItem> BossSignals { get; set; }
        public IList<ProcessAnalysisPdfBossActionItem> BossActions { get; set; }
        public IList<ProcessAnalysisPdfRecentTrendItem> RecentTrends { get; set; }
        public IList<ProcessAnalysisPdfRecentAnomalyItem> RecentAnomalies { get; set; }
        public IList<ProcessAnalysisPdfJumpItem> JumpItems { get; set; }
        public IList<ProcessAnalysisPdfMetricItem> MetricItems { get; set; }
        public IList<ProcessAnalysisPdfInsightItem> Insights { get; set; }
        public IList<ProcessAnalysisPdfKeyFactorItem> KeyFactors { get; set; }
        public IList<ProcessAnalysisPdfModuleInsightItem> ModuleInsights { get; set; }
    }

    public sealed class ProcessAnalysisPdfJumpItem
    {
        public string Name { get; set; }
        public string CountText { get; set; }
        public string PercentText { get; set; }
        public string ColorHex { get; set; }
    }

    public sealed class ProcessAnalysisPdfBossSignalItem
    {
        public string Title { get; set; }
        public string Value { get; set; }
        public string Detail { get; set; }
        public string ColorHex { get; set; }
    }

    public sealed class ProcessAnalysisPdfBossActionItem
    {
        public string StepText { get; set; }
        public string Title { get; set; }
        public string Detail { get; set; }
        public string MetaText { get; set; }
        public string ColorHex { get; set; }
    }

    public sealed class ProcessAnalysisPdfRecentTrendItem
    {
        public string DateText { get; set; }
        public string ConcernRateText { get; set; }
        public double ConcernRateValue { get; set; }
        public double ConcernPercentValue { get; set; }
        public string SampleText { get; set; }
        public int SampleCount { get; set; }
        public int PressureCurveCount { get; set; }
        public int ConcernCurveCount { get; set; }
        public bool IsRecentWindow { get; set; }
        public string ColorHex { get; set; }
    }

    public sealed class ProcessAnalysisPdfRecentAnomalyItem
    {
        public string DateText { get; set; }
        public string Dimension { get; set; }
        public string Issue { get; set; }
        public string Severity { get; set; }
        public string CurrentValueText { get; set; }
        public string BaselineText { get; set; }
        public string SampleText { get; set; }
        public string FocusObjectText { get; set; }
        public string Evidence { get; set; }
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
        public string FocusLevel { get; set; }
        public string DataSummaryText { get; set; }
        public string EvidenceText { get; set; }
        public int EvidenceCount { get; set; }
        public string ColorHex { get; set; }
    }

    public sealed class ProcessAnalysisPdfModuleInsightItem
    {
        public string ModuleName { get; set; }
        public string Text { get; set; }
    }
}
