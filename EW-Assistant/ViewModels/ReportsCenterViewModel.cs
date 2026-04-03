using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Data;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using EW_Assistant.Domain.Reports;
using EW_Assistant.Services.Reports;

namespace EW_Assistant.ViewModels
{
    public enum ReportRegenerateOutcome
    {
        Generated,
        Skipped,
        Failed
    }

    /// <summary>
    /// 报表中心视图模型，负责绑定本地报表索引与结构化图文预览。
    /// </summary>
    public class ReportsCenterViewModel : ViewModelBase
    {
        private readonly ReportStorageService _storage;
        private readonly ReportGeneratorService _generator;
        private readonly StructuredReportPreviewBuilder _previewBuilder;
        private readonly ReportExportService _exporter;
        private ReportType _currentReportType;
        private string _previewMarkdown;
        private ReportInfo _selectedReport;
        private bool _isBusy;
        private CancellationTokenSource _cts;
        private ReportChartDefinition _primaryChart;
        private ReportChartDefinition _secondaryChart;
        private ReportChartDefinition _tertiaryChart;
        private string _detailTitle;
        private DataView _detailTableView;

        public ObservableCollection<ReportInfo> Reports { get; private set; }
        public ObservableCollection<ReportPreviewKpi> PreviewKpis { get; private set; }
        public ObservableCollection<string> PreviewNotes { get; private set; }
        public ObservableCollection<string> PreviewSummaryPoints { get; private set; }

        /// <summary>当前选中的报表类型。</summary>
        public ReportType CurrentReportType
        {
            get { return _currentReportType; }
            set { SetProperty(ref _currentReportType, value); }
        }

        /// <summary>当前选中的报表项。</summary>
        public ReportInfo SelectedReport
        {
            get { return _selectedReport; }
            set
            {
                if (SetProperty(ref _selectedReport, value))
                {
                    LoadSelectedReportContent(value);
                }
            }
        }

        /// <summary>AI 分析正文 Markdown。</summary>
        public string PreviewMarkdown
        {
            get { return _previewMarkdown; }
            set { SetProperty(ref _previewMarkdown, value); }
        }

        /// <summary>生成或切换时的忙碌状态。</summary>
        public bool IsBusy
        {
            get { return _isBusy; }
            set { SetProperty(ref _isBusy, value); }
        }

        public ReportChartDefinition PrimaryChart
        {
            get { return _primaryChart; }
            set
            {
                if (SetProperty(ref _primaryChart, value))
                {
                    OnPropertyChanged(nameof(HasPrimaryChart));
                }
            }
        }

        public ReportChartDefinition SecondaryChart
        {
            get { return _secondaryChart; }
            set
            {
                if (SetProperty(ref _secondaryChart, value))
                {
                    OnPropertyChanged(nameof(HasSecondaryChart));
                }
            }
        }

        public ReportChartDefinition TertiaryChart
        {
            get { return _tertiaryChart; }
            set
            {
                if (SetProperty(ref _tertiaryChart, value))
                {
                    OnPropertyChanged(nameof(HasTertiaryChart));
                }
            }
        }

        public string DetailTitle
        {
            get { return _detailTitle; }
            set { SetProperty(ref _detailTitle, value); }
        }

        public DataView DetailTableView
        {
            get { return _detailTableView; }
            set
            {
                if (SetProperty(ref _detailTableView, value))
                {
                    OnPropertyChanged(nameof(HasDetailTable));
                }
            }
        }

        public bool HasPrimaryChart
        {
            get { return PrimaryChart != null; }
        }

        public bool HasSecondaryChart
        {
            get { return SecondaryChart != null; }
        }

        public bool HasTertiaryChart
        {
            get { return TertiaryChart != null; }
        }

        public bool HasDetailTable
        {
            get { return DetailTableView != null && DetailTableView.Count > 0; }
        }

        public bool HasPreviewNotes
        {
            get { return PreviewNotes != null && PreviewNotes.Count > 0; }
        }

        public bool HasPreviewSummaryPoints
        {
            get { return PreviewSummaryPoints != null && PreviewSummaryPoints.Count > 0; }
        }

        public ReportsCenterViewModel()
        {
            _storage = new ReportStorageService();
            _generator = new ReportGeneratorService(_storage, new LlmWorkflowClient());
            _previewBuilder = new StructuredReportPreviewBuilder(_storage);
            _exporter = new ReportExportService(_storage, _previewBuilder);
            Reports = new ObservableCollection<ReportInfo>();
            PreviewKpis = new ObservableCollection<ReportPreviewKpi>();
            PreviewNotes = new ObservableCollection<string>();
            PreviewSummaryPoints = new ObservableCollection<string>();
            DetailTitle = "明细数据";
            SwitchReportType(ReportType.DailyProd);
        }

