using EW_Assistant.Services;
using Newtonsoft.Json;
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
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace EW_Assistant.Views
{
    /// <summary>
    /// 本地 UI 最小闭环页：观察、选目标、执行、验收。
    /// </summary>
    public partial class UiRuntimeView : UserControl, INotifyPropertyChanged
    {
        private const string ManualLane = "manual";
        private const int ObserveMaxChildren = 120;
        private const int ObserveMaxCandidates = 80;
        private const string DefaultDifyGoal =
            "打开此电脑";

        public ObservableCollection<UiRuntimeCandidateDisplayItem> Candidates { get; } =
            new ObservableCollection<UiRuntimeCandidateDisplayItem>();

        public IReadOnlyList<string> ScopeOptions { get; } =
            new[] { "foreground_window", "window_title", "full_screen" };

        public IReadOnlyList<string> ActionOptions { get; } =
            new[] { "click", "activate", "set_text", "close" };

        private string _observeScope = "full_screen";
        private string _windowTitleContains = string.Empty;
        private string _observeDelaySecondsText = "0";
        private bool _includeChildren = true;
        private bool _includeOcr = true;
        private bool _showAnnotatedImage = true;
        private string _actionName = "click";
        private string _actionText = string.Empty;
        private bool _actionConfirmed;
        private string _verifyTitleContains = string.Empty;
        private string _verifyTextContains = string.Empty;
        private bool _requireTargetVisible = true;
        private string _observeStatus = "尚未观察";
        private string _executeStatus = "尚未执行";
        private string _verifyStatus = "尚未验收";
        private string _candidateStatus = "暂无候选";
        private string _sessionSummary = "等待观察结果";
        private string _selectedCandidateSummary = "先观察界面，再从候选列表中选择目标。";
        private string _difyGoal = DefaultDifyGoal;
        private string _difyVisionDelaySecondsText = "0";
        private string _difyVisionStatus = "发送到 Dify 前会先重新抓图；如需切换目标界面，可直接使用下方延时触发，再让模型直接看图定位点击点。";
        private string _visionPointStatus = "等待 Dify 返回 click_point 点位，可先移动鼠标，再执行单击、双击或右击验证。";
        private string _latestResponseJson = string.Empty;
        private bool _keepDebugWindowTopmost;
        private BitmapImage _previewImage;
        private UiRuntimeCandidateDisplayItem _selectedCandidate;
        private UiRuntimeDebugWindow _debugWindow;
        private UiRuntimeImagePreviewWindow _imagePreviewWindow;
        private bool _observeRunning;
        private bool _difyVisionRunning;

        private string _runtimeId = string.Empty;
        private string _snapshotId = string.Empty;
        private string _rawImageBase64 = string.Empty;
        private string _annotatedImageBase64 = string.Empty;
        private JObject _lastObserveResponse;
        private string _lastVisionDecision = string.Empty;
        private string _lastVisionAction = string.Empty;
        private int? _lastVisionPointX;
        private int? _lastVisionPointY;
        private string _lastVisionTargetHint = string.Empty;

        public UiRuntimeView()
        {
            InitializeComponent();
            DataContext = this;
            Unloaded += UiRuntimeView_Unloaded;
        }

        public event PropertyChangedEventHandler PropertyChanged;

        public string ObserveScope
        {
            get => _observeScope;
            set => SetField(ref _observeScope, value);
        }

        public string WindowTitleContains
        {
            get => _windowTitleContains;
            set => SetField(ref _windowTitleContains, value);
        }

        public string ObserveDelaySecondsText
        {
            get => _observeDelaySecondsText;
            set => SetField(ref _observeDelaySecondsText, value);
        }

        public bool IncludeChildren
        {
            get => _includeChildren;
            set => SetField(ref _includeChildren, value);
        }

        public bool IncludeOcr
        {
            get => _includeOcr;
            set => SetField(ref _includeOcr, value);
        }

        public bool ShowAnnotatedImage
        {
            get => _showAnnotatedImage;
            set
            {
                if (SetField(ref _showAnnotatedImage, value))
                    RefreshPreviewImage();
            }
        }

        public string ActionName
        {
            get => _actionName;
            set => SetField(ref _actionName, value);
        }

        public string ActionText
        {
            get => _actionText;
            set => SetField(ref _actionText, value);
        }

        public bool ActionConfirmed
        {
            get => _actionConfirmed;
            set => SetField(ref _actionConfirmed, value);
        }

        public string VerifyTitleContains
        {
            get => _verifyTitleContains;
            set => SetField(ref _verifyTitleContains, value);
        }

        public string VerifyTextContains
        {
            get => _verifyTextContains;
            set => SetField(ref _verifyTextContains, value);
        }

        public bool RequireTargetVisible
        {
            get => _requireTargetVisible;
            set => SetField(ref _requireTargetVisible, value);
        }

        public string ObserveStatus
        {
            get => _observeStatus;
            set => SetField(ref _observeStatus, value);
        }

        public string ExecuteStatus
        {
            get => _executeStatus;
            set => SetField(ref _executeStatus, value);
        }

        public string VerifyStatus
        {
            get => _verifyStatus;
            set => SetField(ref _verifyStatus, value);
        }

        public string CandidateStatus
        {
            get => _candidateStatus;
            set => SetField(ref _candidateStatus, value);
        }

        public string SessionSummary
        {
            get => _sessionSummary;
            set => SetField(ref _sessionSummary, value);
        }

        public string SelectedCandidateSummary
        {
            get => _selectedCandidateSummary;
            set => SetField(ref _selectedCandidateSummary, value);
        }

        public string DifyGoal
        {
            get => _difyGoal;
            set => SetField(ref _difyGoal, value);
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

        public UiRuntimeCandidateDisplayItem SelectedCandidate
        {
            get => _selectedCandidate;
            set
            {
                if (SetField(ref _selectedCandidate, value))
                    RefreshSelectedCandidateSummary();
            }
        }

        public void OpenDebugWindow()
        {
            ShowDebugWindow(activate: true);
        }

        private void BtnOpenDebugWindow_Click(object sender, RoutedEventArgs e)
        {
            OpenDebugWindow();
        }

        private async void BtnRunDifyCoarseVision_Click(object sender, RoutedEventArgs e)
        {
            if (_difyVisionRunning)
            {
                MainWindow.PostProgramInfo("[UiCoarseVision] 图像点击定位 workflow 正在执行，请稍候。", "warn");
                return;
            }

            if (_observeRunning)
            {
                MainWindow.PostProgramInfo("[UiCoarseVision] 本地观察正在进行，请稍候再触发图像点击定位 workflow。", "warn");
                return;
            }

            if (string.IsNullOrWhiteSpace(DifyGoal))
            {
                MainWindow.PostProgramInfo("[UiCoarseVision] 请先填写目标。", "warn");
                return;
            }

            try
            {
                if (!TryParseDelaySeconds(DifyVisionDelaySecondsText, 120, out var delaySeconds, out var delayError))
                {
                    DifyVisionStatus = delayError;
                    MainWindow.PostProgramInfo("[UiCoarseVision] " + delayError, "warn");
                    return;
                }

                _difyVisionRunning = true;
                if (delaySeconds > 0)
                {
                    for (var remaining = delaySeconds; remaining > 0; remaining--)
                    {
                        DifyVisionStatus = $"{remaining} 秒后发送截图到 Dify 图像点击定位 workflow，请切到目标界面。";
                        await Task.Delay(1000).ConfigureAwait(true);
                    }
                }

                DifyVisionStatus = "正在刷新本地截图...";
                JObject observeResponse;
                _observeRunning = true;
                try
                {
                    observeResponse = await AgentMcpBridgeClient.Instance.UiRuntimeObserveAsync(
                        lane: ManualLane,
                        scope: ObserveScope,
                        windowTitleContains: WindowTitleContains,
                        includeChildren: IncludeChildren,
                        maxChildren: ObserveMaxChildren,
                        includeOcr: false,
                        maxCandidates: ObserveMaxCandidates,
                        includeImages: true).ConfigureAwait(true);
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
                    MainWindow.PostProgramInfo("[UiCoarseVision] 联调前本地观察失败。", "warn");
                    return;
                }

                if (!TryGetDifyImageBase64(out var imageBase64, out var imageKind, out var imageError))
                {
                    DifyVisionStatus = imageError;
                    MainWindow.PostProgramInfo("[UiCoarseVision] " + imageError, "warn");
                    return;
                }

                DifyVisionStatus = "正在发送截图到 Dify 图像点击定位 workflow...";
                var result = await UiCoarseVisionWorkflowService.Instance.RunAsync(
                    new UiCoarseVisionWorkflowRequest
                    {
                        ImageBase64 = imageBase64,
                        ImageKind = imageKind,
                        Goal = DifyGoal
                    }).ConfigureAwait(true);

                LatestResponseJson = BuildVisionWorkflowOutput(result);
                ApplyVisionResult(result?.ResultJson);
                if (result.Succeeded)
                {
                    var clickSummary = TryExtractVisionDecisionSummary(result.ResultJson);
                    DifyVisionStatus = string.IsNullOrWhiteSpace(clickSummary)
                        ? "Dify 图像点击定位 workflow 已返回结果。"
                        : "Dify 图像点击定位 workflow 已返回：" + clickSummary;
                    MainWindow.PostProgramInfo("[UiCoarseVision] 图像点击定位 workflow 返回成功。", "ok");
                }
                else
                {
                    DifyVisionStatus = "Dify 图像点击定位 workflow 失败：" + SafeValue(result.ErrorMessage);
                    MainWindow.PostProgramInfo("[UiCoarseVision] 图像点击定位 workflow 失败：" + SafeValue(result.ErrorMessage), "warn");
                }
            }
            catch (Exception ex)
            {
                DifyVisionStatus = "Dify 图像点击定位 workflow 异常：" + ex.Message;
                LatestResponseJson = BuildExceptionOutput("Dify 图像点击定位", ex.Message);
                MainWindow.PostProgramInfo("[UiCoarseVision] 图像点击定位 workflow 异常：" + ex.Message, "error");
            }
            finally
            {
                _difyVisionRunning = false;
            }
        }

        private async void BtnMoveCursorToVisionPoint_Click(object sender, RoutedEventArgs e)
        {
            await RunVisionPointMouseActionAsync("move", "移动鼠标", "移动到点位").ConfigureAwait(true);
        }

        private async void BtnClickVisionPoint_Click(object sender, RoutedEventArgs e)
        {
            await RunVisionPointMouseActionAsync("move_click", "单击点位", "移动并单击").ConfigureAwait(true);
        }

        private async void BtnDoubleClickVisionPoint_Click(object sender, RoutedEventArgs e)
        {
            await RunVisionPointMouseActionAsync("move_double_click", "双击点位", "移动并双击").ConfigureAwait(true);
        }

        private async void BtnRightClickVisionPoint_Click(object sender, RoutedEventArgs e)
        {
            await RunVisionPointMouseActionAsync("move_right_click", "右击点位", "移动并右击").ConfigureAwait(true);
        }

        private async Task RunVisionPointMouseActionAsync(string operation, string stageName, string summaryVerb)
        {
            try
            {
                if (!TryResolveVisionPoint(out var relativeX, out var relativeY, out var screenX, out var screenY, out var error))
                {
                    VisionPointStatus = error;
                    MainWindow.PostProgramInfo("[UiCoarseVision] " + error, "warn");
                    return;
                }

                if (!TryGetCurrentCaptureBounds(out var captureLeft, out var captureTop, out var captureWidth, out var captureHeight, out error))
                {
                    VisionPointStatus = error;
                    MainWindow.PostProgramInfo("[UiCoarseVision] " + error, "warn");
                    return;
                }

                var response = await AgentMcpBridgeClient.Instance.UiRuntimeCommandAsync(
                    commandType: "mouse",
                    operation: operation,
                    relativeX: relativeX,
                    relativeY: relativeY,
                    captureLeft: captureLeft,
                    captureTop: captureTop,
                    captureWidth: captureWidth,
                    captureHeight: captureHeight,
                    lane: ManualLane).ConfigureAwait(true);

                LatestResponseJson = BuildResponseOutput(stageName, response);
                var ok = response.Value<bool?>("ok") ?? false;
                if (!ok)
                {
                    var message = response.Value<string>("message") ?? $"{summaryVerb}失败。";
                    VisionPointStatus = $"{summaryVerb}失败：" + message;
                    MainWindow.PostProgramInfo("[UiCoarseVision] " + summaryVerb + "失败：" + message, "warn");
                    return;
                }

                VisionPointStatus =
                    $"已通过 MCP {summaryVerb}：相对 [{relativeX}, {relativeY}]，屏幕 ({screenX}, {screenY})，模型建议动作={SafeValue(_lastVisionAction)}，目标={SafeValue(_lastVisionTargetHint)}";
                MainWindow.PostProgramInfo(
                    $"[UiCoarseVision] 已通过 MCP {summaryVerb}：({screenX}, {screenY})。",
                    "ok");
            }
            catch (Exception ex)
            {
                VisionPointStatus = summaryVerb + "异常：" + ex.Message;
                MainWindow.PostProgramInfo("[UiCoarseVision] " + summaryVerb + "异常：" + ex.Message, "error");
            }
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

        private async void BtnObserve_Click(object sender, RoutedEventArgs e)
        {
            if (_observeRunning)
            {
                MainWindow.PostProgramInfo("[UiRuntime] 观察流程正在进行，请稍候。", "warn");
                return;
            }

            _observeRunning = true;
            try
            {
                if (!TryParseObserveDelaySeconds(ObserveDelaySecondsText, out var delaySeconds, out var error))
                {
                    ObserveStatus = error;
                    MainWindow.PostProgramInfo("[UiRuntime] " + error, "warn");
                    return;
                }

                if (delaySeconds > 0)
                {
                    for (var remaining = delaySeconds; remaining > 0; remaining--)
                    {
                        ObserveStatus = $"{remaining} 秒后开始观察，请切到目标界面。";
                        await Task.Delay(1000).ConfigureAwait(true);
                    }
                }

                ObserveStatus = "观察中...";
                var response = await AgentMcpBridgeClient.Instance.UiRuntimeObserveAsync(
                    lane: ManualLane,
                    scope: ObserveScope,
                    windowTitleContains: WindowTitleContains,
                    includeChildren: IncludeChildren,
                    maxChildren: ObserveMaxChildren,
                    includeOcr: IncludeOcr,
                    maxCandidates: ObserveMaxCandidates,
                    includeImages: true).ConfigureAwait(true);

                LatestResponseJson = BuildResponseOutput("观察", response);
                ApplyObserveResult(response);
                MainWindow.PostProgramInfo("[UiRuntime] 已完成本地观察。", "info");
            }
            catch (Exception ex)
            {
                ObserveStatus = "观察失败";
                LatestResponseJson = BuildExceptionOutput("观察", ex.Message);
                MainWindow.PostProgramInfo("[UiRuntime] 观察异常：" + ex.Message, "error");
            }
            finally
            {
                _observeRunning = false;
            }
        }

        private async void BtnExecuteSelected_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedCandidate == null)
            {
                MainWindow.PostProgramInfo("[UiRuntime] 请先选择候选元素。", "warn");
                return;
            }

            if (string.IsNullOrWhiteSpace(_runtimeId))
            {
                MainWindow.PostProgramInfo("[UiRuntime] 当前没有可用 runtimeId，请先观察。", "warn");
                return;
            }

            if (string.Equals(ActionName, "set_text", StringComparison.OrdinalIgnoreCase) &&
                string.IsNullOrWhiteSpace(ActionText))
            {
                MainWindow.PostProgramInfo("[UiRuntime] set_text 需要输入文本。", "warn");
                return;
            }

            try
            {
                var response = await AgentMcpBridgeClient.Instance.UiRuntimeExecuteAsync(
                    runtimeId: _runtimeId,
                    targetId: SelectedCandidate.TargetId,
                    action: ActionName,
                    text: ActionText,
                    confirmed: ActionConfirmed,
                    lane: ManualLane,
                    idempotencyKey: string.Empty,
                    retries: 1,
                    verifyTimeoutMs: 900,
                    verifyTitleContains: VerifyTitleContains).ConfigureAwait(true);

                LatestResponseJson = BuildResponseOutput("执行", response);
                var ok = response.Value<bool?>("ok") ?? false;
                var message = response.Value<string>("message") ?? "未知错误";
                ExecuteStatus = ok
                    ? $"执行成功：{SelectedCandidate.TargetId} / {ActionName}"
                    : "执行失败：" + message;

                MainWindow.PostProgramInfo(
                    ok
                        ? "[UiRuntime] 已执行候选元素：" + SelectedCandidate.TargetId
                        : "[UiRuntime] 执行失败：" + message,
                    ok ? "ok" : "warn");
            }
            catch (Exception ex)
            {
                ExecuteStatus = "执行异常：" + ex.Message;
                LatestResponseJson = BuildExceptionOutput("执行", ex.Message);
                MainWindow.PostProgramInfo("[UiRuntime] 执行异常：" + ex.Message, "error");
            }
        }

        private async void BtnVerify_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var response = await AgentMcpBridgeClient.Instance.UiRuntimeVerifyAsync(
                    lane: ManualLane,
                    scope: ObserveScope,
                    windowTitleContains: WindowTitleContains,
                    expectedTitleContains: VerifyTitleContains,
                    expectedTextContains: VerifyTextContains,
                    requireTargetVisible: RequireTargetVisible,
                    includeChildren: false,
                    maxChildren: 60,
                    includeOcr: IncludeOcr).ConfigureAwait(true);

                LatestResponseJson = BuildResponseOutput("验收", response);
                var ok = response.Value<bool?>("ok") ?? false;
                VerifyStatus = ok ? "验收通过" : "验收未通过";
                MainWindow.PostProgramInfo(ok ? "[UiRuntime] 验收通过。" : "[UiRuntime] 验收未通过。", ok ? "ok" : "warn");
            }
            catch (Exception ex)
            {
                VerifyStatus = "验收异常：" + ex.Message;
                LatestResponseJson = BuildExceptionOutput("验收", ex.Message);
                MainWindow.PostProgramInfo("[UiRuntime] 验收异常：" + ex.Message, "error");
            }
        }

        private void ApplyObserveResult(JObject response)
        {
            var ok = response.Value<bool?>("ok") ?? false;
            _lastObserveResponse = ok ? (response?.DeepClone() as JObject) : null;
            if (!ok)
            {
                _runtimeId = string.Empty;
                _snapshotId = string.Empty;
                _rawImageBase64 = string.Empty;
                _annotatedImageBase64 = string.Empty;
                ResetVisionPointState("请先发送截图到 Dify 并获得 click_point 点位。");
                ObserveStatus = response.Value<string>("message") ?? "观察失败";
                CandidateStatus = "暂无候选";
                SessionSummary = "当前没有有效观察会话";
                SelectedCandidateSummary = "请调整观察范围或标题过滤后重试。";
                DifyVisionStatus = "请先完成一次有效观察，再发送截图到 Dify。";
                ExecuteStatus = "尚未执行";
                VerifyStatus = "尚未验收";
                Candidates.Clear();
                PreviewImage = null;
                return;
            }

            _runtimeId = response.Value<string>("runtimeId") ?? string.Empty;
            _snapshotId = response.Value<string>("snapshotId") ?? string.Empty;
            _rawImageBase64 = response.Value<string>("imageBase64") ?? string.Empty;
            _annotatedImageBase64 = response.Value<string>("annotatedImageBase64") ?? string.Empty;
            ResetVisionPointState("当前截图已刷新，等待 Dify 返回新的 click_point 点位。");
            ObserveStatus = string.IsNullOrWhiteSpace(_runtimeId)
                ? "观察完成"
                : "runtimeId=" + _runtimeId;
            SessionSummary = string.IsNullOrWhiteSpace(_snapshotId)
                ? "观察完成"
                : $"runtimeId={_runtimeId}，snapshotId={_snapshotId}";
            DifyVisionStatus = HasDifyImageSource()
                ? "已准备当前截图和目标，可发送到 Dify。"
                : "当前观察未返回图片，无法发送到 Dify。";
            ExecuteStatus = "请选择候选目标并执行动作。";
            VerifyStatus = "执行动作后可做验收。";

            RefreshPreviewImage();

            Candidates.Clear();
            if (response["candidates"] is JArray candidates)
            {
                foreach (var item in candidates.OfType<JObject>())
                    Candidates.Add(new UiRuntimeCandidateDisplayItem(item));
            }

            CandidateStatus = "共 " + Candidates.Count + " 个候选";
            SelectedCandidate = Candidates.FirstOrDefault();
            RefreshSelectedCandidateSummary();
        }

        private void RefreshPreviewImage()
        {
            var base64 = ShowAnnotatedImage && !string.IsNullOrWhiteSpace(_annotatedImageBase64)
                ? _annotatedImageBase64
                : _rawImageBase64;
            PreviewImage = DecodeBase64Image(base64);
        }

        private void RefreshSelectedCandidateSummary()
        {
            if (SelectedCandidate == null)
            {
                SelectedCandidateSummary = "先观察界面，再从候选列表中选择目标。";
                return;
            }

            SelectedCandidateSummary =
                $"当前目标：{SelectedCandidate.TargetId} / {SelectedCandidate.Type} / Ref={SafeValue(SelectedCandidate.RefId)} / 文本={SafeValue(SelectedCandidate.Text)}";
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

            error = "当前观察没有返回可发送的截图。";
            return false;
        }

        private void ApplyVisionResult(string resultJson)
        {
            if (string.IsNullOrWhiteSpace(resultJson))
            {
                ResetVisionPointState("Dify 未返回标准结果，当前没有可验证点位。");
                return;
            }

            try
            {
                var token = JToken.Parse(resultJson);
                if (token is not JObject jo)
                {
                    ResetVisionPointState("Dify 返回结果不是对象，当前没有可验证点位。");
                    return;
                }

                _lastVisionDecision = jo.Value<string>("decision") ?? string.Empty;
                _lastVisionAction = jo.Value<string>("action") ?? string.Empty;
                _lastVisionTargetHint = jo.Value<string>("target_hint") ?? string.Empty;

                if (!string.Equals(_lastVisionDecision, "click_point", StringComparison.OrdinalIgnoreCase))
                {
                    var reason = jo.Value<string>("reason");
                    ResetVisionPointState(
                        $"Dify 返回 {SafeValue(_lastVisionDecision)}，当前没有可执行的点位。{(string.IsNullOrWhiteSpace(reason) ? string.Empty : " 原因：" + NormalizeSingleLine(reason))}");
                    return;
                }

                if (jo["point_2d"] is not JArray pointArray ||
                    pointArray.Count != 2 ||
                    !TryReadInt(pointArray[0], out var relativeX) ||
                    !TryReadInt(pointArray[1], out var relativeY))
                {
                    ResetVisionPointState("Dify 返回了 click_point，但 point_2d 无效。");
                    return;
                }

                _lastVisionPointX = relativeX;
                _lastVisionPointY = relativeY;

                if (TryResolveVisionPoint(out _, out _, out var screenX, out var screenY, out _))
                {
                    VisionPointStatus =
                        $"最近点位：相对 [{relativeX}, {relativeY}]，屏幕 ({screenX}, {screenY})，建议动作={SafeValue(_lastVisionAction)}，目标={SafeValue(_lastVisionTargetHint)}";
                    return;
                }

                VisionPointStatus =
                    $"最近点位：相对 [{relativeX}, {relativeY}]，建议动作={SafeValue(_lastVisionAction)}，目标={SafeValue(_lastVisionTargetHint)}；等待有效截图坐标映射。";
            }
            catch (Exception ex)
            {
                ResetVisionPointState("解析 Dify 点位失败：" + ex.Message);
            }
        }

        private void ResetVisionPointState(string status)
        {
            _lastVisionDecision = string.Empty;
            _lastVisionAction = string.Empty;
            _lastVisionPointX = null;
            _lastVisionPointY = null;
            _lastVisionTargetHint = string.Empty;
            VisionPointStatus = status;
        }

        private bool TryResolveVisionPoint(out int relativeX, out int relativeY, out int screenX, out int screenY, out string error)
        {
            relativeX = 0;
            relativeY = 0;
            screenX = 0;
            screenY = 0;
            error = string.Empty;

            if (!string.Equals(_lastVisionDecision, "click_point", StringComparison.OrdinalIgnoreCase) ||
                _lastVisionPointX == null ||
                _lastVisionPointY == null)
            {
                error = "当前没有可执行的 click_point 点位，请先发送截图到 Dify。";
                return false;
            }

            if (_lastObserveResponse?["capture"] is not JObject capture)
            {
                error = "当前没有有效截图范围，无法换算屏幕坐标。";
                return false;
            }

            var left = capture.Value<int?>("left") ?? 0;
            var top = capture.Value<int?>("top") ?? 0;
            var width = capture.Value<int?>("width") ?? 0;
            var height = capture.Value<int?>("height") ?? 0;
            if (width <= 0 || height <= 0)
            {
                error = "截图范围无效，无法换算屏幕坐标。";
                return false;
            }

            relativeX = _lastVisionPointX.Value;
            relativeY = _lastVisionPointY.Value;
            var maxX = left + Math.Max(width - 1, 0);
            var maxY = top + Math.Max(height - 1, 0);
            screenX = left + (int)Math.Round(relativeX * width / 1000.0, MidpointRounding.AwayFromZero);
            screenY = top + (int)Math.Round(relativeY * height / 1000.0, MidpointRounding.AwayFromZero);
            screenX = Math.Max(left, Math.Min(maxX, screenX));
            screenY = Math.Max(top, Math.Min(maxY, screenY));
            return true;
        }

        private bool TryGetCurrentCaptureBounds(out int left, out int top, out int width, out int height, out string error)
        {
            left = 0;
            top = 0;
            width = 0;
            height = 0;
            error = string.Empty;

            if (_lastObserveResponse?["capture"] is not JObject capture)
            {
                error = "当前没有有效截图范围，无法发送移动鼠标请求。";
                return false;
            }

            left = capture.Value<int?>("left") ?? 0;
            top = capture.Value<int?>("top") ?? 0;
            width = capture.Value<int?>("width") ?? 0;
            height = capture.Value<int?>("height") ?? 0;
            if (width <= 0 || height <= 0)
            {
                error = "当前截图范围无效，无法发送移动鼠标请求。";
                return false;
            }

            return true;
        }

        private static bool TryReadInt(JToken token, out int value)
        {
            value = 0;
            if (token == null || token.Type == JTokenType.Null)
                return false;

            if (token.Type == JTokenType.Integer)
            {
                value = token.Value<int>();
                return true;
            }

            return int.TryParse(token.ToString(), out value);
        }

        private static string BuildVisionWorkflowOutput(UiCoarseVisionWorkflowResult result)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"时间：{DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine("阶段：Dify 图像点击定位");
            sb.AppendLine("结果：" + (result?.Succeeded == true ? "成功" : "失败"));
            sb.AppendLine();
            sb.AppendLine("摘要");
            sb.AppendLine("----------------------------------------");
            AppendKeyValue(sb, "目标", result?.Goal);
            AppendKeyValue(sb, "图片来源", result?.ImageKind);
            AppendKeyValue(sb, "截图文件", result?.ImageFilePath);
            AppendKeyValue(sb, "WorkflowRunId", result?.WorkflowRunId);
            AppendKeyValue(sb, "TaskId", result?.TaskId);
            AppendKeyValue(sb, "CommandCatalogVersion", TryExtractCommandCatalogVersion(result?.CommandCatalogJson), showIfEmpty: true);
            AppendKeyValue(sb, "点击结果", TryExtractVisionDecisionSummary(result?.ResultJson), showIfEmpty: true);
            AppendKeyValue(sb, "标准结果", TruncateSingleLine(result?.ResultJson, 180), showIfEmpty: true);
            AppendKeyValue(sb, "错误信息", result?.ErrorMessage);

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
                sb.AppendLine("Command Catalog JSON");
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

        private static string TryExtractVisionDecisionSummary(string resultJson)
        {
            if (string.IsNullOrWhiteSpace(resultJson))
                return string.Empty;

            try
            {
                var token = JToken.Parse(resultJson);
                if (token is not JObject jo)
                    return string.Empty;

                var decision = jo.Value<string>("decision") ?? string.Empty;
                var action = jo.Value<string>("action") ?? string.Empty;
                var point = jo["point_2d"] is JArray pointArray
                    ? "[" + string.Join(", ", pointArray.Select(x => x.ToString())) + "]"
                    : string.Empty;
                var targetHint = jo.Value<string>("target_hint") ?? string.Empty;
                var reason = jo.Value<string>("reason") ?? string.Empty;

                var parts = new List<string>();
                if (!string.IsNullOrWhiteSpace(decision))
                    parts.Add("decision=" + decision);
                if (!string.IsNullOrWhiteSpace(action))
                    parts.Add("action=" + action);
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
                case "执行":
                    AppendExecuteSummary(sb, response);
                    break;
                case "验收":
                    AppendVerifySummary(sb, response);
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

        private static void AppendExecuteSummary(StringBuilder sb, JObject response)
        {
            AppendKeyValue(sb, "目标元素", BuildTargetSummary(response));
            AppendKeyValue(sb, "执行动作", response.Value<string>("action") ?? response["detail"]?["action"]?.ToString());
            AppendKeyValue(sb, "目标来源", BuildExecuteSourceSummary(response));
            AppendKeyValue(sb, "动作验收", DescribeBool(response.Value<bool?>("verified")));
            AppendKeyValue(sb, "尝试次数", BuildAttemptSummary(response));
            AppendKeyValue(sb, "幂等复用", DescribeBool(response.Value<bool?>("deduplicated")));
            AppendKeyValue(sb, "执行说明", response.Value<string>("message"));
            AppendKeyValue(sb, "验收说明", response.Value<string>("verifyMessage"));
            AppendKeyValue(sb, "错误位置", response.Value<string>("where"));
            AppendDetailSummary(sb, response["detail"]);
        }

        private static void AppendVerifySummary(StringBuilder sb, JObject response)
        {
            AppendKeyValue(sb, "当前窗口标题", response.Value<string>("currentTitle"));
            AppendKeyValue(sb, "标题匹配", DescribeBool(response.Value<bool?>("titleMatched")));
            AppendKeyValue(sb, "文本匹配", DescribeBool(response.Value<bool?>("textMatched")));
            AppendKeyValue(sb, "目标可见", DescribeBool(response.Value<bool?>("targetVisible")));
            AppendKeyValue(sb, "候选数量", response.Value<int?>("candidateCount")?.ToString());
            AppendKeyValue(sb, "期望标题包含", response.Value<string>("expectedTitleContains"));
            AppendKeyValue(sb, "期望文本包含", response.Value<string>("expectedTextContains"));
            AppendKeyValue(sb, "OCR 摘录", TruncateSingleLine(response.Value<string>("ocrText"), 140));
            AppendKeyValue(sb, "OCR 异常", response.Value<string>("ocrError"));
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

        private static string BuildTargetSummary(JObject response)
        {
            var targetId = response.Value<string>("targetId");
            var targetType = response.Value<string>("targetType");
            var targetText = response.Value<string>("targetText");
            var parts = new List<string>();

            if (!string.IsNullOrWhiteSpace(targetId))
                parts.Add(targetId);
            if (!string.IsNullOrWhiteSpace(targetType))
                parts.Add(targetType);
            if (!string.IsNullOrWhiteSpace(targetText))
                parts.Add("文本=" + TruncateSingleLine(targetText, 40));

            return parts.Count == 0 ? string.Empty : string.Join(" / ", parts);
        }

        private static string BuildExecuteSourceSummary(JObject response)
        {
            var source = response.Value<string>("source");
            var refId = response.Value<string>("refId");
            if (!string.IsNullOrWhiteSpace(source) && !string.IsNullOrWhiteSpace(refId))
                return source + " / Ref=" + refId;
            if (!string.IsNullOrWhiteSpace(source))
                return source;
            if (!string.IsNullOrWhiteSpace(refId))
                return "Ref=" + refId;
            return string.Empty;
        }

        private static string BuildAttemptSummary(JObject response)
        {
            var attemptsUsed = response.Value<int?>("attemptsUsed");
            var retries = response.Value<int?>("retries");
            if (attemptsUsed == null && retries == null)
                return string.Empty;

            if (attemptsUsed != null && retries != null)
                return $"{attemptsUsed} 次，允许重试 {retries} 次";
            if (attemptsUsed != null)
                return attemptsUsed + " 次";
            return "允许重试 " + retries + " 次";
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

        private static bool TryParseObserveDelaySeconds(string raw, out int seconds, out string error)
        {
            return TryParseDelaySeconds(raw, 60, out seconds, out error);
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

    public sealed class UiRuntimeCandidateDisplayItem
    {
        public UiRuntimeCandidateDisplayItem(JObject raw)
        {
            TargetId = raw.Value<string>("targetId") ?? string.Empty;
            RefId = raw.Value<string>("refId") ?? string.Empty;
            Type = raw.Value<string>("type") ?? string.Empty;
            Text = raw.Value<string>("text") ?? string.Empty;
            Source = raw.Value<string>("source") ?? string.Empty;

            var left = raw.Value<int?>("left") ?? 0;
            var top = raw.Value<int?>("top") ?? 0;
            var width = raw.Value<int?>("width") ?? 0;
            var height = raw.Value<int?>("height") ?? 0;
            BoundsText = string.Format("{0},{1},{2},{3}", left, top, width, height);
        }

        public string TargetId { get; }
        public string RefId { get; }
        public string Type { get; }
        public string Text { get; }
        public string Source { get; }
        public string BoundsText { get; }
    }
}
