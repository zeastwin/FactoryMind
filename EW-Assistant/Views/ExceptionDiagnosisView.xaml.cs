using EW_Assistant.Diagnostics;
using EW_Assistant.Net;
using EW_Assistant.Services;
using EW_Assistant.Settings;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace EW_Assistant.Views
{
    /// <summary>
    /// AUTO 异常诊断页：聚合本地 WorkHttpServer 受理状态、审计状态文件、MCP 调用记录与最终回答。
    /// </summary>
    public partial class ExceptionDiagnosisView : UserControl, INotifyPropertyChanged
    {
        private const string AutoAuditStateRoot = @"D:\DataAI";
        private const string AutoAuditStateDirName = "auto_clear_alarm_states";
        private const string AutoAuditSnapshotFileName = "auto_clear_alarm_state.json";
        private const int MaxRecentTraceCount = 40;
        private const int MaxSummaryCsvRecordCount = 400;
        private const string EmptyCurrentNodeText = "流程尚未开始。";
        private const string EmptyCurrentMcpText = "当前还没有记录到 MCP 调用。";
        private const string EmptyFinalReplyText = "暂无最终回答。";
        private static readonly TimeSpan ActiveRefreshInterval = TimeSpan.FromSeconds(3);
        private static readonly TimeSpan IdleRefreshInterval = TimeSpan.FromSeconds(10);
        private static readonly TimeSpan CurrentExecutionFreshWindow = TimeSpan.FromMinutes(15);

        private readonly DispatcherTimer _refreshTimer = new DispatcherTimer();
        private readonly Dictionary<string, AutoClearAlarmAudit.SummaryCsvRecord> _csvRecordMap =
            new Dictionary<string, AutoClearAlarmAudit.SummaryCsvRecord>(StringComparer.OrdinalIgnoreCase);

        private bool _eventsSubscribed;
        private bool _isRefreshing;
        private bool _refreshPending;
        private bool _refreshScheduled;
        private string _currentNodeDetailText = "流程尚未开始。";
        private string _currentMcpDetailText = "当前还没有记录到 MCP 调用。";
        private string _currentFinalReplyText = "暂无最终回答。";
        private DateTime? _selectedRecordDate = DateTime.Today;
        private bool _showArchivedRecords;

        public ExceptionDiagnosisView()
        {
            InitializeComponent();
            DataContext = this;
            _refreshTimer.Interval = IdleRefreshInterval;
            _refreshTimer.Tick += RefreshTimer_Tick;
            WireCollectionState(CurrentNodeRecordItems, nameof(HasCurrentNodeRecords), nameof(HasNoCurrentNodeRecords));
            WireCollectionState(CurrentMcpRecordItems, nameof(HasCurrentMcpRecords), nameof(HasNoCurrentMcpRecords));
            Loaded += ExceptionDiagnosisView_Loaded;
            Unloaded += ExceptionDiagnosisView_Unloaded;
        }

        public event PropertyChangedEventHandler PropertyChanged;

        public ObservableCollection<AutoTraceListItem> TraceItems { get; } =
            new ObservableCollection<AutoTraceListItem>();

        public ObservableCollection<AutoTraceListItem> ArchivedTraceItems { get; } =
            new ObservableCollection<AutoTraceListItem>();

        public ObservableCollection<CompactSequenceItem> CurrentNodeRecordItems { get; } =
            new ObservableCollection<CompactSequenceItem>();

        public ObservableCollection<CompactSequenceItem> CurrentMcpRecordItems { get; } =
            new ObservableCollection<CompactSequenceItem>();

        public bool HasCurrentNodeRecords => CurrentNodeRecordItems.Count > 0;

        public bool HasNoCurrentNodeRecords => !HasCurrentNodeRecords;

        public bool HasCurrentMcpRecords => CurrentMcpRecordItems.Count > 0;

        public bool HasNoCurrentMcpRecords => !HasCurrentMcpRecords;

        public string CurrentNodeDetailText
        {
            get => _currentNodeDetailText;
            set => SetField(ref _currentNodeDetailText, value);
        }

        public string CurrentMcpDetailText
        {
            get => _currentMcpDetailText;
            set => SetField(ref _currentMcpDetailText, value);
        }

        public string CurrentFinalReplyText
        {
            get => _currentFinalReplyText;
            set => SetField(ref _currentFinalReplyText, value);
        }

        public DateTime? SelectedRecordDate
        {
            get => _selectedRecordDate;
            set
            {
                var normalized = (value ?? DateTime.Today).Date;
                if (_selectedRecordDate.HasValue && _selectedRecordDate.Value.Date == normalized)
                {
                    return;
                }

                _selectedRecordDate = normalized;
                OnPropertyChanged();
                OnPropertyChanged(nameof(IsTodayRecordDateSelected));
                RequestRefresh();
            }
        }

        public bool IsTodayRecordDateSelected => SelectedRecordDay == DateTime.Today;

        public bool IsRecentRecordsTabActive => !_showArchivedRecords;

        public bool IsArchivedRecordsTabActive => _showArchivedRecords;

        private DateTime SelectedRecordDay => (SelectedRecordDate ?? DateTime.Today).Date;

        private async void ExceptionDiagnosisView_Loaded(object sender, RoutedEventArgs e)
        {
            SubscribeEvents();
            await RefreshViewAsync();
            _refreshTimer.Start();
        }

        private void ExceptionDiagnosisView_Unloaded(object sender, RoutedEventArgs e)
        {
            _refreshTimer.Stop();
            UnsubscribeEvents();
        }

        private void RefreshTimer_Tick(object sender, EventArgs e)
        {
            RequestRefresh();
        }

        private async Task RefreshViewAsync()
        {
            if (_isRefreshing)
            {
                _refreshPending = true;
                return;
            }

            _isRefreshing = true;
            var selectedDate = SelectedRecordDay;
            try
            {
                var payload = await Task.Run(() => LoadRefreshPayload(selectedDate));
                if (SelectedRecordDay != selectedDate)
                {
                    _refreshPending = true;
                    return;
                }

                ReplaceCsvRecordMap(payload.CsvRecords);

                var currentSnapshot = DetermineCurrentSnapshot(payload.Snapshots, selectedDate);
                UpdateRefreshTimerInterval(currentSnapshot);
                ApplyCurrentSnapshot(currentSnapshot);
                UpdateTraceItems(payload.CsvRecords);
            }
            catch (Exception ex)
            {
                MainWindow.PostProgramInfo("[ExceptionDiagnosis] 刷新异常：" + ex.Message, "warn");
            }
            finally
            {
                _isRefreshing = false;
                if (_refreshPending)
                {
                    _refreshPending = false;
                    await RefreshViewAsync();
                }
            }
        }

        private RefreshPayload LoadRefreshPayload(DateTime selectedDate)
        {
            return new RefreshPayload
            {
                Snapshots = LoadRecentSnapshots(),
                CsvRecords = LoadSummaryCsvRecords(selectedDate)
            };
        }

        private List<AutoClearAlarmAudit.SummaryCsvRecord> LoadSummaryCsvRecords(DateTime selectedDate)
        {
            return AutoClearAlarmAudit.ReadSummaryCsvRecordsByDate(selectedDate, MaxSummaryCsvRecordCount)
                .Where(record => record != null)
                .OrderByDescending(record => record.TriggeredAt ?? record.TriggerDate)
                .ToList();
        }

        private List<AutoTraceSnapshot> LoadRecentSnapshots()
        {
            var result = new List<AutoTraceSnapshot>();

            foreach (var traceId in AutoClearAlarmAudit.ReadRecentTraceIds(MaxRecentTraceCount * 2))
            {
                var snapshot = ReadSnapshotFromFile(GetTraceStatePath(traceId));
                if (snapshot != null && !string.IsNullOrWhiteSpace(snapshot.TraceId))
                {
                    result.Add(snapshot);
                }
            }

            if (result.Count == 0)
            {
                var stateRoot = Path.Combine(AutoAuditStateRoot, AutoAuditStateDirName);
                if (Directory.Exists(stateRoot))
                {
                    var candidatePaths = Directory.EnumerateFiles(stateRoot, "*.json", SearchOption.TopDirectoryOnly)
                        .OrderByDescending(GetFileLastWriteTimeSafe)
                        .Take(MaxRecentTraceCount * 2)
                        .ToList();

                    foreach (var path in candidatePaths)
                    {
                        var snapshot = ReadSnapshotFromFile(path);
                        if (snapshot != null && !string.IsNullOrWhiteSpace(snapshot.TraceId))
                        {
                            result.Add(snapshot);
                        }
                    }
                }
            }

            if (result.Count == 0)
            {
                var snapshotPath = Path.Combine(AutoAuditStateRoot, AutoAuditSnapshotFileName);
                var snapshot = ReadSnapshotFromFile(snapshotPath);
                if (snapshot != null && !string.IsNullOrWhiteSpace(snapshot.TraceId))
                {
                    result.Add(snapshot);
                }
            }

            return result
                .GroupBy(x => x.TraceId ?? string.Empty, StringComparer.OrdinalIgnoreCase)
                .Select(group => group
                    .OrderByDescending(item => item.LastUpdatedAt == default ? item.StartedAt : item.LastUpdatedAt)
                    .First())
                .OrderByDescending(item => item.LastUpdatedAt == default ? item.StartedAt : item.LastUpdatedAt)
                .Take(MaxRecentTraceCount)
                .ToList();
        }

        private static string GetTraceStatePath(string traceId)
        {
            if (string.IsNullOrWhiteSpace(traceId))
            {
                return string.Empty;
            }

            return Path.Combine(AutoAuditStateRoot, AutoAuditStateDirName, traceId + ".json");
        }

        private static DateTime GetFileLastWriteTimeSafe(string path)
        {
            try
            {
                return File.Exists(path) ? File.GetLastWriteTime(path) : DateTime.MinValue;
            }
            catch
            {
                return DateTime.MinValue;
            }
        }

        private static AutoTraceSnapshot ReadSnapshotFromFile(string path)
        {
            for (var attempt = 0; attempt < 2; attempt++)
            {
                try
                {
                    if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                    {
                        return null;
                    }

                    using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    using var reader = new StreamReader(fs, Encoding.UTF8, true);
                    var json = reader.ReadToEnd();
                    if (string.IsNullOrWhiteSpace(json))
                    {
                        return null;
                    }

                    var jo = JObject.Parse(json);
                    var snapshot = new AutoTraceSnapshot
                    {
                        TraceId = (jo.Value<string>("TraceId") ?? string.Empty).Trim(),
                        Status = NormalizeStatus(jo.Value<string>("Status")),
                        FinalReply = jo.Value<string>("FinalReply") ?? string.Empty,
                        StartedAt = ReadMeaningfulDate(jo["StartedAt"]),
                        LastUpdatedAt = ReadMeaningfulDate(jo["LastUpdatedAt"]),
                        FinalizedAt = ReadMeaningfulNullableDate(jo["FinalizedAt"]),
                        ClearMachineAlarmsCalled = jo.Value<bool?>("ClearMachineAlarmsCalled") ?? false
                    };

                    var toolCalls = jo["McpToolCalls"] as JArray;
                    if (toolCalls != null)
                    {
                        snapshot.McpToolCalls.AddRange(toolCalls
                            .OfType<JObject>()
                            .Select(token => (JObject)token.DeepClone()));
                    }

                    var nodeExecutions = jo["NodeExecutions"] as JArray;
                    if (nodeExecutions != null)
                    {
                        snapshot.NodeExecutions.AddRange(nodeExecutions
                            .OfType<JObject>()
                            .Select(token => (JObject)token.DeepClone()));
                    }

                    return string.IsNullOrWhiteSpace(snapshot.TraceId) ? null : snapshot;
                }
                catch
                {
                    if (attempt >= 1)
                    {
                        break;
                    }
                }
            }

            return null;
        }

        private static DateTime ReadMeaningfulDate(JToken token)
        {
            var value = ReadMeaningfulNullableDate(token);
            return value ?? default;
        }

        private static DateTime? ReadMeaningfulNullableDate(JToken token)
        {
            try
            {
                var value = token?.Value<DateTime?>();
                if (!value.HasValue || value.Value <= DateTime.MinValue.AddYears(1))
                {
                    return null;
                }

                return value.Value;
            }
            catch
            {
                return null;
            }
        }

        private static string NormalizeStatus(string raw)
        {
            return (raw ?? string.Empty).Trim().ToLowerInvariant();
        }

        private void WireCollectionState<T>(ObservableCollection<T> collection, string visiblePropertyName, string emptyPropertyName)
        {
            if (collection == null)
            {
                return;
            }

            collection.CollectionChanged += (_, __) =>
            {
                OnPropertyChanged(visiblePropertyName);
                OnPropertyChanged(emptyPropertyName);
            };
        }

        private void ReplaceCsvRecordMap(IEnumerable<AutoClearAlarmAudit.SummaryCsvRecord> records)
        {
            _csvRecordMap.Clear();
            foreach (var record in records ?? Enumerable.Empty<AutoClearAlarmAudit.SummaryCsvRecord>())
            {
                var key = BuildSummaryCsvRecordKey(record);
                if (string.IsNullOrWhiteSpace(key))
                {
                    continue;
                }

                _csvRecordMap[key] = record;
            }
        }

        private AutoTraceSnapshot DetermineCurrentSnapshot(IReadOnlyList<AutoTraceSnapshot> snapshots, DateTime selectedDate)
        {
            if (snapshots == null || snapshots.Count == 0)
            {
                return null;
            }

            var running = snapshots
                .Where(IsCurrentExecutionCandidate)
                .OrderByDescending(snapshot => snapshot.LastUpdatedAt == default ? snapshot.StartedAt : snapshot.LastUpdatedAt)
                .FirstOrDefault();

            if (running != null)
            {
                return running;
            }

            return snapshots
                .Where(snapshot => IsSnapshotOnDate(snapshot, selectedDate))
                .OrderByDescending(GetSnapshotReferenceTime)
                .FirstOrDefault();
        }

        private static bool IsSnapshotOnDate(AutoTraceSnapshot snapshot, DateTime date)
        {
            var referenceTime = GetSnapshotReferenceTime(snapshot);
            return referenceTime != default && referenceTime.Date == date.Date;
        }

        private static DateTime GetSnapshotReferenceTime(AutoTraceSnapshot snapshot)
        {
            if (snapshot == null)
            {
                return default;
            }

            if (snapshot.FinalizedAt.HasValue && snapshot.FinalizedAt.Value != default)
            {
                return snapshot.FinalizedAt.Value;
            }

            if (snapshot.LastUpdatedAt != default)
            {
                return snapshot.LastUpdatedAt;
            }

            return snapshot.StartedAt;
        }

        private static bool IsRunningLike(string status)
        {
            return string.Equals(status, "pending", StringComparison.OrdinalIgnoreCase)
                   || string.Equals(status, "accepted", StringComparison.OrdinalIgnoreCase)
                   || string.Equals(status, "running", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsCurrentExecutionCandidate(AutoTraceSnapshot snapshot)
        {
            if (snapshot == null || !IsRunningLike(snapshot.Status))
            {
                return false;
            }

            if (DifyWorkflowClient.IsBusy)
            {
                return true;
            }

            var referenceTime = snapshot.LastUpdatedAt == default ? snapshot.StartedAt : snapshot.LastUpdatedAt;
            if (referenceTime == default)
            {
                return false;
            }

            return DateTime.Now - referenceTime <= CurrentExecutionFreshWindow;
        }

        private void UpdateRefreshTimerInterval(AutoTraceSnapshot snapshot)
        {
            var targetInterval = ShouldUseActiveRefreshInterval(snapshot)
                ? ActiveRefreshInterval
                : IdleRefreshInterval;
            if (_refreshTimer.Interval != targetInterval)
            {
                _refreshTimer.Interval = targetInterval;
            }
        }

        private static bool ShouldUseActiveRefreshInterval(AutoTraceSnapshot snapshot)
        {
            return DifyWorkflowClient.IsBusy || IsCurrentExecutionCandidate(snapshot);
        }

        private void ApplyCurrentSnapshot(AutoTraceSnapshot snapshot)
        {
            if (snapshot == null)
            {
                ResetCurrentSnapshotView();
                return;
            }

            CurrentFinalReplyText = string.IsNullOrWhiteSpace(snapshot.FinalReply)
                ? EmptyFinalReplyText
                : snapshot.FinalReply;

            UpdateCurrentNodeSummary(snapshot);
            UpdateCurrentMcpSummary(snapshot);
        }

        private void ResetCurrentSnapshotView()
        {
            CurrentFinalReplyText = EmptyFinalReplyText;
            ApplySequenceSection(CurrentNodeRecordItems, Array.Empty<string>(), EmptyCurrentNodeText, text => CurrentNodeDetailText = text);
            ApplySequenceSection(CurrentMcpRecordItems, Array.Empty<string>(), EmptyCurrentMcpText, text => CurrentMcpDetailText = text);
        }

        private void UpdateCurrentNodeSummary(AutoTraceSnapshot snapshot)
        {
            ApplySequenceSection(
                CurrentNodeRecordItems,
                BuildNodeRecordLines(snapshot),
                BuildCurrentNodeDetailText(snapshot),
                text => CurrentNodeDetailText = text);
        }

        private void UpdateCurrentMcpSummary(AutoTraceSnapshot snapshot)
        {
            ApplySequenceSection(
                CurrentMcpRecordItems,
                BuildMcpRecordLines(snapshot),
                BuildCurrentMcpDetailText(snapshot),
                text => CurrentMcpDetailText = text);
        }

        private void ApplySequenceSection(
            ObservableCollection<CompactSequenceItem> targetCollection,
            IReadOnlyList<string> lines,
            string emptyText,
            Action<string> setDetailText)
        {
            ReplaceItems(targetCollection, BuildSequenceItems(lines));
            setDetailText?.Invoke(lines != null && lines.Count > 0 ? string.Empty : emptyText);
        }

        private static List<CompactSequenceItem> BuildSequenceItems(IReadOnlyList<string> lines)
        {
            var items = new List<CompactSequenceItem>();
            if (lines == null)
            {
                return items;
            }

            for (var i = 0; i < lines.Count; i++)
            {
                items.Add(new CompactSequenceItem
                {
                    IndexText = (i + 1).ToString(),
                    Title = lines[i]
                });
            }

            return items;
        }

        private static void ReplaceItems<T>(ObservableCollection<T> targetCollection, IEnumerable<T> items)
        {
            if (targetCollection == null)
            {
                return;
            }

            targetCollection.Clear();
            foreach (var item in items ?? Enumerable.Empty<T>())
            {
                targetCollection.Add(item);
            }
        }

        private static string BuildCurrentNodeDetailText(AutoTraceSnapshot snapshot)
        {
            if (snapshot == null)
            {
                return EmptyCurrentNodeText;
            }

            var finalReplyPreview = string.IsNullOrWhiteSpace(snapshot.FinalReply)
                ? string.Empty
                : ShortenSingleLine(snapshot.FinalReply, 100);

            return NormalizeStatus(snapshot.Status) switch
            {
                "pending" => "等待本地 WorkHttpServer 受理。",
                "accepted" => "请求已受理，等待进入第一个 workflow 节点。",
                "rejected" => string.IsNullOrWhiteSpace(finalReplyPreview) ? "本次请求未被执行。" : finalReplyPreview,
                "dispatch_failed" => string.IsNullOrWhiteSpace(finalReplyPreview) ? "workflow 调度失败。" : finalReplyPreview,
                "succeeded" => string.IsNullOrWhiteSpace(finalReplyPreview) ? MapStatusText(snapshot.Status) : finalReplyPreview,
                "failed" => string.IsNullOrWhiteSpace(finalReplyPreview) ? MapStatusText(snapshot.Status) : finalReplyPreview,
                _ => "正在等待新的节点执行记录。"
            };
        }

        private static string BuildCurrentMcpDetailText(AutoTraceSnapshot snapshot)
        {
            if (snapshot == null)
            {
                return EmptyCurrentMcpText;
            }

            return IsFinalStatus(snapshot.Status)
                ? "本次流程没有触发任何 MCP 调用。"
                : EmptyCurrentMcpText;
        }

        private static List<string> BuildNodeRecordLines(AutoTraceSnapshot snapshot)
        {
            return OrderNodeExecutions(snapshot?.NodeExecutions)
                .Select(BuildNodeExecutionTitle)
                .Where(title => !string.IsNullOrWhiteSpace(title))
                .ToList();
        }

        private static List<string> BuildMcpRecordLines(AutoTraceSnapshot snapshot)
        {
            var lines = new List<string>();
            if (snapshot == null)
            {
                return lines;
            }

            foreach (var call in snapshot.McpToolCalls)
            {
                if (call == null)
                {
                    continue;
                }

                var title = BuildMcpRecordTitle(call);
                lines.Add(title);
            }

            if (lines.Count == 0 && snapshot.ClearMachineAlarmsCalled)
            {
                lines.Add("ClearMachineAlarms");
            }

            return lines;
        }

        private static IReadOnlyList<JObject> OrderNodeExecutions(IReadOnlyList<JObject> nodeExecutions)
        {
            if (nodeExecutions == null || nodeExecutions.Count == 0)
            {
                return Array.Empty<JObject>();
            }

            return nodeExecutions
                .Where(node => node != null)
                .OrderBy(node =>
                {
                    var startedAt = ReadMeaningfulDate(node["StartedAt"]);
                    return startedAt == default ? ReadMeaningfulDate(node["LastUpdatedAt"]) : startedAt;
                })
                .ThenBy(node => ReadMeaningfulDate(node["FinishedAt"]))
                .ToList();
        }

        private static string BuildMcpRecordTitle(JObject call)
        {
            var title = (call?.Value<string>("ToolName") ?? string.Empty).Trim();
            return string.IsNullOrWhiteSpace(title) ? "MCP 已执行动作" : title;
        }

        private void UpdateTraceItems(IReadOnlyList<AutoClearAlarmAudit.SummaryCsvRecord> records)
        {
            ReplaceItems(TraceItems, BuildTraceListItems(records, archived: false));
            ReplaceItems(ArchivedTraceItems, BuildTraceListItems(records, archived: true));
        }

        private IEnumerable<AutoTraceListItem> BuildTraceListItems(IEnumerable<AutoClearAlarmAudit.SummaryCsvRecord> records, bool archived)
        {
            foreach (var record in records ?? Enumerable.Empty<AutoClearAlarmAudit.SummaryCsvRecord>())
            {
                if (archived ? ShouldShowInArchivedRecords(record) : ShouldShowInRecentRecords(record))
                {
                    yield return BuildTraceListItem(record, archived);
                }
            }
        }

        private static bool ShouldShowInRecentRecords(AutoClearAlarmAudit.SummaryCsvRecord record)
        {
            return record != null && !IsManuallyClassified(record);
        }

        private static bool ShouldShowInArchivedRecords(AutoClearAlarmAudit.SummaryCsvRecord record)
        {
            return record != null && IsManuallyClassified(record);
        }

        private static bool IsManuallyClassified(AutoClearAlarmAudit.SummaryCsvRecord record)
        {
            return record != null
                   && !string.IsNullOrWhiteSpace(record.Phenomenon)
                   && !string.IsNullOrWhiteSpace(record.ManualCountermeasure);
        }

        private AutoTraceListItem BuildTraceListItem(AutoClearAlarmAudit.SummaryCsvRecord record, bool archived)
        {
            var titleText = ShortenSingleLine(record?.AlarmContent, 34);
            if (string.IsNullOrWhiteSpace(titleText))
            {
                titleText = "未填写报警内容";
            }

            var summaryText = archived
                ? BuildArchivedSummaryText(record)
                : BuildRecentSummaryText(record);

            return new AutoTraceListItem
            {
                RecordKey = BuildSummaryCsvRecordKey(record),
                StatusText = archived ? "已归类" : "待填写",
                StatusLevel = archived ? "ok" : "warn",
                StartedAtText = FormatSummaryCsvTime(record),
                TitleText = titleText,
                SummaryText = summaryText
            };
        }

        private static string BuildRecentSummaryText(AutoClearAlarmAudit.SummaryCsvRecord record)
        {
            if (record == null)
            {
                return "点击查看后补录";
            }

            var reply = string.IsNullOrWhiteSpace(record.AiReply)
                ? "点击查看后补录"
                : ShortenSingleLine(record.AiReply, 32);
            return reply;
        }

        private static string BuildArchivedSummaryText(AutoClearAlarmAudit.SummaryCsvRecord record)
        {
            if (record == null)
            {
                return "已归类。";
            }

            if (!string.IsNullOrWhiteSpace(record.Phenomenon))
            {
                return "现象：" + ShortenSingleLine(record.Phenomenon, 24);
            }

            if (!string.IsNullOrWhiteSpace(record.ManualCountermeasure))
            {
                return "对策：" + ShortenSingleLine(record.ManualCountermeasure, 24);
            }

            return "已归类。";
        }

        private static string FormatSummaryCsvTime(AutoClearAlarmAudit.SummaryCsvRecord record)
        {
            if (record?.TriggeredAt.HasValue == true)
            {
                return record.TriggeredAt.Value.ToString("MM-dd HH:mm:ss");
            }

            return string.IsNullOrWhiteSpace(record?.TriggerTimeText)
                ? "-"
                : record.TriggerTimeText.Trim();
        }

        private static string BuildSummaryCsvRecordKey(AutoClearAlarmAudit.SummaryCsvRecord record)
        {
            if (record == null)
            {
                return string.Empty;
            }

            return string.Join("\u001f", new[]
            {
                (record.CsvPath ?? string.Empty).Trim(),
                record.RowIndex.ToString()
            });
        }

        private AutoClearAlarmAudit.SummaryCsvRecord ResolveSummaryCsvRecordByKey(string recordKey)
        {
            if (string.IsNullOrWhiteSpace(recordKey))
            {
                return null;
            }

            if (_csvRecordMap.TryGetValue(recordKey.Trim(), out var record))
            {
                return record;
            }

            var records = LoadSummaryCsvRecords(SelectedRecordDay);
            ReplaceCsvRecordMap(records);
            return _csvRecordMap.TryGetValue(recordKey.Trim(), out record) ? record : null;
        }

        private ExceptionDiagnosisRecordWindow.RecordDialogViewModel BuildRecordDialogViewModel(AutoClearAlarmAudit.SummaryCsvRecord record)
        {
            return new ExceptionDiagnosisRecordWindow.RecordDialogViewModel
            {
                CsvPathText = record?.CsvPath ?? string.Empty,
                TriggerTimeText = record?.TriggeredAt.HasValue == true
                    ? record.TriggeredAt.Value.ToString("yyyy-MM-dd HH:mm:ss")
                    : (record?.TriggerTimeText ?? string.Empty),
                AlarmContentText = string.IsNullOrWhiteSpace(record?.AlarmContent) ? "无" : record.AlarmContent,
                AiReplyText = string.IsNullOrWhiteSpace(record?.AiReply) ? "无" : record.AiReply,
                McpCallText = string.IsNullOrWhiteSpace(record?.McpCall) ? "无" : record.McpCall,
                PhenomenonText = record?.Phenomenon ?? string.Empty,
                ManualCountermeasureText = record?.ManualCountermeasure ?? string.Empty
            };
        }

        private static string BuildNodeExecutionTitle(JObject node)
        {
            if (node == null)
            {
                return "未命名节点";
            }

            var title = ShortenSingleLine(node.Value<string>("Title"), 80);
            if (!string.IsNullOrWhiteSpace(title))
            {
                return title;
            }

            return FormatAutoNodeTitle(node.Value<string>("Title"), node.Value<string>("NodeType"));
        }

        private static bool IsFinalStatus(string status)
        {
            return string.Equals(status, "succeeded", StringComparison.OrdinalIgnoreCase)
                   || string.Equals(status, "failed", StringComparison.OrdinalIgnoreCase)
                   || string.Equals(status, "rejected", StringComparison.OrdinalIgnoreCase)
                   || string.Equals(status, "dispatch_failed", StringComparison.OrdinalIgnoreCase);
        }

        private static string MapStatusText(string status)
        {
            return NormalizeStatus(status) switch
            {
                "pending" => "等待受理",
                "accepted" => "已受理",
                "running" => "分析中",
                "succeeded" => "已完成",
                "failed" => "执行失败",
                "rejected" => "未受理",
                "dispatch_failed" => "启动失败",
                _ => "未知状态"
            };
        }

        private static string ShortenSingleLine(string value, int maxLength)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            var normalized = value
                .Replace("\r", " ")
                .Replace("\n", " / ")
                .Trim();
            if (normalized.Length <= maxLength)
            {
                return normalized;
            }

            if (maxLength <= 3)
            {
                return normalized.Substring(0, maxLength);
            }

            return normalized.Substring(0, maxLength - 3) + "...";
        }

        private static string FormatAutoNodeTitle(string title, string nodeType)
        {
            var normalizedTitle = ShortenSingleLine(title, 60);
            if (!string.IsNullOrWhiteSpace(normalizedTitle))
            {
                return normalizedTitle;
            }

            var normalizedType = (nodeType ?? string.Empty).Trim().ToLowerInvariant();
            return normalizedType switch
            {
                "start" => "开始节点",
                "llm" => "AI 判断节点",
                "agent" => "Agent 节点",
                "if_else" => "条件判断节点",
                "tool" => "工具执行节点",
                "output" => "输出节点",
                "end" => "结束节点",
                _ => "未命名节点"
            };
        }

        private void SubscribeEvents()
        {
            if (_eventsSubscribed)
            {
                return;
            }

            MainWindow.AutoTriggeredNotified += MainWindow_AutoTriggeredNotified;
            MainWindow.AutoAcceptedNotified += MainWindow_AutoAcceptedNotified;
            MainWindow.AutoRejectedNotified += MainWindow_AutoRejectedNotified;
            MainWindow.AutoDispatchFailedNotified += MainWindow_AutoDispatchFailedNotified;
            MainWindow.AutoWorkflowStartedNotified += MainWindow_AutoWorkflowStartedNotified;
            MainWindow.AutoNodeStartedNotified += MainWindow_AutoNodeStartedNotified;
            MainWindow.AutoNodeFinishedNotified += MainWindow_AutoNodeFinishedNotified;
            MainWindow.AutoWorkflowFinishedNotified += MainWindow_AutoWorkflowFinishedNotified;
            ConfigService.ConfigChanged += ConfigService_ConfigChanged;
            _eventsSubscribed = true;
        }

        private void UnsubscribeEvents()
        {
            if (!_eventsSubscribed)
            {
                return;
            }

            MainWindow.AutoTriggeredNotified -= MainWindow_AutoTriggeredNotified;
            MainWindow.AutoAcceptedNotified -= MainWindow_AutoAcceptedNotified;
            MainWindow.AutoRejectedNotified -= MainWindow_AutoRejectedNotified;
            MainWindow.AutoDispatchFailedNotified -= MainWindow_AutoDispatchFailedNotified;
            MainWindow.AutoWorkflowStartedNotified -= MainWindow_AutoWorkflowStartedNotified;
            MainWindow.AutoNodeStartedNotified -= MainWindow_AutoNodeStartedNotified;
            MainWindow.AutoNodeFinishedNotified -= MainWindow_AutoNodeFinishedNotified;
            MainWindow.AutoWorkflowFinishedNotified -= MainWindow_AutoWorkflowFinishedNotified;
            ConfigService.ConfigChanged -= ConfigService_ConfigChanged;
            _eventsSubscribed = false;
        }

        private void ConfigService_ConfigChanged(object sender, AppConfig cfg)
        {
            _ = sender;
            _ = cfg;
            RequestRefresh();
        }

        private void MainWindow_AutoTriggeredNotified(string traceId, string machineCode, string prompt)
        {
            _ = traceId;
            _ = machineCode;
            _ = prompt;
            RequestRefresh();
        }

        private void MainWindow_AutoAcceptedNotified(string traceId)
        {
            _ = traceId;
            RequestRefresh();
        }

        private void MainWindow_AutoRejectedNotified(string traceId, string reason)
        {
            _ = traceId;
            _ = reason;
            RequestRefresh();
        }

        private void MainWindow_AutoDispatchFailedNotified(string traceId, string message)
        {
            _ = traceId;
            _ = message;
            RequestRefresh();
        }

        private void MainWindow_AutoWorkflowStartedNotified(string traceId, string workflowRunId, string taskId)
        {
            _ = traceId;
            _ = workflowRunId;
            _ = taskId;
            RequestRefresh();
        }

        private void MainWindow_AutoNodeStartedNotified(string traceId, string title, string nodeType)
        {
            _ = traceId;
            _ = title;
            _ = nodeType;
            RequestRefresh();
        }

        private void MainWindow_AutoNodeFinishedNotified(string traceId, string title, string nodeType, double? elapsedSeconds, string previewText)
        {
            _ = traceId;
            _ = title;
            _ = nodeType;
            _ = elapsedSeconds;
            _ = previewText;
            RequestRefresh();
        }

        private void MainWindow_AutoWorkflowFinishedNotified(string traceId, bool succeeded, string finalText)
        {
            _ = traceId;
            _ = succeeded;
            _ = finalText;
            RequestRefresh();
        }

        private void RequestRefresh()
        {
            if (_refreshScheduled)
            {
                _refreshPending = true;
                return;
            }

            _refreshScheduled = true;
            _ = Dispatcher.BeginInvoke(new Action(async () =>
            {
                try
                {
                    await RefreshViewAsync();
                }
                finally
                {
                    _refreshScheduled = false;
                }
            }));
        }

        private void BtnShowRecentRecords_Click(object sender, RoutedEventArgs e)
        {
            SetRecordTab(showArchivedRecords: false);
        }

        private void BtnShowArchivedRecords_Click(object sender, RoutedEventArgs e)
        {
            SetRecordTab(showArchivedRecords: true);
        }

        private void BtnJumpToToday_Click(object sender, RoutedEventArgs e)
        {
            SelectedRecordDate = DateTime.Today;
        }

        private void SetRecordTab(bool showArchivedRecords)
        {
            if (_showArchivedRecords == showArchivedRecords)
            {
                return;
            }

            _showArchivedRecords = showArchivedRecords;
            OnPropertyChanged(nameof(IsRecentRecordsTabActive));
            OnPropertyChanged(nameof(IsArchivedRecordsTabActive));
        }

        private async void TraceRecordButton_Click(object sender, RoutedEventArgs e)
        {
            if (!(sender is FrameworkElement element))
            {
                return;
            }

            var recordKey = element.Tag as string;
            if (string.IsNullOrWhiteSpace(recordKey))
            {
                return;
            }

            var record = ResolveSummaryCsvRecordByKey(recordKey);
            if (record == null)
            {
                MainWindow.PostProgramInfo("[ExceptionDiagnosis] 打开记录失败：未找到对应 CSV 记录。", "warn");
                return;
            }

            var dialog = new ExceptionDiagnosisRecordWindow(BuildRecordDialogViewModel(record))
            {
                Owner = Window.GetWindow(this)
            };

            if (dialog.ShowDialog() == true)
            {
                var saved = AutoClearAlarmAudit.SaveSummaryCsvRecord(
                    dialog.ViewModel.CsvPathText,
                    record.RowIndex,
                    record.TriggerTimeText,
                    record.AlarmContent,
                    dialog.ViewModel.PhenomenonText,
                    dialog.ViewModel.ManualCountermeasureText);

                if (!saved)
                {
                    MainWindow.PostProgramInfo("[ExceptionDiagnosis] 保存失败：未找到对应 CSV 行。", "warn");
                    return;
                }

                MainWindow.PostProgramInfo("[ExceptionDiagnosis] 已保存到本地 CSV。", "ok");
                await RefreshViewAsync();
            }
        }

        private bool SetField<T>(ref T field, T value, [CallerMemberName] string propertyName = null)
        {
            if (EqualityComparer<T>.Default.Equals(field, value))
            {
                return false;
            }

            field = value;
            OnPropertyChanged(propertyName);
            return true;
        }

        private void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        public sealed class AutoTraceListItem
        {
            public string RecordKey { get; set; } = string.Empty;
            public string StatusText { get; set; } = string.Empty;
            public string StatusLevel { get; set; } = "info";
            public string StartedAtText { get; set; } = string.Empty;
            public string TitleText { get; set; } = string.Empty;
            public string SummaryText { get; set; } = string.Empty;
        }

        public sealed class CompactSequenceItem
        {
            public string IndexText { get; set; } = string.Empty;
            public string Title { get; set; } = string.Empty;
        }

        private sealed class RefreshPayload
        {
            public List<AutoTraceSnapshot> Snapshots { get; set; } = new List<AutoTraceSnapshot>();
            public List<AutoClearAlarmAudit.SummaryCsvRecord> CsvRecords { get; set; } =
                new List<AutoClearAlarmAudit.SummaryCsvRecord>();
        }

        private sealed class AutoTraceSnapshot
        {
            public string TraceId { get; set; } = string.Empty;
            public string Status { get; set; } = string.Empty;
            public string FinalReply { get; set; } = string.Empty;
            public DateTime StartedAt { get; set; }
            public DateTime LastUpdatedAt { get; set; }
            public DateTime? FinalizedAt { get; set; }
            public bool ClearMachineAlarmsCalled { get; set; }
            public List<JObject> McpToolCalls { get; } = new List<JObject>();
            public List<JObject> NodeExecutions { get; } = new List<JObject>();
        }
    }
}