        /// <summary>
        /// 切换报表类型并重新生成索引列表。
        /// </summary>
        public void SwitchReportType(ReportType type)
        {
            CurrentReportType = type;
            LoadReports(type);
        }

        /// <summary>人工触发：按当前选中项重新生成。</summary>
        public async Task<ReportRegenerateOutcome> RegenerateAsync(ReportInfo info)
        {
            if (info == null) return ReportRegenerateOutcome.Failed;
            if (IsBusy) return ReportRegenerateOutcome.Failed;

            IsBusy = true;
            using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(3));
            try
            {
                ReportInfo generated = null;
                if (info.Type == ReportType.DailyProd || info.Type == ReportType.DailyAlarm)
                {
                    var date = info.Date ?? DateTime.Today;
                    if (info.Type == ReportType.DailyProd)
                        generated = await _generator.GenerateDailyProdAsync(date, cts.Token, true);
                    else
                        generated = await _generator.GenerateDailyAlarmAsync(date, cts.Token, true);
                }
                else if (info.Type == ReportType.WeeklyProd || info.Type == ReportType.WeeklyAlarm)
                {
                    var end = info.EndDate ?? DateTime.Today;
                    generated = info.Type == ReportType.WeeklyProd
                        ? await _generator.GenerateWeeklyProdAsync(end, cts.Token, true)
                        : await _generator.GenerateWeeklyAlarmAsync(end, cts.Token, true);
                }

                LoadReports(info.Type);
                if (generated != null)
                {
                    var target = FindMatchingReport(generated);
                    if (target != null)
                    {
                        SelectedReport = target;
                    }

                    return ReportRegenerateOutcome.Generated;
                }

                return ReportRegenerateOutcome.Skipped;
            }
            catch (OperationCanceledException)
            {
                ResetPreview("重生成超时或已取消。");
                return ReportRegenerateOutcome.Failed;
            }
            catch (ReportGenerationException ex)
            {
                ResetPreview(ex.Message);
                return ReportRegenerateOutcome.Failed;
            }
            catch (Exception ex)
            {
                ResetPreview("重生成报表失败：" + ex.Message);
                return ReportRegenerateOutcome.Failed;
            }
            finally
            {
                IsBusy = false;
            }
        }

        /// <summary>
        /// 触发生成报表并刷新列表。
        /// </summary>
        public async Task GenerateReportAsync(ReportType type)
        {
            if (IsBusy)
            {
                if (type != CurrentReportType)
                {
                    SwitchReportType(type);
                }
                return;
            }

            var cts = new CancellationTokenSource();
            _cts = cts;
            IsBusy = true;
            CurrentReportType = type;

            ReportInfo generated = null;
            var today = DateTime.Today;
            var prevWeekStart = GetPreviousWeekStart(today);
            var prevWeekEnd = prevWeekStart.AddDays(6);

            try
            {
                var needGenerate = true;
                if (type == ReportType.DailyProd)
                {
                    needGenerate = !_storage.DailyReportExists(type, today);
                    if (needGenerate)
                        generated = await _generator.GenerateDailyProdAsync(today, cts.Token);
                }
                else if (type == ReportType.DailyAlarm)
                {
                    needGenerate = !_storage.DailyReportExists(type, today);
                    if (needGenerate)
                        generated = await _generator.GenerateDailyAlarmAsync(today, cts.Token);
                }
                else if (type == ReportType.WeeklyProd)
                {
                    needGenerate = !_storage.WeeklyReportExists(type, prevWeekEnd);
                    if (needGenerate)
                        generated = await _generator.GenerateWeeklyProdAsync(prevWeekEnd, cts.Token);
                }
                else if (type == ReportType.WeeklyAlarm)
                {
                    needGenerate = !_storage.WeeklyReportExists(type, prevWeekEnd);
                    if (needGenerate)
                        generated = await _generator.GenerateWeeklyAlarmAsync(prevWeekEnd, cts.Token);
                }

                LoadReports(type);
                if (generated != null)
                {
                    var target = FindMatchingReport(generated);
                    if (target != null)
                    {
                        SelectedReport = target;
                    }
                }
                else if (!needGenerate && Reports.Count > 0)
                {
                    SelectedReport = Reports[0];
                }
            }
            catch (OperationCanceledException)
            {
                ResetPreview("生成已取消。");
            }
            catch (ReportGenerationException ex)
            {
                ResetPreview(ex.Message);
            }
            catch (Exception ex)
            {
                ResetPreview("生成报表失败：" + ex.Message);
            }
            finally
            {
                if (_cts == cts)
                {
                    _cts = null;
                    try { cts.Dispose(); } catch { }
                }
                IsBusy = false;
            }
        }

