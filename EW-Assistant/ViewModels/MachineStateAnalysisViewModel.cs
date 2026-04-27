using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EW_Assistant.Domain.MachineStates;
using EW_Assistant.Services.MachineStates;

namespace EW_Assistant.ViewModels
{
    /// <summary>
    /// 机台状态分析页面视图模型。
    /// </summary>
    public class MachineStateAnalysisViewModel : ViewModelBase
    {
        private readonly MachineStateStorageService _storage;
        private readonly MachineStateAnalysisService _analysisService;
        private readonly MachineStateExportService _exportService;
        private string _selectedCsvPath;
        private string _previewMarkdown;
        private string _statusText;
        private bool _isBusy;
        private MachineStateReportInfo _selectedReport;
        private MachineStateAnalysisData _currentData;

        public MachineStateAnalysisViewModel()
        {
            _storage = new MachineStateStorageService();
            _analysisService = new MachineStateAnalysisService(storage: _storage);
            _exportService = new MachineStateExportService(_storage);
            Kpis = new ObservableCollection<MachineStateKpiItem>();
            StateBars = new ObservableCollection<MachineStateBarItem>();
            TopErrors = new ObservableCollection<MachineStateBarItem>();
            TopEntities = new ObservableCollection<MachineStateBarItem>();
            HourlyRows = new ObservableCollection<MachineStateHourRow>();
            Warnings = new ObservableCollection<string>();
            StatusText = "请选择 MACHINESTATE CSV 文件开始分析。";
            PreviewMarkdown = "暂无分析结果。";
        }

        public ObservableCollection<MachineStateKpiItem> Kpis { get; private set; }
        public ObservableCollection<MachineStateBarItem> StateBars { get; private set; }
        public ObservableCollection<MachineStateBarItem> TopErrors { get; private set; }
        public ObservableCollection<MachineStateBarItem> TopEntities { get; private set; }
        public ObservableCollection<MachineStateHourRow> HourlyRows { get; private set; }
        public ObservableCollection<string> Warnings { get; private set; }

        public MachineStateAnalysisData CurrentData
        {
            get { return _currentData; }
            private set { SetProperty(ref _currentData, value); }
        }

        public string SelectedCsvPath
        {
            get { return _selectedCsvPath; }
            set { SetProperty(ref _selectedCsvPath, value); }
        }

        public string PreviewMarkdown
        {
            get { return _previewMarkdown; }
            set { SetProperty(ref _previewMarkdown, value); }
        }

        public string StatusText
        {
            get { return _statusText; }
            set { SetProperty(ref _statusText, value); }
        }

        public bool IsBusy
        {
            get { return _isBusy; }
            set { SetProperty(ref _isBusy, value); }
        }

        public MachineStateReportInfo SelectedReport
        {
            get { return _selectedReport; }
            set
            {
                if (SetProperty(ref _selectedReport, value))
                {
                    LoadSelectedReport(value);
                    OnPropertyChanged(nameof(HasSelectedReport));
                }
            }
        }

        public bool HasSelectedReport
        {
            get { return SelectedReport != null; }
        }

        public bool HasWarnings
        {
            get { return Warnings != null && Warnings.Count > 0; }
        }

        public bool HasTopErrors
        {
            get { return TopErrors != null && TopErrors.Count > 0; }
        }

        public bool HasTopEntities
        {
            get { return TopEntities != null && TopEntities.Count > 0; }
        }

        public void SelectCsvFile(string path)
        {
            SelectedCsvPath = path;
            StatusText = string.IsNullOrWhiteSpace(path) ? "请选择 MACHINESTATE CSV 文件开始分析。" : "已选择：" + path;
        }

        public async Task GenerateAsync()
        {
            if (IsBusy)
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(SelectedCsvPath) || !File.Exists(SelectedCsvPath))
            {
                StatusText = "请选择有效的 MACHINESTATE CSV 文件。";
                return;
            }

