using EW_Assistant.Services;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace EW_Assistant.Views
{
    /// <summary>
    /// 本地路由入口页：先调用 Brain workflow，再由本地路由层选择 executor workflow。
    /// </summary>
    public partial class UiRuntimeView : UserControl, INotifyPropertyChanged
    {
        private const string DefaultDifyGoal =
            "进入D盘";
        private const int StopRequestGracePeriodMs = 2000;
        private string _difyGoal = DefaultDifyGoal;
        private string _difyWorkflowId = string.Empty;
        private string _difyVisionDelaySecondsText = "2";
        private string _difyVisionStatus = "等待任务";
        private string _visionPointStatus = "等待日志";
        private string _latestResponseJson =
            "暂无日志";
        private bool _difyVisionRunning;
        private bool _difyVisionStopRequested;
        private CancellationTokenSource _difyVisionRunCts;
        private string _currentRouteTraceId = string.Empty;
        private string _currentExecutorApiKey = string.Empty;
        private string _currentWorkflowRunId = string.Empty;
        private string _currentWorkflowTaskId = string.Empty;
        private readonly List<UiCoarseVisionWorkflowStreamEvent> _workflowEvents = new List<UiCoarseVisionWorkflowStreamEvent>();

        public UiRuntimeView()
        {
            InitializeComponent();
            DataContext = this;
            Unloaded += UiRuntimeView_Unloaded;
        }

        public event PropertyChangedEventHandler PropertyChanged;

        public string DifyGoal
        {
            get => _difyGoal;
            set => SetField(ref _difyGoal, value);
        }

        public string DifyWorkflowId
        {
            get => _difyWorkflowId;
            set => SetField(ref _difyWorkflowId, value);
        }

        public string DifyVisionDelaySecondsText
        {
            get => _difyVisionDelaySecondsText;
            set => SetField(ref _difyVisionDelaySecondsText, value);
        }

        public string DifyVisionStatus
        {
            get => _difyVisionStatus;
            set => SetField(ref _difyVisionStatus, value);
        }

        public string VisionPointStatus
        {
            get => _visionPointStatus;
            set => SetField(ref _visionPointStatus, value);
        }

        public string LatestResponseJson
        {
            get => _latestResponseJson;
            set => SetField(ref _latestResponseJson, value);
        }

        public string CurrentRouteTraceId => _currentRouteTraceId;

        public string CurrentWorkflowRunId => _currentWorkflowRunId;

        public string CurrentWorkflowTaskId => _currentWorkflowTaskId;

        public bool CanStartDifyWorkflow => !_difyVisionRunning && !_difyVisionStopRequested;

        public bool CanStopDifyWorkflow => _difyVisionRunning && !_difyVisionStopRequested;

        private void BtnCopyCurrentRouteTraceId_Click(object sender, RoutedEventArgs e)
        {
            CopyToClipboard(_currentRouteTraceId, "RouteTraceId");
        }

        private void BtnCopyCurrentWorkflowRunId_Click(object sender, RoutedEventArgs e)
        {
            CopyToClipboard(_currentWorkflowRunId, "WorkflowRunId");
        }

        private void BtnCopyCurrentWorkflowTaskId_Click(object sender, RoutedEventArgs e)
        {
            CopyToClipboard(_currentWorkflowTaskId, "TaskId");
        }

        private void BtnCopyLatestResponseJson_Click(object sender, RoutedEventArgs e)
        {
            CopyToClipboard(_latestResponseJson, "日志内容");
        }

        private void BtnClearLatestResponseJson_Click(object sender, RoutedEventArgs e)
        {
            LatestResponseJson = "暂无日志";
            if (!_difyVisionRunning)
                VisionPointStatus = "等待日志";
        }

        private async void BtnRunDifyCoarseVision_Click(object sender, RoutedEventArgs e)
        {
            if (_difyVisionRunning)
            {
                MainWindow.PostProgramInfo("[UiTaskFlow] 本地路由任务正在执行，请稍候。", "warn");
                return;
            }

            if (string.IsNullOrWhiteSpace(DifyGoal))
            {
                MainWindow.PostProgramInfo("[UiTaskFlow] 请先填写目标。", "warn");
                return;
            }

            if (string.IsNullOrWhiteSpace(DifyWorkflowId))
            {
                DifyVisionStatus = "请先填写 Brain WorkflowId。";
                MainWindow.PostProgramInfo("[UiTaskFlow] 请先填写 Brain WorkflowId。", "warn");
                return;
            }

            try
            {
                if (!TryParseDelaySeconds(DifyVisionDelaySecondsText, 120, out var delaySeconds, out var delayError))
                {
                    DifyVisionStatus = delayError;
                    MainWindow.PostProgramInfo("[UiTaskFlow] " + delayError, "warn");
                    return;
                }

                ResetCurrentTracking();
                SetDifyVisionStopRequested(false);
                _difyVisionRunCts?.Dispose();
                _difyVisionRunCts = new CancellationTokenSource();
                var runToken = _difyVisionRunCts.Token;
                SetDifyVisionRunning(true);
                _currentRouteTraceId = AgentControlValueHelper.CreateRouteTraceId();
                RaiseTrackingChanged();

                if (delaySeconds > 0)
                {
                    for (var remaining = delaySeconds; remaining > 0; remaining--)
                    {
                        DifyVisionStatus = $"{remaining} 秒后启动本地路由任务，请切到目标界面。";
                        await Task.Delay(1000, runToken).ConfigureAwait(true);
                    }
                }

                DifyVisionStatus = "正在调用 Brain workflow，并由本地路由层决定是否启动 executor...";
                ResetWorkflowEventLog();
                var result = await UiTaskRouterService.Instance.RunStreamingAsync(
                    new UiTaskRouteRequest
                    {
                        Goal = DifyGoal,
                        BrainWorkflowId = DifyWorkflowId.Trim(),
                        RouteTraceId = _currentRouteTraceId
                    },
                    HandleRouteDispatchAsync,
                    HandleWorkflowStreamEventAsync,
                    runToken).ConfigureAwait(true);

                UpdateCurrentTracking(result);
                if (_difyVisionStopRequested)
                {
                    LatestResponseJson = BuildRouteWorkflowOutput(result, _workflowEvents, "已停止");
                    DifyVisionStatus = "已请求停止当前本地路由任务。";
                    VisionPointStatus = "当前任务已停止。";
                    MainWindow.PostProgramInfo("[UiTaskFlow] 本地路由任务已停止。", "warn");
                }
                else
                {
                    LatestResponseJson = BuildRouteWorkflowOutput(result, _workflowEvents);
                    ApplyRouteResult(result);
                    if (string.Equals(result.FinalDecision, "run_executor", StringComparison.OrdinalIgnoreCase))
                    {
                        if (result.ExecutorResult?.Succeeded == true)
                        {
                            var workflowSummary = UiWorkflowTraceFormatter.TryExtractWorkflowSummary(result.ExecutorResult);
                            DifyVisionStatus = string.IsNullOrWhiteSpace(workflowSummary)
                                ? "本地路由已完成：executor 已返回结果。"
                                : "本地路由已完成：" + workflowSummary;
                            MainWindow.PostProgramInfo("[UiTaskFlow] 本地路由已完成，executor 返回成功。", "ok");
                        }
                        else
                        {
                            var error = AgentControlValueHelper.SafeValue(result.ErrorMessage ?? result.ExecutorResult?.ErrorMessage);
                            DifyVisionStatus = "本地路由调用 executor 失败：" + error;
                            MainWindow.PostProgramInfo("[UiTaskFlow] 本地路由调用 executor 失败：" + error, "warn");
                        }
                    }
                    else if (string.Equals(result.FinalDecision, "reply_direct", StringComparison.OrdinalIgnoreCase))
                    {
                        DifyVisionStatus = "Brain 已直接回复：" + AgentControlValueHelper.SafeValue(result.FinalReply);
                        MainWindow.PostProgramInfo("[UiTaskFlow] Brain 已直接回复，无需进入 executor。", "ok");
                    }
                    else if (string.Equals(result.FinalDecision, "reject", StringComparison.OrdinalIgnoreCase))
                    {
                        DifyVisionStatus = "Brain 拒绝继续执行：" + AgentControlValueHelper.SafeValue(result.FinalReply);
                        MainWindow.PostProgramInfo("[UiTaskFlow] Brain 判定该请求不适合直接执行。", "warn");
                    }
                    else
                    {
                        DifyVisionStatus = "Brain 需要人工补充信息：" + AgentControlValueHelper.SafeValue(result.FinalReply);
                        MainWindow.PostProgramInfo("[UiTaskFlow] Brain 需要人工补充信息。", "warn");
                    }
                }
            }
            catch (OperationCanceledException) when (_difyVisionStopRequested)
            {
                LatestResponseJson = BuildStoppedRouteOutput();
                DifyVisionStatus = "已停止当前本地路由任务。";
                VisionPointStatus = "当前任务已停止。";
                MainWindow.PostProgramInfo("[UiTaskFlow] 已停止当前本地路由任务。", "warn");
            }
            catch (OperationCanceledException)
            {
                DifyVisionStatus = "本地路由监听已取消。";
                MainWindow.PostProgramInfo("[UiTaskFlow] 本地路由监听已取消。", "warn");
            }
            catch (Exception ex)
            {
                DifyVisionStatus = "本地路由任务异常：" + ex.Message;
                LatestResponseJson = BuildExceptionOutput("本地路由任务", ex.Message);
                MainWindow.PostProgramInfo("[UiTaskFlow] 本地路由任务异常：" + ex.Message, "error");
            }
            finally
            {
                _difyVisionRunCts?.Dispose();
                _difyVisionRunCts = null;
                ResetCurrentTracking();
                SetDifyVisionRunning(false);
                SetDifyVisionStopRequested(false);
            }
        }

        private async void BtnStopDifyCoarseVision_Click(object sender, RoutedEventArgs e)
        {
            if (!_difyVisionRunning || _difyVisionStopRequested)
                return;

            SetDifyVisionStopRequested(true);
            VisionPointStatus = "正在停止当前任务...";
            MainWindow.PostProgramInfo("[UiTaskFlow] 正在请求停止本地路由任务。", "warn");
            var cancelImmediately = true;

            try
            {
                if (!string.IsNullOrWhiteSpace(_currentWorkflowTaskId))
                {
                    using var stopCts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                    await UiTaskRouterService.Instance
                        .StopExecutorAsync(_currentWorkflowTaskId, _currentExecutorApiKey, stopCts.Token)
                        .ConfigureAwait(true);

                    cancelImmediately = false;
                    DifyVisionStatus = $"已向 executor 提交停止请求，等待平台结束当前任务，taskId={_currentWorkflowTaskId}。";
                    MainWindow.PostProgramInfo("[UiTaskFlow] 已向 executor 提交停止请求，等待平台结束，taskId=" + _currentWorkflowTaskId + "。", "warn");
                    ScheduleForcedStreamingCancellation();
                }
                else
                {
                    DifyVisionStatus = "当前尚未进入 executor，先停止本地等待。";
                    MainWindow.PostProgramInfo("[UiTaskFlow] 当前尚未进入 executor，先停止本地等待。", "warn");
                }
            }
            catch (Exception ex)
            {
                DifyVisionStatus = "停止请求失败，将中断本地流式连接：" + ex.Message;
                MainWindow.PostProgramInfo("[UiTaskFlow] 停止请求失败，将中断本地流式连接：" + ex.Message, "warn");
            }
            finally
            {
                if (cancelImmediately)
                {
                    try
                    {
                        _difyVisionRunCts?.Cancel();
                    }
                    catch
                    {
                        // 取消失败不阻断 UI 收尾
                    }
                }
            }
        }

        private void ApplyRouteResult(UiTaskRouteResult result)
        {
            if (result?.ExecutorResult != null)
            {
                var summary = UiWorkflowTraceFormatter.TryExtractWorkflowSummary(result.ExecutorResult);
                VisionPointStatus = string.IsNullOrWhiteSpace(summary)
                    ? (result.ExecutorResult.Succeeded
                        ? "executor 已返回结果，详见右侧日志。"
                        : "executor 未返回可识别摘要，请查看右侧日志。")
                    : summary;
                return;
            }

            VisionPointStatus = string.IsNullOrWhiteSpace(result?.FinalReply)
                ? "Brain 已返回路由结果。"
                : result.FinalReply;
        }

        private void ResetWorkflowEventLog()
        {
            _workflowEvents.Clear();
            LatestResponseJson = BuildWorkflowLiveTraceOutput(_workflowEvents);
            VisionPointStatus = "等待 Brain 路由";
        }

        private async Task HandleWorkflowStreamEventAsync(UiCoarseVisionWorkflowStreamEvent evt)
        {
            await RunOnUiAsync(() =>
            {
                var snapshot = UiWorkflowTraceFormatter.CloneEvent(evt);
                if (snapshot != null)
                {
                    UpdateCurrentWorkflowTracking(snapshot);
                    _workflowEvents.Add(snapshot);
                    LatestResponseJson = BuildWorkflowLiveTraceOutput(_workflowEvents);
                    var statusLine = UiWorkflowTraceFormatter.BuildWorkflowStatusLine(snapshot);
                    if (!string.IsNullOrWhiteSpace(statusLine))
                        VisionPointStatus = statusLine;
                }
            }).ConfigureAwait(false);
        }

        private async Task HandleRouteDispatchAsync(UiTaskRouteDispatchInfo info)
        {
            await RunOnUiAsync(() =>
            {
                if (info == null)
                    return;

                if (!string.IsNullOrWhiteSpace(info.RouteTraceId))
                    _currentRouteTraceId = info.RouteTraceId.Trim();
                _currentExecutorApiKey = info.ExecutorApiKey ?? string.Empty;
                RaiseTrackingChanged();

                var executorSummary = string.Join(" | ", new[]
                {
                    string.IsNullOrWhiteSpace(info.ExecutorKey) ? string.Empty : "executor=" + info.ExecutorKey.Trim(),
                    string.IsNullOrWhiteSpace(info.ExecutorWorkflowId) ? string.Empty : "workflowId=" + info.ExecutorWorkflowId.Trim(),
                    string.IsNullOrWhiteSpace(info.CommandCatalogMode) ? string.Empty : "catalog=" + info.CommandCatalogMode.Trim()
                }.Where(x => !string.IsNullOrWhiteSpace(x)));

                if (!string.IsNullOrWhiteSpace(executorSummary))
                    DifyVisionStatus = "Brain 已完成路由，正在启动 executor：" + executorSummary;
            }).ConfigureAwait(false);
        }

        private static string BuildRouteWorkflowOutput(
            UiTaskRouteResult result,
            IEnumerable<UiCoarseVisionWorkflowStreamEvent> events,
            string resultLabel = null)
        {
            var eventList = events == null
                ? new List<UiCoarseVisionWorkflowStreamEvent>()
                : events.Where(x => x != null).ToList();
            var roundLines = UiWorkflowTraceFormatter.BuildWorkflowRoundLines(eventList);
            var executorResult = result?.ExecutorResult;
            var sb = new StringBuilder();
            sb.AppendLine($"时间：{DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine("阶段：本地路由层（Brain -> Executor）");
            sb.AppendLine("结果：" + (string.IsNullOrWhiteSpace(resultLabel)
                ? (result?.Succeeded == true ? "成功" : "失败")
                : resultLabel));
            sb.AppendLine();
            sb.AppendLine("摘要");
            sb.AppendLine("----------------------------------------");
            AppendKeyValue(sb, "RouteTraceId", result?.RouteTraceId, showIfEmpty: true);
            AppendKeyValue(sb, "Brain 决策", result?.BrainResult?.Decision, showIfEmpty: true);
            AppendKeyValue(sb, "Brain 回复", result?.FinalReply, showIfEmpty: true);
            AppendKeyValue(sb, "Brain 原因", result?.BrainResult?.Reason, showIfEmpty: true);
            AppendKeyValue(sb, "Brain WorkflowRunId", result?.BrainResult?.WorkflowRunId, showIfEmpty: true);
            AppendKeyValue(sb, "Brain TaskId", result?.BrainResult?.TaskId, showIfEmpty: true);
            AppendKeyValue(sb, "ExecutorKey", result?.ExecutorDescriptor?.Key, showIfEmpty: true);
            AppendKeyValue(sb, "ExecutorWorkflowId", result?.ExecutorDescriptor?.WorkflowId, showIfEmpty: true);
            AppendKeyValue(sb, "ExecutorGoal", executorResult?.Goal ?? result?.BrainResult?.ExecutorGoal, showIfEmpty: true);
            AppendKeyValue(sb, "CommandCatalogMode", executorResult?.CommandCatalogMode ?? result?.BrainResult?.CommandCatalogMode, showIfEmpty: true);
            AppendKeyValue(sb, "CommandCatalogVersion", UiWorkflowTraceFormatter.TryExtractCommandCatalogVersion(executorResult?.CommandCatalogJson), showIfEmpty: true);
            AppendKeyValue(sb, "ExecutorWorkflowRunId", executorResult?.WorkflowRunId, showIfEmpty: true);
            AppendKeyValue(sb, "ExecutorTaskId", executorResult?.TaskId, showIfEmpty: true);
            AppendKeyValue(sb, "任务结果", UiWorkflowTraceFormatter.TryExtractWorkflowSummary(executorResult), showIfEmpty: true);
            AppendKeyValue(sb, "最后一步结果", UiWorkflowTraceFormatter.TryExtractLastResultSummary(executorResult), showIfEmpty: true);
            AppendKeyValue(sb, "错误信息", result?.ErrorMessage ?? executorResult?.ErrorMessage, showIfEmpty: true);

            if (roundLines.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("每轮判定");
                sb.AppendLine("----------------------------------------");
                foreach (var line in roundLines)
                    sb.AppendLine(line);
            }

            return sb.ToString().TrimEnd();
        }

        private static string BuildWorkflowLiveTraceOutput(IEnumerable<UiCoarseVisionWorkflowStreamEvent> events)
        {
            var eventList = events == null
                ? new List<UiCoarseVisionWorkflowStreamEvent>()
                : events.Where(x => x != null).ToList();
            var roundLines = UiWorkflowTraceFormatter.BuildWorkflowRoundLines(eventList);
            var sb = new StringBuilder();
            sb.AppendLine($"时间：{DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine("阶段：本地路由层（实时）");
            sb.AppendLine("结果：执行中");
            sb.AppendLine();
            sb.AppendLine("每轮判定");
            sb.AppendLine("----------------------------------------");

            if (roundLines.Count > 0)
            {
                foreach (var line in roundLines)
                    sb.AppendLine(line);
            }
            else
            {
                sb.AppendLine("等待 Brain 路由...");
            }

            return sb.ToString().TrimEnd();
        }

        private string BuildStoppedRouteOutput()
        {
            var sb = new StringBuilder();
            sb.AppendLine($"时间：{DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine("阶段：本地路由层（Brain -> Executor）");
            sb.AppendLine("结果：已停止");
            sb.AppendLine();
            sb.AppendLine("摘要");
            sb.AppendLine("----------------------------------------");
            AppendKeyValue(sb, "RouteTraceId", _currentRouteTraceId, showIfEmpty: true);
            AppendKeyValue(sb, "Goal", DifyGoal, showIfEmpty: true);
            AppendKeyValue(sb, "BrainWorkflowId", DifyWorkflowId, showIfEmpty: true);
            AppendKeyValue(sb, "ExecutorWorkflowRunId", _currentWorkflowRunId, showIfEmpty: true);
            AppendKeyValue(sb, "ExecutorTaskId", _currentWorkflowTaskId, showIfEmpty: true);
            AppendKeyValue(sb, "说明", "用户手动停止了当前任务。", showIfEmpty: true);
            return sb.ToString().TrimEnd();
        }

        private static Task RunOnUiAsync(Action action)
        {
            if (action == null)
                return Task.CompletedTask;

            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher == null || dispatcher.CheckAccess())
            {
                action();
                return Task.CompletedTask;
            }

            return dispatcher.InvokeAsync(action).Task;
        }

        private static string BuildExceptionOutput(string stage, string message)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"时间：{DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine($"阶段：{stage}");
            sb.AppendLine("结果：发生异常");
            sb.AppendLine();
            sb.AppendLine("摘要");
            sb.AppendLine("----------------------------------------");
            sb.AppendLine("异常信息：" + NormalizeSingleLine(message));
            return sb.ToString().TrimEnd();
        }

        private static void AppendKeyValue(StringBuilder sb, string label, string value, bool showIfEmpty = false)
        {
            var normalized = NormalizeSingleLine(value);
            if (!showIfEmpty && string.IsNullOrWhiteSpace(normalized))
                return;

            sb.AppendLine(label + "：" + SafeText(normalized));
        }

        private static string NormalizeSingleLine(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;

            return value
                .Replace("\r", " ")
                .Replace("\n", " / ")
                .Trim();
        }

        private static string SafeText(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? "-" : value;
        }

        private static bool TryParseDelaySeconds(string raw, int maxSeconds, out int seconds, out string error)
        {
            seconds = 0;
            error = string.Empty;

            if (string.IsNullOrWhiteSpace(raw))
                return true;

            if (!int.TryParse(raw.Trim(), out var parsed))
            {
                error = "延迟触发秒数必须是整数。";
                return false;
            }

            if (parsed < 0 || parsed > maxSeconds)
            {
                error = $"延迟触发秒数需在 0 到 {maxSeconds} 之间。";
                return false;
            }

            seconds = parsed;
            return true;
        }

        private void UpdateCurrentWorkflowTracking(UiCoarseVisionWorkflowStreamEvent evt)
        {
            if (evt == null)
                return;

            if (!string.IsNullOrWhiteSpace(evt.WorkflowRunId))
                _currentWorkflowRunId = evt.WorkflowRunId.Trim();
            if (!string.IsNullOrWhiteSpace(evt.TaskId))
                _currentWorkflowTaskId = evt.TaskId.Trim();
            RaiseTrackingChanged();
        }

        private void UpdateCurrentWorkflowTracking(UiCoarseVisionWorkflowResult result)
        {
            if (result == null)
                return;

            if (!string.IsNullOrWhiteSpace(result.WorkflowRunId))
                _currentWorkflowRunId = result.WorkflowRunId.Trim();
            if (!string.IsNullOrWhiteSpace(result.TaskId))
                _currentWorkflowTaskId = result.TaskId.Trim();
            RaiseTrackingChanged();
        }

        private void UpdateCurrentTracking(UiTaskRouteResult result)
        {
            if (result == null)
                return;

            if (!string.IsNullOrWhiteSpace(result.RouteTraceId))
                _currentRouteTraceId = result.RouteTraceId.Trim();
            _currentExecutorApiKey = result.ExecutorDescriptor?.ApiKey ?? string.Empty;

            UpdateCurrentWorkflowTracking(result.ExecutorResult);
            RaiseTrackingChanged();
        }

        private void ResetCurrentTracking()
        {
            _currentRouteTraceId = string.Empty;
            _currentExecutorApiKey = string.Empty;
            _currentWorkflowRunId = string.Empty;
            _currentWorkflowTaskId = string.Empty;
            RaiseTrackingChanged();
        }

        private void RaiseTrackingChanged()
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CurrentRouteTraceId)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CurrentWorkflowRunId)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CurrentWorkflowTaskId)));
        }

        private void SetDifyVisionRunning(bool value)
        {
            if (_difyVisionRunning == value)
                return;

            _difyVisionRunning = value;
            RaiseDifyVisionCommandStateChanged();
        }

        private void SetDifyVisionStopRequested(bool value)
        {
            if (_difyVisionStopRequested == value)
                return;

            _difyVisionStopRequested = value;
            RaiseDifyVisionCommandStateChanged();
        }

        private void RaiseDifyVisionCommandStateChanged()
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanStartDifyWorkflow)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanStopDifyWorkflow)));
        }

        private void ScheduleForcedStreamingCancellation()
        {
            var cts = _difyVisionRunCts;
            if (cts == null)
                return;

            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(StopRequestGracePeriodMs).ConfigureAwait(false);
                }
                catch
                {
                    return;
                }

                if (!_difyVisionRunning || !_difyVisionStopRequested || !ReferenceEquals(_difyVisionRunCts, cts))
                    return;

                await RunOnUiAsync(() =>
                {
                    if (!_difyVisionRunning || !_difyVisionStopRequested || !ReferenceEquals(_difyVisionRunCts, cts))
                        return;

                    DifyVisionStatus = "停止请求已提交，但平台未在 2 秒内结束任务，正在中断本地流式连接。";
                    MainWindow.PostProgramInfo("[UiTaskFlow] 停止请求已提交，但平台 2 秒内未结束任务，改为中断本地流式连接。", "warn");
                    try
                    {
                        cts.Cancel();
                    }
                    catch
                    {
                        // 取消失败不阻断 UI 收尾
                    }
                }).ConfigureAwait(false);
            });
        }

        private void UiRuntimeView_Unloaded(object sender, RoutedEventArgs e)
        {
            try
            {
                _difyVisionRunCts?.Cancel();
            }
            catch
            {
                // 卸载时仅做本地收尾
            }

            _difyVisionRunCts?.Dispose();
            _difyVisionRunCts = null;
        }

        private bool SetField<T>(ref T field, T value, [CallerMemberName] string propertyName = null)
        {
            if (EqualityComparer<T>.Default.Equals(field, value))
                return false;

            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
            return true;
        }

        private static void CopyToClipboard(string value, string label)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(value) || string.Equals(value.Trim(), "暂无日志", StringComparison.Ordinal))
                {
                    MainWindow.PostProgramInfo($"[UiTaskFlow] 当前没有可复制的{label}。", "warn");
                    return;
                }

                Clipboard.SetText(value);
                MainWindow.PostProgramInfo($"[UiTaskFlow] 已复制{label}。", "info");
            }
            catch (Exception ex)
            {
                MainWindow.PostProgramInfo($"[UiTaskFlow] 复制{label}失败：{ex.Message}", "error");
            }
        }

    }
}