        private void LoadReports(ReportType type)
        {
            IList<ReportInfo> reports = null;
            Reports.Clear();
            SelectedReport = null;
            ResetPreview("正在加载报表列表，请稍候...");

            try
            {
                reports = _storage.GetReportsByType(type);
            }
            catch (Exception ex)
            {
                ResetPreview("扫描报表目录时出错：" + ex.Message);
                return;
            }

            if (reports != null)
            {
                foreach (var r in reports)
                {
                    Reports.Add(r);
                }
            }

            if (Reports.Count > 0)
            {
                SelectedReport = Reports[0];
            }
            else
            {
                SelectedReport = null;
                ResetPreview("当前类型暂无报表文件。");
            }
        }

        private void LoadSelectedReportContent(ReportInfo info)
        {
            if (info == null)
            {
                ResetPreview("请选择左侧报表以查看图文预览。");
                return;
            }

            try
            {
                var preview = _previewBuilder.Build(info);
                ApplyPreview(preview);
            }
            catch (Exception ex)
            {
                ResetPreview("读取报表失败：" + ex.Message, info.Title);
            }
        }

        private void ApplyPreview(StructuredReportPreview preview)
        {
            PreviewKpis.Clear();
            PreviewNotes.Clear();
            PreviewSummaryPoints.Clear();

            if (preview != null && preview.Kpis != null)
            {
                foreach (var item in preview.Kpis)
                {
                    PreviewKpis.Add(item);
                }
            }

            if (preview != null && preview.Notes != null)
            {
                foreach (var note in preview.Notes.Where(x => !string.IsNullOrWhiteSpace(x)))
                {
                    PreviewNotes.Add(note);
                }
            }

            foreach (var point in BuildSummaryPoints(preview))
            {
                PreviewSummaryPoints.Add(point);
            }

            PreviewMarkdown = !string.IsNullOrWhiteSpace(preview?.AnalysisMarkdown)
                ? preview.AnalysisMarkdown
                : BuildPlaceholderMarkdown("当前报表暂无 AI 分析正文。");
            PrimaryChart = preview?.PrimaryChart;
            SecondaryChart = preview?.SecondaryChart;
            TertiaryChart = preview?.TertiaryChart;
            DetailTitle = !string.IsNullOrWhiteSpace(preview?.DetailTitle) ? preview.DetailTitle : "明细数据";
            DetailTableView = preview?.DetailTable != null ? preview.DetailTable.DefaultView : null;

            OnPropertyChanged(nameof(HasPreviewNotes));
            OnPropertyChanged(nameof(HasPreviewSummaryPoints));
        }

        private void ResetPreview(string message, string title = null)
        {
            PreviewKpis.Clear();
            PreviewNotes.Clear();
            PreviewSummaryPoints.Clear();
            PreviewSummaryPoints.Add(string.IsNullOrWhiteSpace(message) ? "暂无摘要内容。" : message);
            PreviewMarkdown = BuildPlaceholderMarkdown(message, title);
            PrimaryChart = null;
            SecondaryChart = null;
            TertiaryChart = null;
            DetailTitle = "明细数据";
            DetailTableView = null;
            OnPropertyChanged(nameof(HasPreviewNotes));
            OnPropertyChanged(nameof(HasPreviewSummaryPoints));
        }