            IsBusy = true;
            StatusText = "正在读取 CSV、整理状态数据并请求 AI 分析...";
            using (var cts = new CancellationTokenSource(TimeSpan.FromMinutes(5)))
            {
                try
                {
                    var info = await _analysisService.GenerateFromCsvAsync(SelectedCsvPath, cts.Token);
                    SelectedReport = info;
                    StatusText = "状态分析已生成：" + (info == null ? string.Empty : info.FileName);
                }
                catch (OperationCanceledException)
                {
                    StatusText = "状态分析超时或已取消。";
                }
                catch (Exception ex)
                {
                    StatusText = "状态分析失败：" + ex.Message;
                }
                finally
                {
                    IsBusy = false;
                }
            }
        }

        public async Task RegenerateAiAsync()
        {
            if (IsBusy || SelectedReport == null)
            {
                return;
            }

            var data = _storage.ReadDataSnapshot(SelectedReport);
            if (data == null)
            {
                StatusText = "历史报告缺少数据快照，无法重新生成 AI 分析。";
                return;
            }

            IsBusy = true;
            StatusText = "正在基于历史数据快照重新生成 AI 分析...";
            using (var cts = new CancellationTokenSource(TimeSpan.FromMinutes(5)))
            {
                try
                {
                    var info = await _analysisService.RegenerateAiAsync(data, cts.Token);
                    SelectedReport = info;
                    StatusText = "AI 分析已重新生成：" + (info == null ? string.Empty : info.FileName);
                }
                catch (OperationCanceledException)
                {
                    StatusText = "重新生成 AI 分析超时或已取消。";
                }
                catch (Exception ex)
                {
                    StatusText = "重新生成 AI 分析失败：" + ex.Message;
                }
                finally
                {
                    IsBusy = false;
                }
            }
        }

