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
        private const string DefaultDifyCoarseTask =
            "请根据目标、整屏截图、extra_hint 与 screen_json，判断下一步最值得细看的区域或窗口，以推进目标完成。";

        public ObservableCollection<UiRuntimeCandidateDisplayItem> Candidates { get; } =
            new ObservableCollection<UiRuntimeCandidateDisplayItem>();

        public IReadOnlyList<string> ScopeOptions { get; } =
            new[] { "foreground_window", "window_title", "full_screen" };

        public IReadOnlyList<string> ActionOptions { get; } =
            new[] { "click", "activate", "set_text", "close" };

        private string _observeScope = "foreground_window";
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
        private string _difyCoarseTask = DefaultDifyCoarseTask;
        private string _difyVisionDelaySecondsText = "0";
        private string _difyVisionStatus = "发送到 Dify 前会先重新抓图；如需切换目标界面，可直接使用下方延时触发，再让模型判断下一步更该细看 desktop、taskbar 还是某个 window。";
        private string _difyCoarseExtraHint = string.Empty;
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

        public UiRuntimeView()
        {
            InitializeComponent();
            DataContext = this;
            RefreshDifyCoarseExtraHint();
            Unloaded += UiRuntimeView_Unloaded;
        }

        public event PropertyChangedEventHandler PropertyChanged;

        public string ObserveScope
        {
            get => _observeScope;
            set
            {
                if (SetField(ref _observeScope, value))
                    RefreshDifyCoarseExtraHint();
            }
        }

        public string WindowTitleContains
        {
            get => _windowTitleContains;
            set
            {
                if (SetField(ref _windowTitleContains, value))
                    RefreshDifyCoarseExtraHint();
            }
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

        public string DifyCoarseExtraHint
        {
            get => _difyCoarseExtraHint;
            set => SetField(ref _difyCoarseExtraHint, value);
        }

        public string DifyCoarseTask
        {
            get => _difyCoarseTask;
            set => SetField(ref _difyCoarseTask, value);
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

        private void BtnCopyDifyExtraHint_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var text = DifyCoarseExtraHint ?? string.Empty;
                if (string.IsNullOrWhiteSpace(text))
                {
                    MainWindow.PostProgramInfo("[UiRuntime] 当前没有可复制的 extra_hint。", "warn");
                    return;
                }

                Clipboard.SetText(text);
                MainWindow.PostProgramInfo("[UiRuntime] 已复制 Dify 区域路由 extra_hint。", "ok");
            }
            catch (Exception ex)
            {
                MainWindow.PostProgramInfo("[UiRuntime] 复制 extra_hint 失败：" + ex.Message, "error");
            }
        }

        private void BtnCopyDifyScreenJson_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var screenJson = BuildDifyScreenJson();
                if (screenJson == null)
                {
                    MainWindow.PostProgramInfo("[UiCoarseVision] 当前没有可复制的 screen_json，请先观察界面。", "warn");
                    return;
                }

                Clipboard.SetText(screenJson.ToString(Formatting.Indented));
                MainWindow.PostProgramInfo("[UiCoarseVision] 已复制当前 coarse screen_json。", "ok");
            }
            catch (Exception ex)
            {
                MainWindow.PostProgramInfo("[UiCoarseVision] 复制 screen_json 失败：" + ex.Message, "error");
            }
        }

        private async void BtnRunDifyCoarseVision_Click(object sender, RoutedEventArgs e)
        {
            if (_difyVisionRunning)
            {
                MainWindow.PostProgramInfo("[UiCoarseVision] 图像 workflow 正在执行，请稍候。", "warn");
                return;
            }

            if (_observeRunning)
            {
                MainWindow.PostProgramInfo("[UiCoarseVision] 本地观察正在进行，请稍候再触发图像 workflow。", "warn");
                return;
            }

            if (string.IsNullOrWhiteSpace(DifyCoarseTask))
            {
                MainWindow.PostProgramInfo("[UiCoarseVision] 请先填写区域路由任务。", "warn");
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
                        DifyVisionStatus = $"{remaining} 秒后发送截图到 Dify，请切到目标界面。";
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
                        includeOcr: IncludeOcr,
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

                var screenJson = BuildDifyScreenJson();
                if (screenJson == null)
                {
                    DifyVisionStatus = "当前没有可发送的 screen_json。";
                    MainWindow.PostProgramInfo("[UiCoarseVision] 当前没有可发送的 screen_json。", "warn");
                    return;
                }

                DifyVisionStatus = "正在发送截图到 Dify...";
                var result = await UiCoarseVisionWorkflowService.Instance.RunAsync(
                    new UiCoarseVisionWorkflowRequest
                    {
                        ImageBase64 = imageBase64,
                        ImageKind = imageKind,
                        Task = DifyCoarseTask,
                        ExtraHint = DifyCoarseExtraHint,
                        ScreenJson = screenJson.ToString(Formatting.None)
                    }).ConfigureAwait(true);

                LatestResponseJson = BuildVisionWorkflowOutput(result);
                if (result.Succeeded)
                {
                    var routingSummary = TryExtractVisionDecisionSummary(result.ResultJson);
                    DifyVisionStatus = string.IsNullOrWhiteSpace(routingSummary)
                        ? "Dify 图像 workflow 已返回结果。"
                        : "Dify 图像 workflow 已返回：" + routingSummary;
                    MainWindow.PostProgramInfo("[UiCoarseVision] 图像 workflow 返回成功。", "ok");
                }
                else
                {
                    DifyVisionStatus = "Dify 图像 workflow 失败：" + SafeValue(result.ErrorMessage);
                    MainWindow.PostProgramInfo("[UiCoarseVision] 图像 workflow 失败：" + SafeValue(result.ErrorMessage), "warn");
                }
            }
            catch (Exception ex)
            {
                DifyVisionStatus = "Dify 图像 workflow 异常：" + ex.Message;
                LatestResponseJson = BuildExceptionOutput("Dify 区域路由", ex.Message);
                MainWindow.PostProgramInfo("[UiCoarseVision] 图像 workflow 异常：" + ex.Message, "error");
            }
            finally
            {
                _difyVisionRunning = false;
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
            ObserveStatus = string.IsNullOrWhiteSpace(_runtimeId)
                ? "观察完成"
                : "runtimeId=" + _runtimeId;
            SessionSummary = string.IsNullOrWhiteSpace(_snapshotId)
                ? "观察完成"
                : $"runtimeId={_runtimeId}，snapshotId={_snapshotId}";
            DifyVisionStatus = HasDifyImageSource()
                ? "已准备当前截图、extra_hint 和 screen_json，可发送到 Dify。"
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

        private void RefreshDifyCoarseExtraHint()
        {
            DifyCoarseExtraHint = UiCoarseRecognitionHintBuilder.BuildExtraHint(
                ObserveScope,
                WindowTitleContains);
        }

        private JObject BuildDifyScreenJson()
        {
            if (_lastObserveResponse == null || !(_lastObserveResponse.Value<bool?>("ok") ?? false))
                return null;

            var capture = _lastObserveResponse["capture"] as JObject;
            var candidates = _lastObserveResponse["candidates"] as JArray;
            var windowTitles = _lastObserveResponse["windowTitles"] as JArray;
            var topWindows = _lastObserveResponse["topWindows"] as JArray;
            var ocr = _lastObserveResponse["ocr"] as JObject;
            var scope = _lastObserveResponse.Value<string>("scope") ?? ObserveScope ?? string.Empty;
            var desktopRegion = BuildDesktopRegion(capture, scope);
            var taskbarRegion = BuildTaskbarRegion(capture, scope);
            var windowTargets = BuildRoutingWindows(topWindows, candidates);
            var targets = BuildRoutingTargets(desktopRegion, taskbarRegion, windowTargets);

            var result = new JObject
            {
                ["goal"] = DifyCoarseTask ?? string.Empty,
                ["schemaVersion"] = "ui-screen-region-router.v1",
                ["routingMode"] = "screen_region_router",
                ["runtimeId"] = _lastObserveResponse.Value<string>("runtimeId") ?? string.Empty,
                ["snapshotId"] = _lastObserveResponse.Value<string>("snapshotId") ?? string.Empty,
                ["scope"] = scope,
                ["windowTitleContains"] = WindowTitleContains ?? string.Empty,
                ["targetTitle"] = _lastObserveResponse.Value<string>("targetTitle") ?? string.Empty,
                ["targetVisible"] = _lastObserveResponse.Value<bool?>("targetVisible") ?? false,
                ["candidateCount"] = candidates?.Count ?? 0,
                ["ocrPreview"] = ocr?.Value<string>("text") ?? string.Empty,
                ["selectionContract"] = new JObject
                {
                    ["allowedDecisionTypes"] = new JArray("inspect_target", "need_human"),
                    ["allowedTargetKinds"] = new JArray("desktop", "taskbar", "window"),
                    ["preferredTargetsField"] = "targets",
                    ["outputExample"] = new JObject
                    {
                        ["decision"] = "inspect_target",
                        ["targetKind"] = "desktop",
                        ["targetId"] = "R_DESKTOP",
                        ["reason"] = "目标更可能从桌面入口进入。"
                    }
                }
            };

            if (capture != null)
            {
                result["capture"] = new JObject
                {
                    ["left"] = capture.Value<int?>("left") ?? 0,
                    ["top"] = capture.Value<int?>("top") ?? 0,
                    ["width"] = capture.Value<int?>("width") ?? 0,
                    ["height"] = capture.Value<int?>("height") ?? 0
                };
            }

            if (windowTitles != null)
            {
                result["windowTitles"] = new JArray(
                    windowTitles
                        .Values<string>()
                        .Where(x => !string.IsNullOrWhiteSpace(x))
                        .Take(12));
            }

            result["targets"] = targets;
            result["regions"] = new JObject
            {
                ["desktop"] = desktopRegion,
                ["taskbar"] = taskbarRegion
            };
            result["windows"] = windowTargets;

            if (candidates != null && candidates.Count > 0)
            {
                var normalizedCandidates = new JArray();
                foreach (var item in candidates.OfType<JObject>().Take(20))
                {
                    normalizedCandidates.Add(new JObject
                    {
                        ["targetId"] = item.Value<string>("targetId") ?? string.Empty,
                        ["refId"] = item.Value<string>("refId") ?? string.Empty,
                        ["type"] = item.Value<string>("type") ?? string.Empty,
                        ["text"] = item.Value<string>("text") ?? string.Empty,
                        ["source"] = item.Value<string>("source") ?? string.Empty,
                        ["visible"] = item.Value<bool?>("visible") ?? false,
                        ["enabled"] = item.Value<bool?>("enabled") ?? false,
                        ["left"] = item.Value<int?>("left") ?? 0,
                        ["top"] = item.Value<int?>("top") ?? 0,
                        ["width"] = item.Value<int?>("width") ?? 0,
                        ["height"] = item.Value<int?>("height") ?? 0
                    });
                }

                result["currentCandidates"] = normalizedCandidates;
            }

            return result;
        }

        private static JObject BuildDesktopRegion(JObject capture, string scope)
        {
            var desktopBounds = BuildDesktopBounds(capture, scope);
            var available = string.Equals(scope, "full_screen", StringComparison.OrdinalIgnoreCase);
            return new JObject
            {
                ["targetKind"] = "desktop",
                ["targetId"] = "R_DESKTOP",
                ["displayName"] = "桌面",
                ["available"] = available,
                ["visible"] = available,
                ["enabled"] = available,
                ["left"] = desktopBounds.Value<int?>("left") ?? 0,
                ["top"] = desktopBounds.Value<int?>("top") ?? 0,
                ["width"] = desktopBounds.Value<int?>("width") ?? 0,
                ["height"] = desktopBounds.Value<int?>("height") ?? 0,
                ["hint"] = "桌面图标、快捷方式与桌面空白区域。适合查找“此电脑”、回收站、桌面快捷方式等入口。",
                ["summary"] = "当目标更像桌面图标或桌面入口时，应优先细看 desktop。",
                ["bounds"] = desktopBounds
            };
        }

        private static JObject BuildTaskbarRegion(JObject capture, string scope)
        {
            var taskbarBounds = BuildTaskbarBounds(capture, scope);
            var available = string.Equals(scope, "full_screen", StringComparison.OrdinalIgnoreCase);
            return new JObject
            {
                ["targetKind"] = "taskbar",
                ["targetId"] = "R_TASKBAR",
                ["displayName"] = "任务栏",
                ["available"] = available,
                ["visible"] = available,
                ["enabled"] = available,
                ["left"] = taskbarBounds.Value<int?>("left") ?? 0,
                ["top"] = taskbarBounds.Value<int?>("top") ?? 0,
                ["width"] = taskbarBounds.Value<int?>("width") ?? 0,
                ["height"] = taskbarBounds.Value<int?>("height") ?? 0,
                ["hint"] = "任务栏、开始按钮、固定应用按钮与托盘区域。适合查找资源管理器、开始菜单或已固定程序入口。",
                ["summary"] = "当目标更像任务栏入口、开始入口或固定程序入口时，应优先细看 taskbar。",
                ["bounds"] = taskbarBounds
            };
        }

        private static JObject BuildDesktopBounds(JObject capture, string scope)
        {
            var fullBounds = BuildBoundsObject(
                capture?.Value<int?>("left") ?? 0,
                capture?.Value<int?>("top") ?? 0,
                capture?.Value<int?>("width") ?? 0,
                capture?.Value<int?>("height") ?? 0);
            if (!string.Equals(scope, "full_screen", StringComparison.OrdinalIgnoreCase))
                return fullBounds;

            var taskbarBounds = BuildTaskbarBounds(capture, scope);
            var captureLeft = capture?.Value<int?>("left") ?? 0;
            var captureTop = capture?.Value<int?>("top") ?? 0;
            var captureWidth = capture?.Value<int?>("width") ?? 0;
            var captureHeight = capture?.Value<int?>("height") ?? 0;
            var taskbarLeft = taskbarBounds.Value<int?>("left") ?? captureLeft;
            var taskbarTop = taskbarBounds.Value<int?>("top") ?? captureTop + captureHeight - 48;
            var taskbarWidth = taskbarBounds.Value<int?>("width") ?? captureWidth;
            var taskbarHeight = taskbarBounds.Value<int?>("height") ?? 48;

            if (taskbarHeight > 0 && taskbarWidth >= captureWidth && taskbarTop > captureTop)
            {
                return BuildBoundsObject(
                    captureLeft,
                    captureTop,
                    captureWidth,
                    Math.Max(0, taskbarTop - captureTop));
            }

            if (taskbarWidth > 0 && taskbarLeft > captureLeft)
            {
                return BuildBoundsObject(
                    captureLeft,
                    captureTop,
                    Math.Max(0, taskbarLeft - captureLeft),
                    captureHeight);
            }

            return fullBounds;
        }

        private static JObject BuildTaskbarBounds(JObject capture, string scope)
        {
            var captureLeft = capture?.Value<int?>("left") ?? 0;
            var captureTop = capture?.Value<int?>("top") ?? 0;
            var captureWidth = capture?.Value<int?>("width") ?? 0;
            var captureHeight = capture?.Value<int?>("height") ?? 0;

            if (!string.Equals(scope, "full_screen", StringComparison.OrdinalIgnoreCase))
                return BuildBoundsObject(0, 0, 0, 0);

            try
            {
                var workArea = SystemParameters.WorkArea;
                var heightDelta = Math.Max(0, captureHeight - (int)Math.Round(workArea.Height));
                var widthDelta = Math.Max(0, captureWidth - (int)Math.Round(workArea.Width));

                if (heightDelta >= 24 && heightDelta <= 160)
                {
                    return BuildBoundsObject(
                        captureLeft,
                        captureTop + captureHeight - heightDelta,
                        captureWidth,
                        heightDelta);
                }

                if (widthDelta >= 24 && widthDelta <= 220)
                {
                    return BuildBoundsObject(
                        captureLeft + captureWidth - widthDelta,
                        captureTop,
                        widthDelta,
                        captureHeight);
                }
            }
            catch
            {
            }

            return BuildBoundsObject(
                captureLeft,
                Math.Max(captureTop, captureTop + captureHeight - 48),
                captureWidth,
                Math.Min(48, captureHeight));
        }

        private static JObject BuildBoundsObject(int left, int top, int width, int height)
        {
            return new JObject
            {
                ["left"] = left,
                ["top"] = top,
                ["width"] = Math.Max(0, width),
                ["height"] = Math.Max(0, height)
            };
        }

        private static JArray BuildRoutingWindows(JArray topWindows, JArray candidates)
        {
            var output = new JArray();
            if (topWindows != null)
            {
                var index = 0;
                foreach (var item in topWindows.OfType<JObject>().Take(16))
                {
                    if (item.Value<bool?>("isShellWindow") == true)
                    {
                        index++;
                        continue;
                    }

                    var title = item.Value<string>("title") ?? string.Empty;
                    var processName = item.Value<string>("processName") ?? string.Empty;
                    output.Add(new JObject
                    {
                        ["targetKind"] = "window",
                        ["targetId"] = item.Value<string>("windowId") ?? string.Empty,
                        ["windowId"] = item.Value<string>("windowId") ?? string.Empty,
                        ["displayName"] = string.IsNullOrWhiteSpace(title) ? "窗口" : title,
                        ["title"] = title,
                        ["className"] = item.Value<string>("className") ?? string.Empty,
                        ["processName"] = processName,
                        ["left"] = item.Value<int?>("left") ?? 0,
                        ["top"] = item.Value<int?>("top") ?? 0,
                        ["width"] = item.Value<int?>("width") ?? 0,
                        ["height"] = item.Value<int?>("height") ?? 0,
                        ["bounds"] = BuildBoundsObject(
                            item.Value<int?>("left") ?? 0,
                            item.Value<int?>("top") ?? 0,
                            item.Value<int?>("width") ?? 0,
                            item.Value<int?>("height") ?? 0),
                        ["visible"] = item.Value<bool?>("visible") ?? false,
                        ["enabled"] = item.Value<bool?>("enabled") ?? false,
                        ["isForeground"] = item.Value<bool?>("isForeground") ?? false,
                        ["windowOrder"] = index,
                        ["summary"] = BuildWindowSummary(title, processName, item.Value<bool?>("isForeground") ?? false)
                    });
                    index++;
                }
            }

            if (output.Count == 0 && candidates != null)
            {
                foreach (var item in candidates.OfType<JObject>())
                {
                    if (!string.Equals(item.Value<string>("type"), "window", StringComparison.OrdinalIgnoreCase))
                        continue;

                    output.Add(new JObject
                    {
                        ["targetKind"] = "window",
                        ["targetId"] = item.Value<string>("targetId") ?? string.Empty,
                        ["windowId"] = item.Value<string>("targetId") ?? string.Empty,
                        ["displayName"] = item.Value<string>("text") ?? "窗口",
                        ["title"] = item.Value<string>("text") ?? string.Empty,
                        ["className"] = item["selector"]?["className"]?.ToString() ?? string.Empty,
                        ["processName"] = item["selector"]?["processName"]?.ToString() ?? string.Empty,
                        ["left"] = item.Value<int?>("left") ?? 0,
                        ["top"] = item.Value<int?>("top") ?? 0,
                        ["width"] = item.Value<int?>("width") ?? 0,
                        ["height"] = item.Value<int?>("height") ?? 0,
                        ["bounds"] = BuildBoundsObject(
                            item.Value<int?>("left") ?? 0,
                            item.Value<int?>("top") ?? 0,
                            item.Value<int?>("width") ?? 0,
                            item.Value<int?>("height") ?? 0),
                        ["visible"] = item.Value<bool?>("visible") ?? false,
                        ["enabled"] = item.Value<bool?>("enabled") ?? false,
                        ["isForeground"] = false,
                        ["windowOrder"] = output.Count,
                        ["summary"] = BuildWindowSummary(
                            item.Value<string>("text") ?? string.Empty,
                            item["selector"]?["processName"]?.ToString() ?? string.Empty,
                            false)
                    });
                }
            }

            return output;
        }

        private static JArray BuildRoutingTargets(JObject desktopRegion, JObject taskbarRegion, JArray windowTargets)
        {
            var targets = new JArray();
            if (desktopRegion != null)
                targets.Add(desktopRegion.DeepClone());
            if (taskbarRegion != null)
                targets.Add(taskbarRegion.DeepClone());
            if (windowTargets != null)
            {
                foreach (var item in windowTargets)
                    targets.Add(item.DeepClone());
            }

            return targets;
        }

        private static string BuildWindowSummary(string title, string processName, bool isForeground)
        {
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(title))
                parts.Add("标题=" + title);
            if (!string.IsNullOrWhiteSpace(processName))
                parts.Add("进程=" + processName);
            if (isForeground)
                parts.Add("当前前台窗口");
            return string.Join("，", parts);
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

        private static string BuildVisionWorkflowOutput(UiCoarseVisionWorkflowResult result)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"时间：{DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            sb.AppendLine("阶段：Dify 区域路由");
            sb.AppendLine("结果：" + (result?.Succeeded == true ? "成功" : "失败"));
            sb.AppendLine();
            sb.AppendLine("摘要");
            sb.AppendLine("----------------------------------------");
            AppendKeyValue(sb, "任务", result?.Task);
            AppendKeyValue(sb, "图片来源", result?.ImageKind);
            AppendKeyValue(sb, "截图文件", result?.ImageFilePath);
            AppendKeyValue(sb, "WorkflowRunId", result?.WorkflowRunId);
            AppendKeyValue(sb, "TaskId", result?.TaskId);
            AppendKeyValue(sb, "路由结果", TryExtractVisionDecisionSummary(result?.ResultJson), showIfEmpty: true);
            AppendKeyValue(sb, "标准结果", TruncateSingleLine(result?.ResultJson, 180), showIfEmpty: true);
            AppendKeyValue(sb, "错误信息", result?.ErrorMessage);
            AppendKeyValue(sb, "extra_hint 摘录", TruncateSingleLine(result?.ExtraHint, 180));
            AppendKeyValue(sb, "screen_json 摘录", TruncateSingleLine(result?.ScreenJson, 220));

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

            if (!string.IsNullOrWhiteSpace(result?.ScreenJson))
            {
                sb.AppendLine();
                sb.AppendLine("screen_json");
                sb.AppendLine("----------------------------------------");
                sb.AppendLine(PrettyPrintPossibleJson(result.ScreenJson));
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
                var targetKind = jo.Value<string>("targetKind") ?? string.Empty;
                var targetId = jo.Value<string>("targetId") ?? string.Empty;
                var reason = jo.Value<string>("reason") ?? string.Empty;

                var parts = new List<string>();
                if (!string.IsNullOrWhiteSpace(decision))
                    parts.Add("decision=" + decision);
                if (!string.IsNullOrWhiteSpace(targetKind))
                    parts.Add("targetKind=" + targetKind);
                if (!string.IsNullOrWhiteSpace(targetId))
                    parts.Add("targetId=" + targetId);
                if (!string.IsNullOrWhiteSpace(reason))
                    parts.Add("reason=" + TruncateSingleLine(reason, 80));

                return string.Join("，", parts);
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
