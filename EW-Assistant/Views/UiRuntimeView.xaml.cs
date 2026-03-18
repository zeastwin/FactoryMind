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
    /// 本地 UI 最小闭环页：观察、选目标、执行、验收。
    /// </summary>
    public partial class UiRuntimeView : UserControl, INotifyPropertyChanged
    {
        private const string ManualLane = "manual";
        private const int ObserveMaxChildren = 120;
        private const int ObserveMaxCandidates = 80;

        public ObservableCollection<UiRuntimeCandidateDisplayItem> Candidates { get; } =
            new ObservableCollection<UiRuntimeCandidateDisplayItem>();

        public IReadOnlyList<string> ScopeOptions { get; } =
            new[] { "foreground_window", "window_title", "full_screen" };

        public IReadOnlyList<string> ActionOptions { get; } =
            new[] { "click", "activate", "set_text", "close" };

        private string _observeScope = "foreground_window";
        private string _windowTitleContains = string.Empty;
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
        private string _latestResponseJson = string.Empty;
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

        public string LatestResponseJson
        {
            get => _latestResponseJson;
            set => SetField(ref _latestResponseJson, value);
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

        private async void BtnObserve_Click(object sender, RoutedEventArgs e)
        {
            try
            {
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
                LatestResponseJson = $"[{DateTime.Now:HH:mm:ss}] 观察异常{Environment.NewLine}{ex.Message}";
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
                LatestResponseJson = $"[{DateTime.Now:HH:mm:ss}] 执行异常{Environment.NewLine}{ex.Message}";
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
                LatestResponseJson = $"[{DateTime.Now:HH:mm:ss}] 验收异常{Environment.NewLine}{ex.Message}";
                MainWindow.PostProgramInfo("[UiRuntime] 验收异常：" + ex.Message, "error");
            }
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
                ObserveStatus = response.Value<string>("message") ?? "观察失败";
                CandidateStatus = "暂无候选";
                SessionSummary = "当前没有有效观察会话";
                SelectedCandidateSummary = "请调整观察范围或标题过滤后重试。";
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
            var header = $"[{DateTime.Now:HH:mm:ss}] {stage}";
            if (response == null)
                return header;

            return header + Environment.NewLine + response.ToString(Formatting.Indented);
        }

        private static string SafeValue(string value)
        {
            return string.IsNullOrWhiteSpace(value) ? "-" : value;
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