        public bool TryExportSelected(string targetPath, MachineStateExportFormat format, out string error)
        {
            error = string.Empty;
            try
            {
                if (SelectedReport == null)
                {
                    error = "请选择要导出的状态分析报告。";
                    return false;
                }

                _exportService.Export(SelectedReport, format, targetPath);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private void LoadSelectedReport(MachineStateReportInfo info)
        {
            if (info == null)
            {
                PreviewMarkdown = "暂无分析结果。";
                PopulateFromData(null);
                return;
            }

            var analysis = _storage.ReadAnalysisContent(info);
            PreviewMarkdown = !string.IsNullOrWhiteSpace(analysis) ? analysis : _storage.ReadReportContent(info);
            PopulateFromData(_storage.ReadDataSnapshot(info));
        }

        private void PopulateFromData(MachineStateAnalysisData data)
        {
            CurrentData = data;

            if (data == null)
            {
                ReplaceItems(Kpis, null);
                ReplaceItems(StateBars, null);
                ReplaceItems(TopErrors, null);
                ReplaceItems(TopEntities, null);
                ReplaceItems(HourlyRows, null);
                ReplaceItems(Warnings, null);
                RaiseCollectionFlags();
                return;
            }

            var topError = data.TopErrors != null && data.TopErrors.Count > 0 ? data.TopErrors[0].ErrorMessage : "无";
            ReplaceItems(Kpis, new[]
            {
                new MachineStateKpiItem { Label = "设备数", Value = data.DeviceCount.ToString(), Note = "工站 " + data.StationCount + "，线体 " + data.LineCount },
                new MachineStateKpiItem { Label = "时间范围", Value = FormatRange(data), Note = data.SourceFileName },
                new MachineStateKpiItem { Label = "运行率", Value = FormatPercent(data.RunningRate), Note = FormatDuration(data.RunningSeconds) },
                new MachineStateKpiItem { Label = "异常停机率", Value = FormatPercent(data.AbnormalRate), Note = FormatDuration(data.AbnormalSeconds) },
                new MachineStateKpiItem { Label = "计划停机", Value = FormatPercent(data.PlannedDowntimeRate), Note = FormatDuration(data.PlannedDowntimeSeconds) },
                new MachineStateKpiItem { Label = "Top 异常", Value = topError, Note = "有效片段 " + data.ParsedRowCount + " / " + data.RowCount }
            });

            ReplaceItems(StateBars, (data.StateSummaries ?? new List<MachineStateStateSummary>())
                .Select(s => new MachineStateBarItem
                {
                    Label = s.Category + "（" + s.StateCode + "）",
                    ValueText = FormatDuration(s.DurationSeconds) + " / " + FormatPercent(s.Rate),
                    Percent = ClampPercent(s.Rate * 100d),
                    Note = s.Count + " 次"
                }));

            ReplaceItems(TopErrors, (data.TopErrors ?? new List<MachineStateErrorSummary>())
                .Select(e => new MachineStateBarItem
                {
                    Label = e.ErrorMessage,
                    ValueText = FormatDuration(e.DurationSeconds) + " / " + e.Count + " 次",
                    Percent = ClampPercent(e.Rate * 100d),
                    Note = e.Category
                }));

            var maxEntitySeconds = (data.TopEntities ?? new List<MachineStateTargetSummary>()).Select(e => e.DowntimeSeconds).DefaultIfEmpty(0d).Max();
            ReplaceItems(TopEntities, (data.TopEntities ?? new List<MachineStateTargetSummary>())
                .Select(e => new MachineStateBarItem
                {
                    Label = e.Name,
                    ValueText = FormatDuration(e.DowntimeSeconds),
                    Percent = maxEntitySeconds > 0d ? ClampPercent(e.DowntimeSeconds / maxEntitySeconds * 100d) : 0d,
                    Note = "异常 " + FormatDuration(e.AbnormalSeconds) + "，计划 " + FormatDuration(e.PlannedDowntimeSeconds)
                }));

            ReplaceItems(HourlyRows, (data.Hourly ?? new List<MachineStateHourStat>())
                .Select(h => new MachineStateHourRow
                {
                    HourLabel = h.Hour.ToString("MM-dd HH:00"),
                    RunningText = FormatPercent(SafeRate(h.RunningSeconds, h.TotalSeconds)),
                    IdleText = FormatPercent(SafeRate(h.IdleSeconds, h.TotalSeconds)),
                    AbnormalText = FormatPercent(SafeRate(h.AbnormalSeconds, h.TotalSeconds)),
                    PlannedText = FormatPercent(SafeRate(h.PlannedDowntimeSeconds, h.TotalSeconds)),
                    MaintenanceText = FormatPercent(SafeRate(h.MaintenanceSeconds, h.TotalSeconds)),
                    TotalText = FormatDuration(h.TotalSeconds)
                }));

            ReplaceItems(Warnings, data.Warnings);
            RaiseCollectionFlags();
        }

        private void RaiseCollectionFlags()
        {
            OnPropertyChanged(nameof(HasWarnings));
            OnPropertyChanged(nameof(HasTopErrors));
            OnPropertyChanged(nameof(HasTopEntities));
        }

        private static void ReplaceItems<T>(ObservableCollection<T> target, IEnumerable<T> items)
        {
            target.Clear();
            if (items == null)
            {
                return;
            }

            foreach (var item in items)
            {
                target.Add(item);
            }
        }

        private static double SafeRate(double value, double total)
        {
            return total > 0d ? value / total : 0d;
        }

        private static double ClampPercent(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                return 0d;
            }

            if (value < 0d) return 0d;
            if (value > 100d) return 100d;
            return value;
        }

        private static string FormatRange(MachineStateAnalysisData data)
        {
            return MachineStateMarkdownFormatter.FormatRange(data);
        }

        private static string FormatDuration(double seconds)
        {
            return MachineStateMarkdownFormatter.FormatDuration(seconds);
        }

        private static string FormatPercent(double value)
        {
            return MachineStateMarkdownFormatter.FormatPercent(value);
        }
    }

    public class MachineStateKpiItem
    {
        public string Label { get; set; }
        public string Value { get; set; }
        public string Note { get; set; }
    }

    public class MachineStateBarItem
    {
        public string Label { get; set; }
        public string ValueText { get; set; }
        public double Percent { get; set; }
        public string Note { get; set; }
    }

    public class MachineStateHourRow
    {
        public string HourLabel { get; set; }
        public string RunningText { get; set; }
        public string IdleText { get; set; }
        public string AbnormalText { get; set; }
        public string PlannedText { get; set; }
        public string MaintenanceText { get; set; }
        public string TotalText { get; set; }
    }
}
