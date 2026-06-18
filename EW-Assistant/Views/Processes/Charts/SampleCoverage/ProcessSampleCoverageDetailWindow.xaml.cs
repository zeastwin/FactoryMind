using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace EW_Assistant.Views.Processes
{
    public partial class ProcessSampleCoverageDetailWindow : Window
    {
        public ProcessSampleCoverageDetailWindow(ProcessSampleCoverageDetailViewModel viewModel)
        {
            InitializeComponent();
            ViewModel = viewModel ?? new ProcessSampleCoverageDetailViewModel();
            DataContext = ViewModel;
        }

        public ProcessSampleCoverageDetailViewModel ViewModel { get; }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            var workArea = SystemParameters.WorkArea;
            MaxWidth = Math.Max(MinWidth, workArea.Width * 0.96);
            MaxHeight = Math.Max(MinHeight, workArea.Height * 0.94);
            Width = Math.Min(Width, MaxWidth);
            Height = Math.Min(Height, MaxHeight);
            Left = workArea.Left + Math.Max(0, (workArea.Width - Width) / 2);
            Top = workArea.Top + Math.Max(0, (workArea.Height - Height) / 2);
        }

        private void CloseWindowButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e == null || e.ChangedButton != MouseButton.Left)
                return;

            try
            {
                DragMove();
                e.Handled = true;
            }
            catch
            {
            }
        }
    }

    public sealed class ProcessSampleCoverageDetailViewModel
    {
        public ProcessSampleCoverageDetailViewModel()
            : this(
                string.Empty,
                "--",
                "--",
                "--",
                "--",
                "--",
                "--",
                "--",
                Brushes.Transparent,
                Enumerable.Empty<ProcessDashboardRecentTrendItem>(),
                Enumerable.Empty<ProcessDashboardJumpItem>(),
                0)
        {
        }

        public ProcessSampleCoverageDetailViewModel(
            string scopeText,
            string uniqueSnText,
            string activeDateText,
            string recentStatusText,
            string recentStatusDetailText,
            string recentWindowText,
            string recentConcernRateText,
            string periodConcernRateText,
            Brush recentStatusBrush,
            IEnumerable<ProcessDashboardRecentTrendItem> trendItems,
            IEnumerable<ProcessDashboardJumpItem> jumpItems,
            int riskItemCount)
        {
            ScopeText = scopeText ?? string.Empty;
            UniqueSnText = string.IsNullOrWhiteSpace(uniqueSnText) ? "--" : uniqueSnText;
            ActiveDateText = string.IsNullOrWhiteSpace(activeDateText) ? "--" : activeDateText;
            RecentStatusText = string.IsNullOrWhiteSpace(recentStatusText) ? "--" : recentStatusText;
            RecentStatusDetailText = recentStatusDetailText ?? string.Empty;
            RecentWindowText = string.IsNullOrWhiteSpace(recentWindowText) ? "--" : recentWindowText;
            RecentConcernRateText = string.IsNullOrWhiteSpace(recentConcernRateText) ? "--" : recentConcernRateText;
            PeriodConcernRateText = string.IsNullOrWhiteSpace(periodConcernRateText) ? "--" : periodConcernRateText;

            var trends = (trendItems ?? Enumerable.Empty<ProcessDashboardRecentTrendItem>())
                .Where(x => x != null)
                .ToList();
            var jumps = (jumpItems ?? Enumerable.Empty<ProcessDashboardJumpItem>())
                .Where(x => x != null)
                .ToList();

            RecentConcernPercentValue = ClampPercent(ParsePercent(RecentConcernRateText));
            PeriodConcernPercentValue = ClampPercent(ParsePercent(PeriodConcernRateText));
            BaselineDeltaText = BuildDeltaText(RecentConcernPercentValue, PeriodConcernPercentValue);
            DeltaBrush = ResolveDeltaBrush(RecentConcernPercentValue, PeriodConcernPercentValue);

            var uniqueCount = ParseCount(UniqueSnText);
            var trendCount = trends.Count;
            var totalTrendSamples = trends.Sum(x => Math.Max(0, x.SampleCount));
            var recentTrendCount = trends.Count(x => x.IsRecentWindow);
            var statusBrush = recentStatusBrush ?? Brushes.Transparent;

            QualityText = ResolveQualityText(uniqueCount, trendCount, riskItemCount, RecentConcernPercentValue, PeriodConcernPercentValue);
            QualityBrush = ResolveQualityBrush(uniqueCount, trendCount, riskItemCount, RecentConcernPercentValue, PeriodConcernPercentValue, statusBrush);
            QualityDetailText = BuildQualityDetailText(uniqueCount, trendCount, riskItemCount, RecentStatusText, RecentStatusDetailText);

            StatItems = new List<ProcessSampleCoverageStatItem>
            {
                new ProcessSampleCoverageStatItem("近期窗口", RecentWindowText, statusBrush),
                new ProcessSampleCoverageStatItem("有效趋势日", trendCount > 0 ? trendCount.ToString(CultureInfo.InvariantCulture) + " 天" : "暂无", CreateBrush("#2563EB")),
                new ProcessSampleCoverageStatItem("趋势样本合计", totalTrendSamples > 0 ? FormatCount(totalTrendSamples) : "--", CreateBrush("#0F766E")),
                new ProcessSampleCoverageStatItem("风险承接", riskItemCount > 0 ? riskItemCount.ToString(CultureInfo.InvariantCulture) + " 项" : "未形成", riskItemCount > 0 ? CreateBrush("#DC2626") : CreateBrush("#10B981"))
            };

            var maxSample = Math.Max(1, trends.Max(x => Math.Max(0, x.SampleCount)));
            TrendItems = trends
                .Select(x => new ProcessSampleCoverageTrendItem(x, maxSample))
                .ToList();
            HasTrendItems = TrendItems.Count > 0;
            HasNoTrendItems = !HasTrendItems;
            TrendSummaryText = trendCount <= 0
                ? "暂无有效生产日"
                : trendCount.ToString(CultureInfo.InvariantCulture)
                    + " 天 · 近期 "
                    + recentTrendCount.ToString(CultureInfo.InvariantCulture)
                    + " 天";

            JumpItems = jumps
                .Select(x => new ProcessSampleCoverageJumpItem(x))
                .ToList();
            HasJumpItems = JumpItems.Count > 0;
            HasNoJumpItems = !HasJumpItems;
        }

        public string ScopeText { get; }
        public string UniqueSnText { get; }
        public string ActiveDateText { get; }
        public string RecentStatusText { get; }
        public string RecentStatusDetailText { get; }
        public string RecentWindowText { get; }
        public string RecentConcernRateText { get; }
        public string PeriodConcernRateText { get; }
        public double RecentConcernPercentValue { get; }
        public double PeriodConcernPercentValue { get; }
        public string BaselineDeltaText { get; }
        public Brush DeltaBrush { get; }
        public string QualityText { get; }
        public string QualityDetailText { get; }
        public Brush QualityBrush { get; }
        public IList<ProcessSampleCoverageStatItem> StatItems { get; }
        public IList<ProcessSampleCoverageTrendItem> TrendItems { get; }
        public bool HasTrendItems { get; }
        public bool HasNoTrendItems { get; }
        public string TrendSummaryText { get; }
        public IList<ProcessSampleCoverageJumpItem> JumpItems { get; }
        public bool HasJumpItems { get; }
        public bool HasNoJumpItems { get; }

        private static string ResolveQualityText(int uniqueCount, int trendCount, int riskItemCount, double recentRate, double periodRate)
        {
            if (uniqueCount <= 0)
                return "样本待补齐";

            if (trendCount <= 0)
                return "趋势样本不足";

            if (riskItemCount > 0)
                return "可用但需复核";

            if (recentRate > periodRate + 5)
                return "近期波动抬升";

            return "可支撑判断";
        }

        private static Brush ResolveQualityBrush(int uniqueCount, int trendCount, int riskItemCount, double recentRate, double periodRate, Brush fallbackBrush)
        {
            if (uniqueCount <= 0 || trendCount <= 0)
                return CreateBrush("#F59E0B");

            if (riskItemCount > 0 || recentRate > periodRate + 5)
                return CreateBrush("#DC2626");

            return fallbackBrush == null || fallbackBrush == Brushes.Transparent
                ? CreateBrush("#10B981")
                : fallbackBrush;
        }

        private static string BuildQualityDetailText(
            int uniqueCount,
            int trendCount,
            int riskItemCount,
            string recentStatusText,
            string recentStatusDetailText)
        {
            if (uniqueCount <= 0)
                return "当前没有形成出站记录和压力曲线均可对齐的 SN，后续判断需要先补齐数据。";

            if (trendCount <= 0)
                return "已有完整 SN 样本，但还没有足够的有效生产日进入趋势带，适合先看样本来源是否连续。";

            if (riskItemCount > 0)
                return "样本已经可以支撑判断，同时风险关注清单已形成条目，说明这些样本还需要继续承接到风险复核。";

            return FirstNonEmpty(
                recentStatusDetailText,
                "近期状态为“" + FirstNonEmpty(recentStatusText, "已完成") + "”，当前样本连续性和关注率对照可以支撑本轮判断。");
        }

        private static string BuildDeltaText(double recentRate, double periodRate)
        {
            var delta = recentRate - periodRate;
            if (Math.Abs(delta) < 0.05)
                return "接近基线";

            return delta > 0
                ? "高于基线 " + delta.ToString("0.#", CultureInfo.InvariantCulture) + "pp"
                : "低于基线 " + Math.Abs(delta).ToString("0.#", CultureInfo.InvariantCulture) + "pp";
        }

        private static Brush ResolveDeltaBrush(double recentRate, double periodRate)
        {
            var delta = recentRate - periodRate;
            if (delta > 5)
                return CreateBrush("#DC2626");

            if (delta > 0.05)
                return CreateBrush("#F59E0B");

            return CreateBrush("#10B981");
        }

        private static int ParseCount(string text)
        {
            var match = Regex.Match(text ?? string.Empty, @"\d[\d,]*");
            if (!match.Success)
                return 0;

            int value;
            return int.TryParse(match.Value.Replace(",", string.Empty), NumberStyles.Integer, CultureInfo.InvariantCulture, out value)
                ? value
                : 0;
        }

        private static double ParsePercent(string text)
        {
            var match = Regex.Match(text ?? string.Empty, @"-?\d+(?:\.\d+)?");
            if (!match.Success)
                return 0;

            double value;
            return double.TryParse(match.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                ? value
                : 0;
        }

        private static double ClampPercent(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
                return 0;

            return Math.Max(0, Math.Min(100, value));
        }

        private static string FormatCount(int value)
        {
            return value.ToString("N0", CultureInfo.InvariantCulture);
        }

        private static string FirstNonEmpty(params string[] values)
        {
            foreach (var value in values ?? Array.Empty<string>())
            {
                if (!string.IsNullOrWhiteSpace(value))
                    return value;
            }

            return string.Empty;
        }

        internal static Brush CreateBrush(string hex)
        {
            try
            {
                return (Brush)new BrushConverter().ConvertFromString(hex);
            }
            catch
            {
                return Brushes.Transparent;
            }
        }
    }

    public sealed class ProcessSampleCoverageStatItem
    {
        public ProcessSampleCoverageStatItem(string label, string value, Brush brush)
        {
            Label = label ?? string.Empty;
            Value = value ?? string.Empty;
            Brush = brush ?? Brushes.Transparent;
        }

        public string Label { get; }
        public string Value { get; }
        public Brush Brush { get; }
    }

    public sealed class ProcessSampleCoverageTrendItem
    {
        public ProcessSampleCoverageTrendItem(ProcessDashboardRecentTrendItem source, int maxSample)
        {
            source = source ?? new ProcessDashboardRecentTrendItem();
            DateText = source.DateText ?? string.Empty;
            ConcernRateText = string.IsNullOrWhiteSpace(source.ConcernRateText) ? "--" : source.ConcernRateText;
            SampleText = string.IsNullOrWhiteSpace(source.SampleText)
                ? "有效样本 " + source.SampleCount.ToString(CultureInfo.InvariantCulture)
                : source.SampleText;
            SamplePercentValue = Math.Max(4, Math.Min(100, Math.Max(0, source.SampleCount) * 100d / Math.Max(1, maxSample)));
            PressureCurveText = "曲线 " + source.PressureCurveCount.ToString(CultureInfo.InvariantCulture);
            ConcernCurveText = "关注 " + source.ConcernCurveCount.ToString(CultureInfo.InvariantCulture)
                + " / "
                + source.PressureCurveCount.ToString(CultureInfo.InvariantCulture);
            SampleDetailText = SampleText + " · " + PressureCurveText;
            WindowTag = source.IsRecentWindow ? "近期" : "历史";
            AccentBrush = source.BarBrush ?? ResolveConcernBrush(source.ConcernRateValue);
            CardBackgroundBrush = ProcessSampleCoverageDetailViewModel.CreateBrush(source.IsRecentWindow ? "#EFF6FF" : "#FFFFFF");
            CardBorderBrush = ProcessSampleCoverageDetailViewModel.CreateBrush(source.IsRecentWindow ? "#BFDBFE" : "#E2E8F0");
        }

        public string DateText { get; }
        public string ConcernRateText { get; }
        public string SampleText { get; }
        public double SamplePercentValue { get; }
        public string PressureCurveText { get; }
        public string ConcernCurveText { get; }
        public string SampleDetailText { get; }
        public string WindowTag { get; }
        public Brush AccentBrush { get; }
        public Brush CardBackgroundBrush { get; }
        public Brush CardBorderBrush { get; }

        private static Brush ResolveConcernBrush(double rate)
        {
            if (rate >= 30)
                return ProcessSampleCoverageDetailViewModel.CreateBrush("#DC2626");

            if (rate >= 10)
                return ProcessSampleCoverageDetailViewModel.CreateBrush("#F59E0B");

            return ProcessSampleCoverageDetailViewModel.CreateBrush("#10B981");
        }
    }

    public sealed class ProcessSampleCoverageJumpItem
    {
        public ProcessSampleCoverageJumpItem(ProcessDashboardJumpItem source)
        {
            source = source ?? new ProcessDashboardJumpItem();
            Name = source.Name ?? string.Empty;
            CountText = source.CountText ?? string.Empty;
            PercentText = source.PercentText ?? string.Empty;
            PercentValue = Math.Max(0, Math.Min(100, source.PercentValue));
            Fill = source.BarBrush ?? Brushes.Transparent;
            ValueText = string.Join(" · ", new[] { CountText, PercentText }.Where(x => !string.IsNullOrWhiteSpace(x)));
            MeaningText = ResolveMeaningText(Name);
        }

        public string Name { get; }
        public string CountText { get; }
        public string PercentText { get; }
        public double PercentValue { get; }
        public Brush Fill { get; }
        public string ValueText { get; }
        public string MeaningText { get; }

        private static string ResolveMeaningText(string name)
        {
            if (ContainsAny(name, "正常"))
                return "可作为样本稳定性的正向支撑。";

            if (ContainsAny(name, "异常"))
                return "这部分曲线会进入关注率，是判断近期是否抬升的关键来源。";

            if (ContainsAny(name, "未出现", "无效"))
                return "需要区分真实未跳变和采集/识别缺口，通常优先回看原始曲线。";

            return "用于解释完整样本中的曲线状态占比。";
        }

        private static bool ContainsAny(string text, params string[] keywords)
        {
            var source = text ?? string.Empty;
            return (keywords ?? Array.Empty<string>()).Any(x => !string.IsNullOrWhiteSpace(x)
                && source.IndexOf(x, StringComparison.OrdinalIgnoreCase) >= 0);
        }
    }
}
