using EW_Assistant.Services;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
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
    /// 多轮任务流入口页：本地只负责触发 workflow，由 Dify 内部获取图片并执行多轮流程。
    /// </summary>
    public partial class UiRuntimeView : UserControl, INotifyPropertyChanged
    {
        private const string DefaultDifyGoal =
            "进入D盘";
        private const int StopRequestGracePeriodMs = 2000;
        private string _sessionSummary = "当前入口只负责触发 workflow；首帧截图、执行后截图与验收截图都由 Dify 内部 HTTP 节点获取。";
        private string _difyGoal = DefaultDifyGoal;
        private string _difyWorkflowId = string.Empty;
        private string _difyVisionDelaySecondsText = "2";
        private string _difyVisionStatus = "本地不再上传图片；启动后由 Dify workflow 自行截图、决策、执行和验收。";
        private string _visionPointStatus = "等待 workflow 返回最终状态、步数和原因摘要。";
        private string _latestResponseJson =
            "尚未启动多轮任务流。\r\n\r\n点击“启动多轮任务流”后，这里会实时显示基础进度和每一轮 LLM 判定结果。";
        private bool _keepDebugWindowTopmost;
        private UiRuntimeDebugWindow _debugWindow;
        private bool _difyVisionRunning;
        private bool _difyVisionStopRequested;
        private CancellationTokenSource _difyVisionRunCts;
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

        public string SessionSummary
        {
            get => _sessionSummary;
            set => SetField(ref _sessionSummary, value);
        }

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

        public bool KeepDebugWindowTopmost
        {
            get => _keepDebugWindowTopmost;
            set
            {
                if (SetField(ref _keepDebugWindowTopmost, value) && _debugWindow != null)
                    _debugWindow.Topmost = value;
            }
        }

        public bool CanStartDifyWorkflow => !_difyVisionRunning && !_difyVisionStopRequested;

        public bool CanStopDifyWorkflow => _difyVisionRunning && !_difyVisionStopRequested;

        public void OpenDebugWindow()
        {
            ShowDebugWindow(activate: true);
        }

        private async void BtnRunDifyCoarseVision_Click(object sender, RoutedEventArgs e)
        {
            if (_difyVisionRunning)
            {
                MainWindow.PostProgramInfo("[UiTaskFlow] 多轮任务流 workflow 正在执行，请稍候。", "warn");
                return;
            }

            if (string.IsNullOrWhiteSpace(DifyGoal))
            {
                MainWindow.PostProgramInfo("[UiTaskFlow] 请先填写目标。", "warn");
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

                ResetCurrentWorkflowTracking();
                SetDifyVisionStopRequested(false);
                _difyVisionRunCts?.Dispose();
                _difyVisionRunCts = new CancellationTokenSource();
                var runToken = _difyVisionRunCts.Token;
                SetDifyVisionRunning(true);

                if (delaySeconds > 0)
                {
                    for (var remaining = delaySeconds; remaining > 0; remaining--)
                    {
                        DifyVisionStatus = $"{remaining} 秒后启动多轮任务流，请切到目标界面。";
                        await Task.Delay(1000, runToken).ConfigureAwait(true);
                    }
                }

                DifyVisionStatus = "正在启动 Dify 多轮任务流 workflow（图片由 workflow 内部获取）...";
                ResetWorkflowEventLog();
                var result = await UiCoarseVisionWorkflowService.Instance.RunStreamingAsync(
                    new UiCoarseVisionWorkflowRequest
                    {
                        Goal = DifyGoal,
                        WorkflowId = string.IsNullOrWhiteSpace(DifyWorkflowId) ? null : DifyWorkflowId.Trim(),
                        CommandCatalogMode = "grounded_light_compact"
                    },
                    HandleWorkflowStreamEventAsync,
                    runToken).ConfigureAwait(true);

                UpdateCurrentWorkflowTracking(result);
                if (_difyVisionStopRequested)
                {
                    LatestResponseJson = BuildVisionWorkflowOutput(result, _workflowEvents, "已停止");
                    DifyVisionStatus = "已请求停止当前多轮任务流。";
                    VisionPointStatus = "循环任务已停止。";
                    MainWindow.PostProgramInfo("[UiTaskFlow] 多轮任务流已停止。", "warn");
                }
                else
                {
                    LatestResponseJson = BuildVisionWorkflowOutput(result, _workflowEvents);
                    ApplyWorkflowResult(result);
                    if (result.Succeeded)
                    {
                        var workflowSummary = TryExtractWorkflowSummary(result);
                        DifyVisionStatus = string.IsNullOrWhiteSpace(workflowSummary)
                            ? "Dify 多轮任务流 workflow 已返回结果。"
                            : "Dify 多轮任务流 workflow 已返回：" + workflowSummary;
                        MainWindow.PostProgramInfo("[UiTaskFlow] 多轮任务流 workflow 返回成功。", "ok");
                    }
                    else
                    {
                        DifyVisionStatus = "Dify 多轮任务流 workflow 失败：" + SafeValue(result.ErrorMessage);
                        MainWindow.PostProgramInfo("[UiTaskFlow] 多轮任务流 workflow 失败：" + SafeValue(result.ErrorMessage), "warn");
                    }
                }
            }
            catch (OperationCanceledException) when (_difyVisionStopRequested)
            {
                var stoppedResult = BuildStoppedWorkflowResult();
                LatestResponseJson = BuildVisionWorkflowOutput(stoppedResult, _workflowEvents, "已停止");
                DifyVisionStatus = "已停止当前多轮任务流。";
                VisionPointStatus = "循环任务已停止。";
                MainWindow.PostProgramInfo("[UiTaskFlow] 已停止当前多轮任务流。", "warn");
            }
            catch (OperationCanceledException)
            {
                DifyVisionStatus = "多轮任务流本地监听已取消。";
                MainWindow.PostProgramInfo("[UiTaskFlow] 多轮任务流本地监听已取消。", "warn");
            }
            catch (Exception ex)
            {
                DifyVisionStatus = "Dify 多轮任务流 workflow 异常：" + ex.Message;
                LatestResponseJson = BuildExceptionOutput("Dify 多轮任务流", ex.Message);
                MainWindow.PostProgramInfo("[UiTaskFlow] 多轮任务流 workflow 异常：" + ex.Message, "error");
            }
            finally
            {
                _difyVisionRunCts?.Dispose();
                _difyVisionRunCts = null;
                ResetCurrentWorkflowTracking();
                SetDifyVisionRunning(false);
                SetDifyVisionStopRequested(false);
            }
        }

        private async void BtnStopDifyCoarseVision_Click(object sender, RoutedEventArgs e)
        {
            if (!_difyVisionRunning || _difyVisionStopRequested)
                return;

            SetDifyVisionStopRequested(true);
            VisionPointStatus = "正在停止当前循环任务...";
            MainWindow.PostProgramInfo("[UiTaskFlow] 正在请求停止多轮任务流。", "warn");
            var cancelImmediately = true;

            try
            {
                if (!string.IsNullOrWhiteSpace(_currentWorkflowTaskId))
                {
                    using var stopCts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                    await UiCoarseVisionWorkflowService.Instance
                        .StopAsync(_currentWorkflowTaskId, stopCts.Token)
                        .ConfigureAwait(true);

                    cancelImmediately = false;
                    DifyVisionStatus = $"已向 Dify 提交停止请求，等待平台结束当前任务，taskId={_currentWorkflowTaskId}。";
                    MainWindow.PostProgramInfo("[UiTaskFlow] 已向 Dify 提交停止请求，等待平台结束，taskId=" + _currentWorkflowTaskId + "。", "warn");
                    ScheduleForcedStreamingCancellation();
                }
                else
                {
                    DifyVisionStatus = "当前尚未拿到 taskId，先停止本地等待/流式连接。";
                    MainWindow.PostProgramInfo("[UiTaskFlow] 当前尚未拿到 taskId，先停止本地等待/流式连接。", "warn");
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

        private void ApplyWorkflowResult(UiCoarseVisionWorkflowResult result)
        {
            var summary = TryExtractWorkflowSummary(result);
            VisionPointStatus = string.IsNullOrWhiteSpace(summary)
                ? (result?.Succeeded == true
                    ? "多轮任务流已返回结果，详见调试窗。"
                    : "多轮任务流未返回可识别摘要，请查看调试窗。")
                : summary;
        }

        private void ResetWorkflowEventLog()
        {
            _workflowEvents.Clear();
            LatestResponseJson = BuildWorkflowLiveTraceOutput(_workflowEvents);
            VisionPointStatus = "多轮任务流已启动，等待第一轮判定结果。";
        }

        private async Task HandleWorkflowStreamEventAsync(UiCoarseVisionWorkflowStreamEvent evt)
        {
            await RunOnUiAsync(() =>
            {
                var snapshot = CloneWorkflowEvent(evt);
                if (snapshot != null)
                {
                    UpdateCurrentWorkflowTracking(snapshot);
                    _workflowEvents.Add(snapshot);
                    LatestResponseJson = BuildWorkflowLiveTraceOutput(_workflowEvents);
                    var statusLine = BuildWorkflowStatusLine(snapshot);
                    if (!string.IsNullOrWhiteSpace(statusLine))
                        VisionPointStatus = statusLine;
                }
            }).ConfigureAwait(false);
        }

        private static string BuildVisionWorkflowOutput(
            UiCoarseVisionWorkflowResult result,
            IEnumerable<UiCoarseVisionWorkflowStreamEvent> events,
            string resultLabel = null)
        {
            var eventList = events == null
                ? new List<UiCoarseVisionWorkflowStreamEvent>()
                : events.Where(x => x != null).ToList();
            var roundLines = BuildWorkflowRoundLines(eventList).ToList();
            var sb = new StringBuilder();
            sb.AppendLine($"时间：{DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine("阶段：Dify 多轮任务流");
            sb.AppendLine("结果：" + (string.IsNullOrWhiteSpace(resultLabel)
                ? (result?.Succeeded == true ? "成功" : "失败")
                : resultLabel));
            sb.AppendLine();
            sb.AppendLine("摘要");
            sb.AppendLine("----------------------------------------");
            AppendKeyValue(sb, "目标", result?.Goal);
            AppendKeyValue(sb, "图片来源", result?.ImageKind);
            AppendKeyValue(sb, "截图文件", result?.ImageFilePath);
            AppendKeyValue(sb, "WorkflowRunId", result?.WorkflowRunId);
            AppendKeyValue(sb, "TaskId", result?.TaskId);
            AppendKeyValue(sb, "CommandCatalogMode", result?.CommandCatalogMode, showIfEmpty: true);
            AppendKeyValue(sb, "CommandCatalogVersion", TryExtractCommandCatalogVersion(result?.CommandCatalogJson), showIfEmpty: true);
            AppendKeyValue(sb, "任务结果", TryExtractWorkflowSummary(result), showIfEmpty: true);
            AppendKeyValue(sb, "最后一步结果", TryExtractLastResultSummary(result), showIfEmpty: true);
            AppendKeyValue(sb, "错误信息", result?.ErrorMessage);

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
            var roundLines = BuildWorkflowRoundLines(eventList).ToList();
            var sb = new StringBuilder();
            sb.AppendLine($"时间：{DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine("阶段：Dify 多轮任务流（实时）");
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
                sb.AppendLine("等待第一轮 LLM 判定...");
            }

            return sb.ToString().TrimEnd();
        }

        private static UiCoarseVisionWorkflowStreamEvent CloneWorkflowEvent(UiCoarseVisionWorkflowStreamEvent evt)
        {
            if (evt == null)
                return null;

            return new UiCoarseVisionWorkflowStreamEvent
            {
                EventName = evt.EventName ?? string.Empty,
                WorkflowRunId = evt.WorkflowRunId ?? string.Empty,
                TaskId = evt.TaskId ?? string.Empty,
                NodeTitle = evt.NodeTitle ?? string.Empty,
                NodeType = evt.NodeType ?? string.Empty,
                Status = evt.Status ?? string.Empty,
                Data = evt.Data == null ? null : (evt.Data.DeepClone() as JObject),
                RawJson = evt.RawJson ?? string.Empty,
                LocalTimestamp = evt.LocalTimestamp
            };
        }

        private static string BuildWorkflowStatusLine(UiCoarseVisionWorkflowStreamEvent evt)
        {
            if (evt == null)
                return string.Empty;

            var eventName = NormalizeSingleLine(evt.EventName);
            var nodeTitle = NormalizeSingleLine(evt.NodeTitle);
            var time = FormatEventTime(evt);

            if (string.Equals(eventName, "node_finished", StringComparison.OrdinalIgnoreCase))
            {
                if (string.Equals(nodeTitle, "validate_output", StringComparison.OrdinalIgnoreCase))
                {
                    var round = ResolveRoundIndex(evt, 1);
                    var summary = TryExtractDecisionSummaryFromEvent(evt);
                    return string.IsNullOrWhiteSpace(summary)
                        ? $"[{time}] 第{round}轮判定已返回。"
                        : $"[{time}] 第{round}轮判定 | {summary}";
                }

                var executeSummary = TryExtractRuntimeCommandSummaryFromEvent(evt);
                if (!string.IsNullOrWhiteSpace(executeSummary))
                {
                    var round = ResolveRoundIndex(evt, 1);
                    return $"[{time}] 第{round}轮执行 | {executeSummary}";
                }
            }

            if (string.Equals(eventName, "workflow_finished", StringComparison.OrdinalIgnoreCase))
                return $"[{time}] workflow_finished | status={SafeText(NormalizeSingleLine(evt.Status))}";

            return string.Empty;
        }

        private UiCoarseVisionWorkflowResult BuildStoppedWorkflowResult()
        {
            return new UiCoarseVisionWorkflowResult
            {
                Succeeded = false,
                Goal = DifyGoal ?? string.Empty,
                WorkflowId = string.IsNullOrWhiteSpace(DifyWorkflowId) ? string.Empty : DifyWorkflowId.Trim(),
                WorkflowRunId = _currentWorkflowRunId ?? string.Empty,
                TaskId = _currentWorkflowTaskId ?? string.Empty,
                CommandCatalogMode = "grounded_light_compact",
                ErrorMessage = "用户手动停止了循环任务。",
                CompletedAtLocal = DateTime.Now
            };
        }

        private static string TryExtractWorkflowSummary(UiCoarseVisionWorkflowResult result)
        {
            if (result == null)
                return string.Empty;

            var outputs = result.Outputs;
            var status = TryGetOutputValue(outputs, "status", "final_status", "verification");
            var reason = TryGetOutputValue(outputs, "reason", "final_reason", "verification_reason");
            var steps = TryGetOutputValue(outputs, "steps", "step_index");
            var lastTarget = TryGetOutputValue(outputs, "last_target_hint", "target_hint");

            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(status))
                parts.Add("status=" + status);
            if (!string.IsNullOrWhiteSpace(steps))
                parts.Add("steps=" + steps);
            if (!string.IsNullOrWhiteSpace(lastTarget))
                parts.Add("last_target_hint=" + TruncateSingleLine(lastTarget, 40));
            if (!string.IsNullOrWhiteSpace(reason))
                parts.Add("reason=" + TruncateSingleLine(reason, 80));

            if (parts.Count > 0)
                return string.Join("，", parts);

            var commandSummary = TryExtractLastResultSummary(result);
            if (!string.IsNullOrWhiteSpace(commandSummary))
                return commandSummary;

            return result.Succeeded ? string.Empty : NormalizeSingleLine(result.ErrorMessage);
        }

        private static string TryExtractLastResultSummary(UiCoarseVisionWorkflowResult result)
        {
            var lastResultJson = TryGetOutputValue(result?.Outputs, "last_result_json");
            if (!string.IsNullOrWhiteSpace(lastResultJson))
            {
                var summary = TryExtractDecisionSummary(lastResultJson);
                if (!string.IsNullOrWhiteSpace(summary))
                    return summary;

                summary = TryExtractRuntimeCommandSummary(lastResultJson);
                if (!string.IsNullOrWhiteSpace(summary))
                    return summary;
            }

            var fallbackJson = result?.ResultJson;
            if (string.IsNullOrWhiteSpace(fallbackJson))
                return string.Empty;

            var fallback = TryExtractDecisionSummary(fallbackJson);
            if (!string.IsNullOrWhiteSpace(fallback))
                return fallback;

            return TryExtractRuntimeCommandSummary(fallbackJson);
        }

        private static string TryExtractDecisionSummary(string resultJson)
        {
            if (string.IsNullOrWhiteSpace(resultJson))
                return string.Empty;

            try
            {
                var token = JToken.Parse(resultJson);
                if (token is not JObject jo)
                    return string.Empty;

                var decision = jo.Value<string>("decision") ?? string.Empty;
                var commandType = jo.Value<string>("commandType") ?? jo.Value<string>("command_type") ?? string.Empty;
                var action = jo.Value<string>("operation") ?? jo.Value<string>("action") ?? string.Empty;
                var argsSummary = BuildArgsSummary(jo["args"]);
                var targetHint = jo.Value<string>("target_hint") ?? string.Empty;
                var reason = jo.Value<string>("reason") ?? string.Empty;

                var parts = new List<string>();
                if (!string.IsNullOrWhiteSpace(decision))
                    parts.Add("decision=" + decision);
                if (string.IsNullOrWhiteSpace(decision))
                    return string.Empty;

                if (!string.IsNullOrWhiteSpace(commandType) || !string.IsNullOrWhiteSpace(action))
                    parts.Add("command=" + SafeText(commandType) + "." + SafeText(action));
                if (!string.IsNullOrWhiteSpace(argsSummary))
                    parts.Add("args=" + argsSummary);
                if (!string.IsNullOrWhiteSpace(targetHint))
                    parts.Add("target_hint=" + TruncateSingleLine(targetHint, 50));
                if (!string.IsNullOrWhiteSpace(reason))
                    parts.Add("reason=" + TruncateSingleLine(reason, 80));

                return string.Join("，", parts);
            }
            catch
            {
                return string.Empty;
            }
        }

        private static string TryExtractRuntimeCommandSummary(string resultJson)
        {
            if (string.IsNullOrWhiteSpace(resultJson))
                return string.Empty;

            try
            {
                var token = JToken.Parse(resultJson);
                if (token is not JObject jo)
                    return string.Empty;

                var ok = jo.Value<bool?>("ok");
                var commandType = jo.Value<string>("commandType") ?? string.Empty;
                var action = jo.Value<string>("operation") ?? jo.Value<string>("action") ?? string.Empty;
                var argsSummary = BuildRuntimeCommandArgSummary(jo);
                var message = jo.Value<string>("message") ?? string.Empty;

                if (string.IsNullOrWhiteSpace(commandType))
                {
                    var innerType = jo.Value<string>("type") ?? jo.Value<string>("innerType") ?? string.Empty;
                    if (innerType.IndexOf("execute", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        jo["targetId"] != null)
                    {
                        commandType = "execute";
                    }
                }

                var parts = new List<string>();
                if (ok.HasValue)
                    parts.Add("ok=" + ok.Value.ToString().ToLowerInvariant());
                if (!string.IsNullOrWhiteSpace(commandType) || !string.IsNullOrWhiteSpace(action))
                    parts.Add("command=" + SafeText(commandType) + "." + SafeText(action));
                if (!string.IsNullOrWhiteSpace(argsSummary))
                    parts.Add("args=" + argsSummary);
                if (!string.IsNullOrWhiteSpace(message))
                    parts.Add("message=" + TruncateSingleLine(message, 80));

                return string.Join("，", parts);
            }
            catch
            {
                return string.Empty;
            }
        }

        private static string TryGetOutputValue(JObject outputs, params string[] keys)
        {
            if (outputs == null || keys == null)
                return string.Empty;

            foreach (var key in keys)
            {
                if (string.IsNullOrWhiteSpace(key))
                    continue;

                var token = outputs[key];
                if (token == null || token.Type == JTokenType.Null)
                    continue;

                var value = NormalizeSingleLine(token.Type == JTokenType.String ? token.Value<string>() : token.ToString(Formatting.None));
                if (!string.IsNullOrWhiteSpace(value))
                    return value;
            }

            return string.Empty;
        }

        private static string TryGetEventValue(JObject data, params string[] keys)
        {
            if (data == null || keys == null)
                return string.Empty;

            foreach (var key in keys)
            {
                if (string.IsNullOrWhiteSpace(key))
                    continue;

                var token = data[key];
                if (token == null || token.Type == JTokenType.Null)
                    continue;

                var value = NormalizeSingleLine(token.Type == JTokenType.String ? token.Value<string>() : token.ToString(Formatting.None));
                if (!string.IsNullOrWhiteSpace(value))
                    return value;
            }

            return string.Empty;
        }

        private static string TryExtractCommandCatalogVersion(string commandCatalogJson)
        {
            if (string.IsNullOrWhiteSpace(commandCatalogJson))
                return string.Empty;

            try
            {
                var token = JToken.Parse(commandCatalogJson);
                return token.Value<string>("version") ?? string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        private static string PrettyPrintPossibleJson(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return string.Empty;

            try
            {
                var token = JToken.Parse(text);
                return token.ToString(Formatting.Indented);
            }
            catch
            {
                return text.Trim();
            }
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

        private static string BuildResponseOutput(string stage, JObject response)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"时间：{DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine($"阶段：{stage}");

            if (response == null)
            {
                sb.AppendLine("结果：无返回内容");
                return sb.ToString().TrimEnd();
            }

            var ok = response.Value<bool?>("ok");
            sb.AppendLine("结果：" + DescribeResult(ok));
            sb.AppendLine();
            sb.AppendLine("摘要");
            sb.AppendLine("----------------------------------------");

            switch (stage)
            {
                case "观察":
                    AppendObserveSummary(sb, response);
                    break;
                default:
                    AppendGenericSummary(sb, response);
                    break;
            }

            sb.AppendLine();
            sb.AppendLine("原始响应 JSON");
            sb.AppendLine("----------------------------------------");
            sb.Append(response.ToString(Formatting.Indented));
            return sb.ToString().TrimEnd();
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

        private static void AppendObserveSummary(StringBuilder sb, JObject response)
        {
            var capture = response["capture"] as JObject;
            var candidates = response["candidates"] as JArray;
            var windowTitles = response["windowTitles"] as JArray;
            var decisionContext = response["decisionContext"] as JObject;

            AppendKeyValue(sb, "观察范围", response.Value<string>("scope"));
            AppendKeyValue(sb, "观察层级", response.Value<string>("detailLevel"));
            AppendKeyValue(sb, "运行会话", response.Value<string>("runtimeId"));
            AppendKeyValue(sb, "快照会话", response.Value<string>("snapshotId"));
            AppendKeyValue(sb, "目标窗口", response.Value<string>("targetTitle"));
            AppendKeyValue(sb, "窗口可见", DescribeBool(response.Value<bool?>("targetVisible")));

            if (capture != null)
            {
                var left = capture.Value<int?>("left") ?? 0;
                var top = capture.Value<int?>("top") ?? 0;
                var width = capture.Value<int?>("width") ?? 0;
                var height = capture.Value<int?>("height") ?? 0;
                AppendKeyValue(sb, "截图区域", $"{width} x {height} @ ({left}, {top})");
            }

            var totalCandidateCount = response.Value<int?>("totalCandidateCount");
            var visibleCandidateCount = candidates?.Count ?? 0;
            AppendKeyValue(
                sb,
                "候选数量",
                totalCandidateCount.HasValue && totalCandidateCount.Value > visibleCandidateCount
                    ? $"{visibleCandidateCount} / {totalCandidateCount.Value}"
                    : visibleCandidateCount.ToString());

            if (decisionContext != null)
            {
                AppendKeyValue(sb, "场景判断", decisionContext.Value<string>("scene"));
                AppendKeyValue(sb, "建议路径", decisionContext.Value<string>("preferredStrategy"));

                var commandTypes = decisionContext["recommendedCommandTypes"] as JArray;
                if (commandTypes != null && commandTypes.Count > 0)
                {
                    AppendKeyValue(
                        sb,
                        "推荐命令",
                        string.Join(
                            " | ",
                            commandTypes.Values<string>().Where(x => !string.IsNullOrWhiteSpace(x)).Take(4)));
                }
            }

            if (windowTitles != null && windowTitles.Count > 0)
            {
                var titles = windowTitles
                    .Values<string>()
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Take(3)
                    .Select(x => NormalizeSingleLine(x));
                AppendKeyValue(sb, "窗口标题预览", string.Join(" | ", titles));
            }

            if (candidates != null && candidates.Count > 0)
            {
                sb.AppendLine("候选预览：");
                foreach (var line in BuildCandidatePreviewLines(candidates, 5))
                    sb.AppendLine(line);
            }

            AppendCommonMessage(sb, response);
        }

        private static void AppendGenericSummary(StringBuilder sb, JObject response)
        {
            AppendKeyValue(sb, "类型", response.Value<string>("type"));
            AppendKeyValue(sb, "错误位置", response.Value<string>("where"));
            AppendCommonMessage(sb, response);
            AppendDetailSummary(sb, response["detail"]);
        }

        private static void AppendCommonMessage(StringBuilder sb, JObject response)
        {
            AppendKeyValue(sb, "返回信息", response.Value<string>("message"));
        }

        private static void AppendDetailSummary(StringBuilder sb, JToken detail)
        {
            if (detail == null || detail.Type == JTokenType.Null)
                return;

            if (detail is JObject jo)
            {
                var parts = new List<string>();
                foreach (var property in jo.Properties())
                {
                    var value = CompactToken(property.Value);
                    if (string.IsNullOrWhiteSpace(value))
                        continue;

                    parts.Add(property.Name + "=" + value);
                }

                if (parts.Count > 0)
                    AppendKeyValue(sb, "附加信息", string.Join("，", parts), showIfEmpty: true);
                return;
            }

            AppendKeyValue(sb, "附加信息", CompactToken(detail), showIfEmpty: true);
        }

        private static IEnumerable<string> BuildCandidatePreviewLines(JArray candidates, int maxCount)
        {
            var lines = new List<string>();
            var index = 1;
            foreach (var item in candidates.OfType<JObject>().Take(maxCount))
            {
                var targetId = item.Value<string>("targetId");
                var type = item.Value<string>("type");
                var text = item.Value<string>("text");
                var source = item.Value<string>("source");
                var refId = item.Value<string>("refId");
                lines.Add($"{index}. {SafeText(targetId)} | {SafeText(type)} | {SafeText(TruncateSingleLine(text, 28))} | Ref={SafeText(refId)} | 来源={SafeText(source)}");
                index++;
            }

            return lines;
        }

        private static void AppendKeyValue(StringBuilder sb, string label, string value, bool showIfEmpty = false)
        {
            var normalized = NormalizeSingleLine(value);
            if (!showIfEmpty && string.IsNullOrWhiteSpace(normalized))
                return;

            sb.AppendLine(label + "：" + SafeText(normalized));
        }

        private static string DescribeResult(bool? ok)
        {
            if (ok == true) return "成功";
            if (ok == false) return "失败";
            return "未提供";
        }

        private static string DescribeBool(bool? value)
        {
            if (value == true) return "是";
            if (value == false) return "否";
            return string.Empty;
        }

        private static IEnumerable<string> BuildWorkflowRoundLines(IEnumerable<UiCoarseVisionWorkflowStreamEvent> events)
        {
            var rounds = BuildWorkflowRounds(events);
            foreach (var round in rounds.OrderBy(x => x.RoundIndex))
            {
                if (!string.IsNullOrWhiteSpace(round.DecisionSummary))
                    yield return $"[{SafeText(round.DecisionTime)}] 第{round.RoundIndex}轮判定 | {round.DecisionSummary}";

                if (!string.IsNullOrWhiteSpace(round.ExecuteSummary))
                    yield return $"[{SafeText(round.ExecuteTime)}] 第{round.RoundIndex}轮执行 | {round.ExecuteSummary}";
            }
        }

        private static List<WorkflowRoundTrace> BuildWorkflowRounds(IEnumerable<UiCoarseVisionWorkflowStreamEvent> events)
        {
            var rounds = new List<WorkflowRoundTrace>();
            var currentRound = 0;

            if (events == null)
                return rounds;

            foreach (var evt in events)
            {
                if (evt == null || !string.Equals(evt.EventName, "node_finished", StringComparison.OrdinalIgnoreCase))
                    continue;

                var nodeTitle = NormalizeSingleLine(evt.NodeTitle);
                if (string.IsNullOrWhiteSpace(nodeTitle))
                    continue;

                if (string.Equals(nodeTitle, "validate_output", StringComparison.OrdinalIgnoreCase))
                {
                    currentRound = ResolveRoundIndex(evt, currentRound + 1);
                    var round = GetOrCreateRound(rounds, currentRound);
                    round.DecisionTime = FormatEventTime(evt);
                    round.DecisionSummary = TryExtractDecisionSummaryFromEvent(evt);
                    continue;
                }

                var executeSummary = TryExtractRuntimeCommandSummaryFromEvent(evt);
                if (!string.IsNullOrWhiteSpace(executeSummary))
                {
                    var roundIndex = ResolveRoundIndex(evt, currentRound);
                    if (roundIndex <= 0)
                        continue;

                    var round = GetOrCreateRound(rounds, roundIndex);
                    round.ExecuteTime = FormatEventTime(evt);
                    round.ExecuteSummary = executeSummary;
                }
            }

            return rounds;
        }

        private static WorkflowRoundTrace GetOrCreateRound(ICollection<WorkflowRoundTrace> rounds, int roundIndex)
        {
            foreach (var item in rounds)
            {
                if (item.RoundIndex == roundIndex)
                    return item;
            }

            var created = new WorkflowRoundTrace { RoundIndex = Math.Max(1, roundIndex) };
            rounds.Add(created);
            return created;
        }

        private static int ResolveRoundIndex(UiCoarseVisionWorkflowStreamEvent evt, int fallback)
        {
            var raw = TryGetNestedValue(evt?.Data, "execution_metadata", "loop_index");
            if (int.TryParse(raw, out var parsed) && parsed >= 0)
                return parsed + 1;

            raw = TryGetEventValue(evt?.Data, "iteration", "iteration_index", "current_iteration", "index");
            if (int.TryParse(raw, out parsed) && parsed > 0)
                return parsed;

            return Math.Max(1, fallback);
        }

        private static string TryExtractDecisionSummaryFromEvent(UiCoarseVisionWorkflowStreamEvent evt)
        {
            var outputs = evt?.Data?["outputs"] as JObject;
            var resultJson = outputs?["result_json"]?.Type == JTokenType.String
                ? outputs.Value<string>("result_json")
                : outputs?["result_json"]?.ToString(Formatting.None);

            if (string.IsNullOrWhiteSpace(resultJson))
                resultJson = outputs?["text"]?.Type == JTokenType.String
                    ? outputs.Value<string>("text")
                    : outputs?["text"]?.ToString(Formatting.None);

            return TryExtractDecisionSummary(resultJson);
        }

        private static string TryExtractRuntimeCommandSummaryFromEvent(UiCoarseVisionWorkflowStreamEvent evt)
        {
            var outputs = evt?.Data?["outputs"] as JObject;
            var body = outputs?["body"]?.Type == JTokenType.String
                ? outputs.Value<string>("body")
                : outputs?["body"]?.ToString(Formatting.None);
            var summary = TryExtractRuntimeCommandSummary(body);
            if (!string.IsNullOrWhiteSpace(summary))
                return summary;

            return TryExtractRuntimeCommandSummary(outputs?.ToString(Formatting.None));
        }

        private static string BuildArgsSummary(JToken argsToken)
        {
            if (argsToken is not JObject jo)
                return string.Empty;

            var preferredKeys = new[]
            {
                "targetId",
                "runtimeId",
                "commandLine",
                "text",
                "targetWindowTitleContains",
                "verifyTitleContains",
                "keys",
                "modifiers",
                "point_2d",
                "workingDirectory",
                "confirmed"
            };

            var parts = new List<string>();
            foreach (var key in preferredKeys)
            {
                var token = jo[key];
                if (token == null || token.Type == JTokenType.Null)
                    continue;

                var value = CompactToken(token);
                if (string.IsNullOrWhiteSpace(value))
                    continue;

                parts.Add(key + "=" + TruncateSingleLine(value, 40));
            }

            return string.Join(", ", parts);
        }

        private static string BuildRuntimeCommandArgSummary(JObject jo)
        {
            var parts = new List<string>();
            AppendTokenSummary(parts, jo, "runtimeId", 28);
            AppendTokenSummary(parts, jo, "targetId", 20);
            AppendTokenSummary(parts, jo, "targetType", 20);
            AppendTokenSummary(parts, jo, "targetText", 32);
            AppendTokenSummary(parts, jo, "refId", 20);
            AppendTokenSummary(parts, jo, "commandLine", 50);
            AppendTokenSummary(parts, jo, "targetWindowTitleContains", 40);
            AppendTokenSummary(parts, jo, "targetWindowTitle", 40);

            var textLength = jo.Value<int?>("textLength");
            if (textLength.HasValue && textLength.Value > 0)
                parts.Add("textLength=" + textLength.Value);

            var processId = jo.Value<int?>("processId");
            if (processId.HasValue && processId.Value > 0)
                parts.Add("processId=" + processId.Value);

            return string.Join(", ", parts);
        }

        private static void AppendTokenSummary(ICollection<string> parts, JObject source, string key, int maxLength)
        {
            if (parts == null || source == null || string.IsNullOrWhiteSpace(key))
                return;

            var token = source[key];
            if (token == null || token.Type == JTokenType.Null)
                return;

            var value = CompactToken(token);
            if (string.IsNullOrWhiteSpace(value))
                return;

            parts.Add(key + "=" + TruncateSingleLine(value, maxLength));
        }

        private static string TryGetNestedValue(JObject data, params string[] path)
        {
            if (data == null || path == null || path.Length == 0)
                return string.Empty;

            JToken current = data;
            foreach (var key in path)
            {
                if (current is not JObject jo || string.IsNullOrWhiteSpace(key))
                    return string.Empty;

                current = jo[key];
                if (current == null || current.Type == JTokenType.Null)
                    return string.Empty;
            }

            return NormalizeSingleLine(current.Type == JTokenType.String ? current.Value<string>() : current.ToString(Formatting.None));
        }

        private static string FormatEventTime(UiCoarseVisionWorkflowStreamEvent evt)
        {
            var timestamp = evt?.LocalTimestamp;
            if (timestamp.HasValue && timestamp.Value != default)
                return timestamp.Value.ToString("HH:mm:ss");

            return DateTime.Now.ToString("HH:mm:ss");
        }

        private static string CompactToken(JToken token)
        {
            if (token == null || token.Type == JTokenType.Null)
                return string.Empty;

            if (token.Type == JTokenType.Array)
            {
                var values = token.Values()
                    .Select(CompactToken)
                    .Where(x => !string.IsNullOrWhiteSpace(x));
                return string.Join(", ", values);
            }

            if (token.Type == JTokenType.Object)
                return NormalizeSingleLine(token.ToString(Formatting.None));

            return NormalizeSingleLine(token.ToString());
        }

        private static string TruncateSingleLine(string value, int maxLength)
        {
            var normalized = NormalizeSingleLine(value);
            if (normalized.Length <= maxLength)
                return normalized;

            return normalized.Substring(0, Math.Max(0, maxLength - 3)) + "...";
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

        private static string SafeValue(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? "-" : value;
        }

        private void UpdateCurrentWorkflowTracking(UiCoarseVisionWorkflowStreamEvent evt)
        {
            if (evt == null)
                return;

            if (!string.IsNullOrWhiteSpace(evt.WorkflowRunId))
                _currentWorkflowRunId = evt.WorkflowRunId.Trim();
            if (!string.IsNullOrWhiteSpace(evt.TaskId))
                _currentWorkflowTaskId = evt.TaskId.Trim();
        }

        private void UpdateCurrentWorkflowTracking(UiCoarseVisionWorkflowResult result)
        {
            if (result == null)
                return;

            if (!string.IsNullOrWhiteSpace(result.WorkflowRunId))
                _currentWorkflowRunId = result.WorkflowRunId.Trim();
            if (!string.IsNullOrWhiteSpace(result.TaskId))
                _currentWorkflowTaskId = result.TaskId.Trim();
        }

        private void ResetCurrentWorkflowTracking()
        {
            _currentWorkflowRunId = string.Empty;
            _currentWorkflowTaskId = string.Empty;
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

        private sealed class WorkflowRoundTrace
        {
            public int RoundIndex { get; set; }
            public string DecisionTime { get; set; }
            public string DecisionSummary { get; set; }
            public string ExecuteTime { get; set; }
            public string ExecuteSummary { get; set; }
        }

        private void ShowDebugWindow(bool activate)
        {
            if (_debugWindow == null)
            {
                _debugWindow = new UiRuntimeDebugWindow(Window.GetWindow(this), this);
                _debugWindow.Topmost = KeepDebugWindowTopmost;
                _debugWindow.Closed += DebugWindow_Closed;
                _debugWindow.Show();
            }

            if (activate)
            {
                if (_debugWindow.WindowState == WindowState.Minimized)
                    _debugWindow.WindowState = WindowState.Normal;

                _debugWindow.Activate();
            }
        }

        private void DebugWindow_Closed(object sender, EventArgs e)
        {
            if (_debugWindow == null)
                return;

            _debugWindow.Closed -= DebugWindow_Closed;
            _debugWindow = null;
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

            if (_debugWindow == null)
                return;

            _debugWindow.Closed -= DebugWindow_Closed;
            _debugWindow.Close();
            _debugWindow = null;
        }

        private bool SetField<T>(ref T field, T value, [CallerMemberName] string propertyName = null)
        {
            if (EqualityComparer<T>.Default.Equals(field, value))
                return false;

            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
            return true;
        }

    }
}
