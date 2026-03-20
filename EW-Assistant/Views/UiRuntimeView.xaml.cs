using EW_Assistant.Services;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace EW_Assistant.Views
{
    /// <summary>
    /// 多轮任务流入口页：固定整屏截图，发送给 Dify workflow 后查看多轮执行结果。
    /// </summary>
    public partial class UiRuntimeView : UserControl, INotifyPropertyChanged
    {
        private const string ManualLane = "manual";
        private const string ForcedObserveScope = "full_screen";
        private const int ObserveMaxChildren = 120;
        private const int ObserveMaxCandidates = 80;
        private const string DefaultDifyGoal =
            "进入D盘";
        private string _sessionSummary = "等待刷新完整整屏截图（含任务栏）";
        private string _difyGoal = DefaultDifyGoal;
        private string _difyWorkflowId = string.Empty;
        private string _difyVisionDelaySecondsText = "2";
        private string _difyVisionStatus = "发送到 Dify 前会先强制刷新完整整屏截图（含任务栏），再启动多轮任务流 workflow。";
        private string _visionPointStatus = "等待 workflow 返回最终状态、步数和原因摘要。";
        private string _latestResponseJson =
            "尚未启动多轮任务流。\r\n\r\n点击“启动多轮任务流”后，这里会实时显示 workflow 事件、loop/iteration 进度和最终返回结果。";
        private bool _keepDebugWindowTopmost;
        private BitmapImage _previewImage;
        private UiRuntimeDebugWindow _debugWindow;
        private UiRuntimeImagePreviewWindow _imagePreviewWindow;
        private bool _observeRunning;
        private bool _difyVisionRunning;
        private readonly List<string> _workflowEventLines = new List<string>();

        private string _runtimeId = string.Empty;
        private string _snapshotId = string.Empty;
        private string _rawImageBase64 = string.Empty;
        private string _annotatedImageBase64 = string.Empty;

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
            set
            {
                if (SetField(ref _latestResponseJson, value) &&
                    !string.IsNullOrWhiteSpace(value))
                {
                    ShowDebugWindow(activate: false);
                }
            }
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

        public BitmapImage PreviewImage
        {
            get => _previewImage;
            set => SetField(ref _previewImage, value);
        }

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

            if (_observeRunning)
            {
                MainWindow.PostProgramInfo("[UiTaskFlow] 本地整屏刷新正在进行，请稍候再触发多轮任务流 workflow。", "warn");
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

                _difyVisionRunning = true;
                if (delaySeconds > 0)
                {
                    for (var remaining = delaySeconds; remaining > 0; remaining--)
                    {
                        DifyVisionStatus = $"{remaining} 秒后启动多轮任务流，请切到目标界面。";
                        await Task.Delay(1000).ConfigureAwait(true);
                    }
                }

                DifyVisionStatus = "正在刷新完整整屏截图（含任务栏）...";
                JObject observeResponse;
                _observeRunning = true;
                try
                {
                    observeResponse = await RefreshFullScreenObserveAsync().ConfigureAwait(true);
                }
                finally
                {
                    _observeRunning = false;
                }

                ApplyObserveResult(observeResponse);
                if (!(observeResponse.Value<bool?>("ok") ?? false))
                {
                    DifyVisionStatus = observeResponse.Value<string>("message") ?? "本地截图刷新失败。";
                    LatestResponseJson = BuildResponseOutput("观察", observeResponse);
                    MainWindow.PostProgramInfo("[UiTaskFlow] 启动前整屏刷新失败。", "warn");
                    return;
                }

                if (!TryGetDifyImageBase64(out var imageBase64, out var imageKind, out var imageError))
                {
                    DifyVisionStatus = imageError;
                    MainWindow.PostProgramInfo("[UiTaskFlow] " + imageError, "warn");
                    return;
                }

                DifyVisionStatus = "正在启动 Dify 多轮任务流 workflow...";
                ResetWorkflowEventLog();
                var result = await UiCoarseVisionWorkflowService.Instance.RunStreamingAsync(
                    new UiCoarseVisionWorkflowRequest
                    {
                        ImageBase64 = imageBase64,
                        ImageKind = imageKind,
                        Goal = DifyGoal,
                        WorkflowId = string.IsNullOrWhiteSpace(DifyWorkflowId) ? null : DifyWorkflowId.Trim(),
                        CommandCatalogMode = "general_compact"
                    },
                    HandleWorkflowStreamEventAsync).ConfigureAwait(true);

                LatestResponseJson = BuildVisionWorkflowOutput(result, _workflowEventLines);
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
            catch (Exception ex)
            {
                DifyVisionStatus = "Dify 多轮任务流 workflow 异常：" + ex.Message;
                LatestResponseJson = BuildExceptionOutput("Dify 多轮任务流", ex.Message);
                MainWindow.PostProgramInfo("[UiTaskFlow] 多轮任务流 workflow 异常：" + ex.Message, "error");
            }
            finally
            {
                _difyVisionRunning = false;
            }
        }

        private Task<JObject> RefreshFullScreenObserveAsync()
        {
            return AgentMcpBridgeClient.Instance.UiRuntimeObserveAsync(
                lane: ManualLane,
                scope: ForcedObserveScope,
                windowTitleContains: string.Empty,
                includeChildren: true,
                maxChildren: ObserveMaxChildren,
                includeOcr: false,
                maxCandidates: ObserveMaxCandidates,
                includeImages: true);
        }

        private void PreviewImage_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (PreviewImage == null)
            {
                MainWindow.PostProgramInfo("[UiRuntime] 当前没有可放大的截图。", "warn");
                return;
            }

            ShowImagePreviewWindow(activate: true);
        }

        private void ApplyObserveResult(JObject response)
        {
            var ok = response.Value<bool?>("ok") ?? false;
            if (!ok)
            {
                _runtimeId = string.Empty;
                _snapshotId = string.Empty;
                _rawImageBase64 = string.Empty;
                _annotatedImageBase64 = string.Empty;
                VisionPointStatus = "请先刷新完整整屏截图并启动多轮任务流。";
                SessionSummary = "当前没有有效整屏快照";
                DifyVisionStatus = "请先刷新完整整屏截图（含任务栏）后再启动多轮任务流。";
                PreviewImage = null;
                return;
            }

            _runtimeId = response.Value<string>("runtimeId") ?? string.Empty;
            _snapshotId = response.Value<string>("snapshotId") ?? string.Empty;
            _rawImageBase64 = response.Value<string>("imageBase64") ?? string.Empty;
            _annotatedImageBase64 = response.Value<string>("annotatedImageBase64") ?? string.Empty;
            VisionPointStatus = "当前截图已刷新，等待启动新的多轮任务流。";
            SessionSummary = BuildSessionSummary(response);
            DifyVisionStatus = HasDifyImageSource()
                ? "已刷新完整整屏截图（含任务栏），可启动多轮任务流。"
                : "当前整屏快照未返回图片，无法发送到 Dify。";

            RefreshPreviewImage();
        }

        private void RefreshPreviewImage()
        {
            var base64 = !string.IsNullOrWhiteSpace(_rawImageBase64)
                ? _rawImageBase64
                : _annotatedImageBase64;
            PreviewImage = DecodeBase64Image(base64);
        }

        private bool HasDifyImageSource()
        {
            return !string.IsNullOrWhiteSpace(_rawImageBase64)
                || !string.IsNullOrWhiteSpace(_annotatedImageBase64);
        }

        private bool TryGetDifyImageBase64(out string imageBase64, out string imageKind, out string error)
        {
            imageBase64 = string.Empty;
            imageKind = string.Empty;
            error = string.Empty;

            if (!string.IsNullOrWhiteSpace(_rawImageBase64))
            {
                imageBase64 = _rawImageBase64;
                imageKind = "raw";
                return true;
            }

            if (!string.IsNullOrWhiteSpace(_annotatedImageBase64))
            {
                imageBase64 = _annotatedImageBase64;
                imageKind = "annotated";
                return true;
            }

            error = "当前整屏刷新没有返回可发送的截图。";
            return false;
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
            _workflowEventLines.Clear();
            LatestResponseJson = BuildWorkflowLiveTraceOutput(_workflowEventLines);
            VisionPointStatus = "多轮任务流已启动，等待 workflow 事件。";
        }

        private async Task HandleWorkflowStreamEventAsync(UiCoarseVisionWorkflowStreamEvent evt)
        {
            await RunOnUiAsync(() =>
            {
                var line = BuildWorkflowEventLine(evt);
                if (!string.IsNullOrWhiteSpace(line))
                {
                    _workflowEventLines.Add(line);
                    LatestResponseJson = BuildWorkflowLiveTraceOutput(_workflowEventLines);
                    VisionPointStatus = line;
                }
            }).ConfigureAwait(false);
        }

        private string BuildSessionSummary(JObject response)
        {
            if (response?["capture"] is not JObject capture)
            {
                return string.IsNullOrWhiteSpace(_snapshotId)
                    ? "已刷新完整整屏截图（含任务栏）"
                    : $"已刷新完整整屏截图（含任务栏），runtimeId={_runtimeId}，snapshotId={_snapshotId}";
            }

            var left = capture.Value<int?>("left") ?? 0;
            var top = capture.Value<int?>("top") ?? 0;
            var width = capture.Value<int?>("width") ?? 0;
            var height = capture.Value<int?>("height") ?? 0;
            return
                $"固定完整整屏截图（含任务栏）：{width} x {height} @ ({left}, {top})，runtimeId={SafeValue(_runtimeId)}，snapshotId={SafeValue(_snapshotId)}";
        }

        private static string BuildVisionWorkflowOutput(UiCoarseVisionWorkflowResult result, IEnumerable<string> eventLines)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"时间：{DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine("阶段：Dify 多轮任务流");
            sb.AppendLine("结果：" + (result?.Succeeded == true ? "成功" : "失败"));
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
            AppendKeyValue(sb, "最后一步结果", TryExtractCommandResultSummary(result?.ResultJson), showIfEmpty: true);
            AppendKeyValue(sb, "标准结果", TruncateSingleLine(result?.ResultJson, 180), showIfEmpty: true);
            AppendKeyValue(sb, "错误信息", result?.ErrorMessage);

            if (eventLines != null && eventLines.Any())
            {
                sb.AppendLine();
                sb.AppendLine("实时事件");
                sb.AppendLine("----------------------------------------");
                foreach (var line in eventLines)
                    sb.AppendLine(line);
            }

            if (!string.IsNullOrWhiteSpace(result?.ResultJson))
            {
                sb.AppendLine();
                sb.AppendLine("标准结果 JSON");
                sb.AppendLine("----------------------------------------");
                sb.AppendLine(PrettyPrintPossibleJson(result.ResultJson));
            }

            if (result?.Outputs != null)
            {
                sb.AppendLine();
                sb.AppendLine("Workflow Outputs");
                sb.AppendLine("----------------------------------------");
                sb.AppendLine(result.Outputs.ToString(Formatting.Indented));
            }

            if (!string.IsNullOrWhiteSpace(result?.CommandCatalogJson))
            {
                sb.AppendLine();
                sb.AppendLine("Sent Command Catalog JSON");
                sb.AppendLine("----------------------------------------");
                sb.AppendLine(PrettyPrintPossibleJson(result.CommandCatalogJson));
            }

            if (!string.IsNullOrWhiteSpace(result?.RawResponse))
            {
                sb.AppendLine();
                sb.AppendLine("原始响应 JSON");
                sb.AppendLine("----------------------------------------");
                sb.AppendLine(PrettyPrintPossibleJson(result.RawResponse));
            }

            return sb.ToString().TrimEnd();
        }

        private static string BuildWorkflowLiveTraceOutput(IEnumerable<string> eventLines)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"时间：{DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine("阶段：Dify 多轮任务流（实时）");
            sb.AppendLine("结果：执行中");
            sb.AppendLine();
            sb.AppendLine("实时事件");
            sb.AppendLine("----------------------------------------");

            var hasLine = false;
            if (eventLines != null)
            {
                foreach (var line in eventLines)
                {
                    hasLine = true;
                    sb.AppendLine(line);
                }
            }

            if (!hasLine)
                sb.AppendLine("等待 workflow_started / node_started / node_finished 事件...");

            return sb.ToString().TrimEnd();
        }

        private static string BuildWorkflowEventLine(UiCoarseVisionWorkflowStreamEvent evt)
        {
            if (evt == null)
                return string.Empty;

            var time = DateTime.Now.ToString("HH:mm:ss");
            var eventName = NormalizeSingleLine(evt.EventName);
            var nodeTitle = NormalizeSingleLine(evt.NodeTitle);
            var nodeType = NormalizeSingleLine(evt.NodeType);
            var status = NormalizeSingleLine(evt.Status);
            var loopIndex = TryGetEventValue(evt.Data,
                "index",
                "iteration",
                "iteration_index",
                "current_iteration",
                "loop_count",
                "current_loop_count");
            var reason = TryGetEventValue(evt.Data, "reason", "message", "error");

            return eventName switch
            {
                "workflow_started" => $"[{time}] workflow_started | run={SafeText(evt.WorkflowRunId)} | task={SafeText(evt.TaskId)}",
                "node_started" => $"[{time}] node_started | {SafeText(nodeTitle)} | type={SafeText(nodeType)}",
                "node_finished" => $"[{time}] node_finished | {SafeText(nodeTitle)} | type={SafeText(nodeType)} | status={SafeText(status)}",
                "workflow_finished" => $"[{time}] workflow_finished | status={SafeText(status)} | run={SafeText(evt.WorkflowRunId)}",
                "loop_started" => $"[{time}] loop_started | {SafeText(nodeTitle)} | iteration={SafeText(loopIndex)}",
                "loop_finished" => $"[{time}] loop_finished | {SafeText(nodeTitle)} | status={SafeText(status)}",
                "iteration_started" => $"[{time}] iteration_started | {SafeText(nodeTitle)} | iteration={SafeText(loopIndex)}",
                "iteration_finished" => $"[{time}] iteration_finished | {SafeText(nodeTitle)} | iteration={SafeText(loopIndex)} | status={SafeText(status)}",
                "error" => $"[{time}] error | {SafeText(CompactToken(evt.Data))}",
                _ => $"[{time}] {SafeText(eventName)} | {SafeText(nodeTitle)} | status={SafeText(status)} | iteration={SafeText(loopIndex)} | detail={SafeText(TruncateSingleLine(reason, 60))}"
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

            var commandSummary = TryExtractCommandResultSummary(result.ResultJson);
            if (!string.IsNullOrWhiteSpace(commandSummary))
                return commandSummary;

            return result.Succeeded ? string.Empty : NormalizeSingleLine(result.ErrorMessage);
        }

        private static string TryExtractCommandResultSummary(string resultJson)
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
                var point = jo["args"]?["point_2d"] is JArray pointArray
                    ? "[" + string.Join(", ", pointArray.Select(x => x.ToString())) + "]"
                    : string.Empty;
                var targetHint = jo.Value<string>("target_hint") ?? string.Empty;
                var reason = jo.Value<string>("reason") ?? string.Empty;

                var parts = new List<string>();
                if (!string.IsNullOrWhiteSpace(decision))
                    parts.Add("decision=" + decision);
                if (!string.IsNullOrWhiteSpace(commandType))
                    parts.Add("commandType=" + commandType);
                if (!string.IsNullOrWhiteSpace(action))
                    parts.Add("operation=" + action);
                if (!string.IsNullOrWhiteSpace(point))
                    parts.Add("point_2d=" + point);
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

        private static BitmapImage DecodeBase64Image(string base64)
        {
            if (string.IsNullOrWhiteSpace(base64))
                return null;

            try
            {
                var bytes = Convert.FromBase64String(base64);
                return DecodeBytesImage(bytes);
            }
            catch
            {
                return null;
            }
        }

        private static BitmapImage DecodeBytesImage(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0)
                return null;

            try
            {
                using (var ms = new MemoryStream(bytes))
                {
                    var image = new BitmapImage();
                    image.BeginInit();
                    image.CacheOption = BitmapCacheOption.OnLoad;
                    image.StreamSource = ms;
                    image.EndInit();
                    image.Freeze();
                    return image;
                }
            }
            catch
            {
                return null;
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
            var ocr = response["ocr"] as JObject;
            var candidates = response["candidates"] as JArray;
            var windowTitles = response["windowTitles"] as JArray;

            AppendKeyValue(sb, "观察范围", response.Value<string>("scope"));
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

            AppendKeyValue(sb, "候选数量", ((candidates?.Count) ?? 0).ToString());

            if (ocr != null)
            {
                var available = ocr.Value<bool?>("available");
                var error = ocr.Value<string>("error");
                var text = ocr.Value<string>("text");
                var ocrStatus = !string.IsNullOrWhiteSpace(error)
                    ? "异常：" + NormalizeSingleLine(error)
                    : available == true
                        ? (string.IsNullOrWhiteSpace(text) ? "已启用，未识别到文字" : "已启用")
                        : "未启用";
                AppendKeyValue(sb, "OCR 状态", ocrStatus, showIfEmpty: true);
                AppendKeyValue(sb, "OCR 摘录", TruncateSingleLine(text, 140));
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

        private void ShowImagePreviewWindow(bool activate)
        {
            if (_imagePreviewWindow == null)
            {
                _imagePreviewWindow = new UiRuntimeImagePreviewWindow(Window.GetWindow(this), this);
                _imagePreviewWindow.Closed += ImagePreviewWindow_Closed;
                _imagePreviewWindow.Show();
            }

            if (activate)
            {
                if (_imagePreviewWindow.WindowState == WindowState.Minimized)
                    _imagePreviewWindow.WindowState = WindowState.Normal;

                _imagePreviewWindow.Activate();
            }
        }

        private void DebugWindow_Closed(object sender, EventArgs e)
        {
            if (_debugWindow == null)
                return;

            _debugWindow.Closed -= DebugWindow_Closed;
            _debugWindow = null;
        }

        private void ImagePreviewWindow_Closed(object sender, EventArgs e)
        {
            if (_imagePreviewWindow == null)
                return;

            _imagePreviewWindow.Closed -= ImagePreviewWindow_Closed;
            _imagePreviewWindow = null;
        }

        private void UiRuntimeView_Unloaded(object sender, RoutedEventArgs e)
        {
            if (_debugWindow == null)
            {
                if (_imagePreviewWindow != null)
                {
                    _imagePreviewWindow.Closed -= ImagePreviewWindow_Closed;
                    _imagePreviewWindow.Close();
                    _imagePreviewWindow = null;
                }
                return;
            }

            _debugWindow.Closed -= DebugWindow_Closed;
            _debugWindow.Close();
            _debugWindow = null;

            if (_imagePreviewWindow != null)
            {
                _imagePreviewWindow.Closed -= ImagePreviewWindow_Closed;
                _imagePreviewWindow.Close();
                _imagePreviewWindow = null;
            }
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
