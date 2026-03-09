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
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace EW_Assistant.Views
{
    /// <summary>
    /// 本地 UI 运行时调试页：观察、候选预览、手动执行与验收。
    /// </summary>
    public partial class UiRuntimeView : UserControl, INotifyPropertyChanged
    {
        public ObservableCollection<UiRuntimeCandidateDisplayItem> Candidates { get; } =
            new ObservableCollection<UiRuntimeCandidateDisplayItem>();

        public IReadOnlyList<string> ScopeOptions { get; } =
            new[] { "foreground_window", "window_title", "full_screen" };

        private string _lane = "manual";
        private string _observeScope = "foreground_window";
        private string _windowTitleContains = string.Empty;
        private bool _includeChildren = true;
        private bool _includeOcr = true;
        private bool _showAnnotatedImage = true;
        private int _maxChildren = 120;
        private int _maxCandidates = 80;
        private string _taskText = string.Empty;
        private string _actionName = "click";
        private string _actionText = string.Empty;
        private bool _actionConfirmed;
        private string _verifyTitleContains = string.Empty;
        private string _verifyTextContains = string.Empty;
        private bool _requireTargetVisible = true;
        private string _observeStatus = "尚未观察";
        private string _candidateStatus = "暂无候选";
        private string _decisionPayloadPreview = string.Empty;
        private string _rawObserveJson = string.Empty;
        private string _rawExecuteJson = string.Empty;
        private string _rawVerifyJson = string.Empty;
        private BitmapImage _previewImage;
        private UiRuntimeCandidateDisplayItem _selectedCandidate;

        private string _runtimeId = string.Empty;
        private string _snapshotId = string.Empty;
        private string _rawImageBase64 = string.Empty;
        private string _annotatedImageBase64 = string.Empty;

        public UiRuntimeView()
        {
            InitializeComponent();
            DataContext = this;
        }

        public event PropertyChangedEventHandler PropertyChanged;

        public string Lane
        {
            get => _lane;
            set
            {
                if (SetField(ref _lane, value))
                    BuildDecisionPayloadPreview();
            }
        }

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

        public int MaxChildren
        {
            get => _maxChildren;
            set => SetField(ref _maxChildren, value);
        }

        public int MaxCandidates
        {
            get => _maxCandidates;
            set => SetField(ref _maxCandidates, value);
        }

        public string TaskText
        {
            get => _taskText;
            set
            {
                if (SetField(ref _taskText, value))
                    BuildDecisionPayloadPreview();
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

        public string CandidateStatus
        {
            get => _candidateStatus;
            set => SetField(ref _candidateStatus, value);
        }

        public string DecisionPayloadPreview
        {
            get => _decisionPayloadPreview;
            set => SetField(ref _decisionPayloadPreview, value);
        }

        public string RawObserveJson
        {
            get => _rawObserveJson;
            set => SetField(ref _rawObserveJson, value);
        }

        public string RawExecuteJson
        {
            get => _rawExecuteJson;
            set => SetField(ref _rawExecuteJson, value);
        }

        public string RawVerifyJson
        {
            get => _rawVerifyJson;
            set => SetField(ref _rawVerifyJson, value);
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
                    BuildDecisionPayloadPreview();
            }
        }

        private async void BtnObserve_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                ObserveStatus = "观察中...";
                var response = await AgentMcpBridgeClient.Instance.UiRuntimeObserveAsync(
                    lane: Lane,
                    scope: ObserveScope,
                    windowTitleContains: WindowTitleContains,
                    includeChildren: IncludeChildren,
                    maxChildren: MaxChildren,
                    includeOcr: IncludeOcr,
                    maxCandidates: MaxCandidates,
                    includeImages: true).ConfigureAwait(true);

                RawObserveJson = response.ToString(Formatting.Indented);
                ApplyObserveResult(response);
                MainWindow.PostProgramInfo("[UiRuntime] 已完成本地观察。", "info");
            }
            catch (Exception ex)
            {
                ObserveStatus = "观察失败";
                MainWindow.PostProgramInfo("[UiRuntime] 观察异常：" + ex.Message, "error");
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

            try
            {
                var response = await AgentMcpBridgeClient.Instance.UiRuntimeExecuteAsync(
                    runtimeId: _runtimeId,
                    targetId: SelectedCandidate.TargetId,
                    action: ActionName,
                    text: ActionText,
                    confirmed: ActionConfirmed,
                    lane: Lane,
                    idempotencyKey: string.Empty,
                    retries: 1,
                    verifyTimeoutMs: 900,
                    verifyTitleContains: VerifyTitleContains).ConfigureAwait(true);

                RawExecuteJson = response.ToString(Formatting.Indented);
                var ok = response.Value<bool?>("ok") ?? false;
                var message = response.Value<string>("message") ?? "未知错误";
                MainWindow.PostProgramInfo(
                    ok
                        ? "[UiRuntime] 已执行候选元素：" + SelectedCandidate.TargetId
                        : "[UiRuntime] 执行失败：" + message,
                    ok ? "ok" : "warn");
            }
            catch (Exception ex)
            {
                MainWindow.PostProgramInfo("[UiRuntime] 执行异常：" + ex.Message, "error");
            }
        }

        private async void BtnVerify_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var response = await AgentMcpBridgeClient.Instance.UiRuntimeVerifyAsync(
                    lane: Lane,
                    scope: ObserveScope,
                    windowTitleContains: WindowTitleContains,
                    expectedTitleContains: VerifyTitleContains,
                    expectedTextContains: VerifyTextContains,
                    requireTargetVisible: RequireTargetVisible,
                    includeChildren: false,
                    maxChildren: 60,
                    includeOcr: IncludeOcr).ConfigureAwait(true);

                RawVerifyJson = response.ToString(Formatting.Indented);
                var ok = response.Value<bool?>("ok") ?? false;
                MainWindow.PostProgramInfo(ok ? "[UiRuntime] 验收通过。" : "[UiRuntime] 验收未通过。", ok ? "ok" : "warn");
            }
            catch (Exception ex)
            {
                MainWindow.PostProgramInfo("[UiRuntime] 验收异常：" + ex.Message, "error");
            }
        }

        private void BtnCopyDecisionPayload_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(DecisionPayloadPreview))
                {
                    MainWindow.PostProgramInfo("[UiRuntime] 当前没有可复制的决策输入。", "warn");
                    return;
                }

                Clipboard.SetText(DecisionPayloadPreview);
                MainWindow.PostProgramInfo("[UiRuntime] 已复制决策输入。", "info");
            }
            catch (Exception ex)
            {
                MainWindow.PostProgramInfo("[UiRuntime] 复制失败：" + ex.Message, "error");
            }
        }

        private void ApplyObserveResult(JObject response)
        {
            var ok = response.Value<bool?>("ok") ?? false;
            if (!ok)
            {
                ObserveStatus = response.Value<string>("message") ?? "观察失败";
                CandidateStatus = "暂无候选";
                Candidates.Clear();
                PreviewImage = null;
                DecisionPayloadPreview = string.Empty;
                return;
            }

            _runtimeId = response.Value<string>("runtimeId") ?? string.Empty;
            _snapshotId = response.Value<string>("snapshotId") ?? string.Empty;
            _rawImageBase64 = response.Value<string>("imageBase64") ?? string.Empty;
            _annotatedImageBase64 = response.Value<string>("annotatedImageBase64") ?? string.Empty;
            ObserveStatus = string.IsNullOrWhiteSpace(_runtimeId)
                ? "观察完成"
                : "runtimeId=" + _runtimeId;

            RefreshPreviewImage();

            Candidates.Clear();
            if (response["candidates"] is JArray candidates)
            {
                foreach (var item in candidates.OfType<JObject>())
                {
                    Candidates.Add(new UiRuntimeCandidateDisplayItem(item));
                }
            }

            CandidateStatus = "共 " + Candidates.Count + " 个候选";
            SelectedCandidate = Candidates.FirstOrDefault();
            BuildDecisionPayloadPreview();
        }

        private void BuildDecisionPayloadPreview()
        {
            if (Candidates.Count == 0)
            {
                DecisionPayloadPreview = string.Empty;
                return;
            }

            var payload = new JObject
            {
                ["task"] = TaskText ?? string.Empty,
                ["runtimeId"] = _runtimeId,
                ["snapshotId"] = _snapshotId,
                ["lane"] = Lane ?? "default",
                ["selectedTargetId"] = SelectedCandidate?.TargetId ?? string.Empty,
                ["riskRules"] = new JArray
                {
                    "必须从 candidates[].targetId 中选择 targetId。",
                    "优先选择 visible=true 且 enabled=true 的元素。",
                    "优先使用带 refId 的稳定元素；若没有 refId，再使用 selector 或 hwnd。",
                    "禁止输出候选列表之外的新目标。"
                },
                ["actionConstraints"] = new JObject
                {
                    ["preferredAction"] = ActionName ?? "click",
                    ["text"] = ActionText ?? string.Empty,
                    ["confirmed"] = ActionConfirmed
                },
                ["verifyHints"] = new JObject
                {
                    ["titleContains"] = VerifyTitleContains ?? string.Empty,
                    ["textContains"] = VerifyTextContains ?? string.Empty,
                    ["requireTargetVisible"] = RequireTargetVisible
                },
                ["candidates"] = new JArray(Candidates.Select(x => x.ToDecisionJObject()))
            };

            DecisionPayloadPreview = payload.ToString(Formatting.Indented);
        }

        private void RefreshPreviewImage()
        {
            var base64 = ShowAnnotatedImage && !string.IsNullOrWhiteSpace(_annotatedImageBase64)
                ? _annotatedImageBase64
                : _rawImageBase64;
            PreviewImage = DecodeBase64Image(base64);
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
            Raw = raw;
            TargetId = raw.Value<string>("targetId") ?? string.Empty;
            RefId = raw.Value<string>("refId") ?? string.Empty;
            Type = raw.Value<string>("type") ?? string.Empty;
            Text = raw.Value<string>("text") ?? string.Empty;
            Source = raw.Value<string>("source") ?? string.Empty;
            Confidence = raw.Value<double?>("confidence") ?? 0;

            var left = raw.Value<int?>("left") ?? 0;
            var top = raw.Value<int?>("top") ?? 0;
            var width = raw.Value<int?>("width") ?? 0;
            var height = raw.Value<int?>("height") ?? 0;
            BoundsText = string.Format("{0},{1},{2},{3}", left, top, width, height);
            ConfidenceText = Confidence.ToString("0.000");
        }

        public JObject Raw { get; }
        public string TargetId { get; }
        public string RefId { get; }
        public string Type { get; }
        public string Text { get; }
        public string Source { get; }
        public double Confidence { get; }
        public string ConfidenceText { get; }
        public string BoundsText { get; }

        public JObject ToDecisionJObject()
        {
            var payload = new JObject
            {
                ["targetId"] = TargetId,
                ["refId"] = RefId,
                ["type"] = Type,
                ["text"] = Text,
                ["source"] = Source,
                ["confidence"] = Confidence,
                ["bbox"] = Raw["bbox"]?.DeepClone()
            };

            if (Raw["selector"] != null)
                payload["selector"] = Raw["selector"].DeepClone();
            if (Raw["hwnd"] != null)
                payload["hwnd"] = Raw["hwnd"].DeepClone();
            if (Raw["enabled"] != null)
                payload["enabled"] = Raw["enabled"].DeepClone();
            if (Raw["visible"] != null)
                payload["visible"] = Raw["visible"].DeepClone();

            return payload;
        }
    }
}