        private string BuildPlaceholderMarkdown(string message, string title = null)
        {
            var typeName = GetCurrentTypeDisplayName();
            var sb = new StringBuilder();
            if (!string.IsNullOrWhiteSpace(title))
            {
                sb.AppendLine("### " + title);
                sb.AppendLine();
            }
            sb.AppendLine("> " + message);
            sb.AppendLine();
            sb.AppendLine("- 报表类型：" + (typeName ?? "未选择"));
            sb.AppendLine("- 更新时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            return sb.ToString();
        }

        /// <summary>
        /// 导出报表文件，失败时返回错误信息。
        /// </summary>
        public bool TryExportReport(ReportInfo info, ReportExportFormat format, string targetPath, out string errorMessage)
        {
            errorMessage = string.Empty;
            if (info == null)
            {
                errorMessage = "未选择报表。";
                return false;
            }

            if (string.IsNullOrWhiteSpace(targetPath))
            {
                errorMessage = "未指定导出路径。";
                return false;
            }

            try
            {
                _exporter.Export(info, format, targetPath);
                return true;
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
                return false;
            }
        }

        public StructuredReportPreview BuildPreviewSnapshot(ReportInfo info)
        {
            return info == null ? null : _previewBuilder.Build(info);
        }

        private ReportInfo FindMatchingReport(ReportInfo generated)
        {
            if (generated == null || Reports == null || Reports.Count == 0)
            {
                return null;
            }

            return Reports.FirstOrDefault(r =>
                (!string.IsNullOrWhiteSpace(generated.Id) && string.Equals(r.Id, generated.Id, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(generated.FilePath) && string.Equals(r.FilePath, generated.FilePath, StringComparison.OrdinalIgnoreCase)));
        }

        private DateTime GetPreviousWeekStart(DateTime referenceDate)
        {
            var day = referenceDate.Date;
            int diff = (int)day.DayOfWeek - (int)DayOfWeek.Monday;
            if (diff < 0) diff += 7;
            var currentWeekStart = day.AddDays(-diff);
            return currentWeekStart.AddDays(-7);
        }

        private string GetCurrentTypeDisplayName()
        {
            return _storage != null ? _storage.GetTypeDisplayName(CurrentReportType) : null;
        }

        private IList<string> BuildSummaryPoints(StructuredReportPreview preview)
        {
            var result = new List<string>();

            AppendSummaryCandidates(result, ExtractSummaryLines(preview?.AnalysisMarkdown), 3);
            AppendSummaryCandidates(result, preview?.Notes, 3);

            if (result.Count < 3 && preview?.Kpis != null)
            {
                AppendSummaryCandidates(
                    result,
                    preview.Kpis
                        .Where(x => x != null && !string.IsNullOrWhiteSpace(x.Hint))
                        .Select(x => x.Title + "：" + x.Hint),
                    3);
            }

            if (result.Count == 0)
            {
                result.Add("当前报表暂无摘要内容，可双击左侧报表查看完整图文详情。");
            }

            return result;
        }

        private static IEnumerable<string> ExtractSummaryLines(string markdown)
        {
            if (string.IsNullOrWhiteSpace(markdown))
            {
                yield break;
            }

            var lines = markdown.Replace("\r", string.Empty).Split('\n');
            foreach (var raw in lines)
            {
                var normalized = NormalizeSummaryLine(raw);
                if (!string.IsNullOrWhiteSpace(normalized))
                {
                    yield return Shorten(normalized, 54);
                }
            }
        }

        private static void AppendSummaryCandidates(ICollection<string> target, IEnumerable<string> candidates, int maxCount)
        {
            if (target == null || candidates == null || maxCount <= 0)
            {
                return;
            }

            foreach (var item in candidates)
            {
                var normalized = NormalizeSummaryLine(item);
                if (string.IsNullOrWhiteSpace(normalized))
                {
                    continue;
                }

                if (target.Contains(normalized))
                {
                    continue;
                }

                target.Add(Shorten(normalized, 54));
                if (target.Count >= maxCount)
                {
                    break;
                }
            }
        }

        private static string NormalizeSummaryLine(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return null;
            }

            var trimmed = raw.Trim();
            if (trimmed.StartsWith("#", StringComparison.Ordinal))
            {
                return null;
            }

            var text = Regex.Replace(trimmed, @"^\s*(?:[-*+]\s+|\d+\.\s+|\d+\)\s+)", string.Empty);
            text = text.Replace("**", string.Empty)
                       .Replace("__", string.Empty)
                       .Replace("`", string.Empty)
                       .Replace(">", string.Empty);
            text = Regex.Replace(text, @"\[(.*?)\]\((.*?)\)", "$1");
            text = Regex.Replace(text, @"\s+", " ").Trim();

            if (string.IsNullOrWhiteSpace(text) || text == "无")
            {
                return null;
            }

            return text.Length <= 2 ? null : text;
        }

        private static string Shorten(string text, int maxLength)
        {
            if (string.IsNullOrWhiteSpace(text) || maxLength <= 0 || text.Length <= maxLength)
            {
                return text;
            }

            return text.Substring(0, maxLength - 1) + "…";
        }
    }
}
