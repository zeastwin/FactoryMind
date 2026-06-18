using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace EW_Assistant.Views.Processes
{
    public partial class ProcessKeyFactorsDetailWindow : Window
    {
        public ProcessKeyFactorsDetailWindow(ProcessKeyFactorsDetailViewModel viewModel)
        {
            InitializeComponent();
            ViewModel = viewModel ?? new ProcessKeyFactorsDetailViewModel();
            DataContext = ViewModel;
        }

        public ProcessKeyFactorsDetailViewModel ViewModel { get; }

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

        private void Window_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (IsInsideSecondaryFactorCard(e.OriginalSource as DependencyObject))
                return;

            CloseSecondaryFactorDropdowns(null);
        }

        private void SecondaryFactorButton_Checked(object sender, RoutedEventArgs e)
        {
            var button = sender as ToggleButton;
            CloseSecondaryFactorDropdowns(button);
            SetSecondaryFactorCardZIndex(button, 100);
        }

        private void SecondaryFactorButton_Unchecked(object sender, RoutedEventArgs e)
        {
            SetSecondaryFactorCardZIndex(sender as ToggleButton, 0);
        }

        private void CloseSecondaryFactorDropdowns(ToggleButton except)
        {
            foreach (var button in FindVisualChildren<ToggleButton>(this))
            {
                if (button == except)
                    continue;

                if (button.Name == "SecondaryFactorButton")
                {
                    button.IsChecked = false;
                    SetSecondaryFactorCardZIndex(button, 0);
                }
            }
        }

        private static void SetSecondaryFactorCardZIndex(DependencyObject source, int zIndex)
        {
            var root = FindTaggedAncestor(source, "SecondaryFactorCard");
            if (root != null)
                Panel.SetZIndex(root, zIndex);

            var presenter = FindVisualAncestor<ContentPresenter>(root ?? source);
            if (presenter != null)
                Panel.SetZIndex(presenter, zIndex);
        }

        private static bool IsInsideSecondaryFactorCard(DependencyObject source)
        {
            return FindTaggedAncestor(source, "SecondaryFactorCard") != null;
        }

        private static FrameworkElement FindTaggedAncestor(DependencyObject source, string tag)
        {
            var current = source;
            while (current != null)
            {
                var element = current as FrameworkElement;
                if (string.Equals(element?.Tag as string, tag, StringComparison.OrdinalIgnoreCase))
                    return element;

                current = VisualTreeHelper.GetParent(current);
            }

            return null;
        }

        private static T FindVisualAncestor<T>(DependencyObject source)
            where T : DependencyObject
        {
            var current = source;
            while (current != null)
            {
                var typed = current as T;
                if (typed != null)
                    return typed;

                current = VisualTreeHelper.GetParent(current);
            }

            return null;
        }

        private static IEnumerable<T> FindVisualChildren<T>(DependencyObject root)
            where T : DependencyObject
        {
            if (root == null)
                yield break;

            var count = VisualTreeHelper.GetChildrenCount(root);
            for (var index = 0; index < count; index++)
            {
                var child = VisualTreeHelper.GetChild(root, index);
                var typed = child as T;
                if (typed != null)
                    yield return typed;

                foreach (var nested in FindVisualChildren<T>(child))
                    yield return nested;
            }
        }
    }

    public sealed class ProcessKeyFactorsDetailViewModel
    {
        public ProcessKeyFactorsDetailViewModel()
            : this(string.Empty, Enumerable.Empty<ProcessFactorItem>())
        {
        }

        public ProcessKeyFactorsDetailViewModel(string scopeText, IEnumerable<ProcessFactorItem> factors)
        {
            ScopeText = scopeText ?? string.Empty;
            var source = (factors ?? Enumerable.Empty<ProcessFactorItem>())
                .Where(x => x != null)
                .Select((x, index) => ProcessKeyFactorViewItem.FromFactor(x, index))
                .OrderByDescending(x => x.FocusRank)
                .ThenByDescending(x => x.EvidenceCount)
                .ThenBy(x => x.SortIndex)
                .ToList();

            if (source.Count == 0)
            {
                source.Add(new ProcessKeyFactorViewItem
                {
                    Factor = "当前关注项",
                    HeatText = "暂无",
                    SummaryText = "当前未形成关键因子关注项",
                    AccentBrush = CreateBrush("#10B981")
                });
            }

            var maxEvidence = Math.Max(1, source.Max(x => x.EvidenceCount));
            foreach (var item in source)
            {
                item.EvidencePercentValue = Math.Max(0, Math.Min(100, item.EvidenceCount * 100d / maxEvidence));
            }

            Items = source;
            PriorityItems = source.Take(3).ToList();
            for (var index = 0; index < PriorityItems.Count; index++)
                PriorityItems[index].PriorityLabel = "TOP " + (index + 1).ToString(CultureInfo.InvariantCulture);

            SecondaryItems = source.Skip(3).ToList();
            HasSecondaryItems = SecondaryItems.Count > 0;
            SummaryText = "共 " + source.Count.ToString(CultureInfo.InvariantCulture) + " 项";
            SecondarySummaryText = SecondaryItems.Count.ToString(CultureInfo.InvariantCulture) + " 项";
            LevelDistribution = BuildLevelDistribution(source);
            SourceDistribution = BuildSourceDistribution(source);
        }

        public string ScopeText { get; }
        public IList<ProcessKeyFactorViewItem> Items { get; }
        public IList<ProcessKeyFactorViewItem> PriorityItems { get; }
        public IList<ProcessKeyFactorViewItem> SecondaryItems { get; }
        public bool HasSecondaryItems { get; }
        public string SummaryText { get; }
        public string SecondarySummaryText { get; }
        public ProcessKeyFactorDistribution LevelDistribution { get; }
        public ProcessKeyFactorDistribution SourceDistribution { get; }

        private static ProcessKeyFactorDistribution BuildLevelDistribution(IList<ProcessKeyFactorViewItem> items)
        {
            var bars = (items ?? new List<ProcessKeyFactorViewItem>())
                .GroupBy(x => string.IsNullOrWhiteSpace(x.HeatText) ? "未标注" : x.HeatText, StringComparer.OrdinalIgnoreCase)
                .Select(x => new ProcessKeyFactorDistributionBar
                {
                    Label = x.Key,
                    Value = x.Count(),
                    Fill = x.Select(item => item.AccentBrush).FirstOrDefault() ?? CreateBrush("#64748B")
                })
                .OrderByDescending(x => x.Value)
                .ThenBy(x => x.Label, StringComparer.OrdinalIgnoreCase)
                .ToList();

            return new ProcessKeyFactorDistribution("关注等级分布", bars, "项");
        }

        private static ProcessKeyFactorDistribution BuildSourceDistribution(IList<ProcessKeyFactorViewItem> items)
        {
            var bars = (items ?? new List<ProcessKeyFactorViewItem>())
                .SelectMany(x => x.SourceBars.Select(bar => new { bar.Label, bar.Value }))
                .GroupBy(x => string.IsNullOrWhiteSpace(x.Label) ? "未分类" : x.Label, StringComparer.OrdinalIgnoreCase)
                .Select(x => new ProcessKeyFactorDistributionBar
                {
                    Label = x.Key,
                    Value = x.Sum(item => item.Value),
                    Fill = ResolveSourceBrush(x.Key)
                })
                .OrderByDescending(x => x.Value)
                .ThenBy(x => x.Label, StringComparer.OrdinalIgnoreCase)
                .ToList();

            return new ProcessKeyFactorDistribution("证据来源分布", bars, "组");
        }

        private static Brush ResolveSourceBrush(string source)
        {
            var text = source ?? string.Empty;
            if (text.IndexOf("压力", StringComparison.OrdinalIgnoreCase) >= 0)
                return CreateBrush("#F59E0B");

            if (text.IndexOf("出站", StringComparison.OrdinalIgnoreCase) >= 0
                || text.IndexOf("过程", StringComparison.OrdinalIgnoreCase) >= 0)
                return CreateBrush("#2563EB");

            return CreateBrush("#14B8A6");
        }

        private static Brush CreateBrush(string hex)
        {
            return (SolidColorBrush)new BrushConverter().ConvertFromString(hex);
        }
    }

    public sealed class ProcessKeyFactorViewItem
    {
        public string Factor { get; set; } = string.Empty;
        public string HeatText { get; set; } = string.Empty;
        public string SummaryText { get; set; } = string.Empty;
        public string StandardText { get; set; } = string.Empty;
        public string EvidenceCountText { get; set; } = "0 组证据";
        public string PriorityLabel { get; set; } = string.Empty;
        public int EvidenceCount { get; set; }
        public int FocusRank { get; set; }
        public int SortIndex { get; set; }
        public double EvidencePercentValue { get; set; }
        public Brush AccentBrush { get; set; } = Brushes.Transparent;
        public IList<ProcessKeyFactorSourceBar> SourceBars { get; set; } = new List<ProcessKeyFactorSourceBar>();
        public IList<ProcessKeyFactorEvidenceChip> EvidenceChips { get; set; } = new List<ProcessKeyFactorEvidenceChip>();
        public bool HasSourceBars => SourceBars.Count > 0;
        public bool HasEvidenceChips => EvidenceChips.Count > 0;
        public bool HasStandardText => !string.IsNullOrWhiteSpace(StandardText);

        public static ProcessKeyFactorViewItem FromFactor(ProcessFactorItem factor, int index)
        {
            factor = factor ?? new ProcessFactorItem();
            var evidence = factor.EvidenceItems?.Where(x => x != null).ToList() ?? new List<ProcessFactorEvidenceItem>();
            var maxSourceCount = Math.Max(1, evidence
                .GroupBy(x => FirstNonEmpty(x.Source, "未分类"), StringComparer.OrdinalIgnoreCase)
                .Select(x => x.Count())
                .DefaultIfEmpty(1)
                .Max());

            return new ProcessKeyFactorViewItem
            {
                Factor = factor.Factor ?? string.Empty,
                HeatText = string.IsNullOrWhiteSpace(factor.HeatText) ? "关注" : factor.HeatText,
                SummaryText = FirstNonEmpty(factor.DataSummaryText, factor.EvidenceText, "已命中当前数据证据"),
                StandardText = FirstNonEmpty(factor.BackgroundControlStandard, factor.ControlStandard, factor.BackgroundMeaning),
                EvidenceCount = evidence.Count,
                EvidenceCountText = evidence.Count.ToString(CultureInfo.InvariantCulture) + " 组证据",
                FocusRank = ResolveFocusRank(factor.HeatText),
                SortIndex = index,
                AccentBrush = factor.HeatBrush ?? Brushes.Transparent,
                SourceBars = evidence
                    .GroupBy(x => FirstNonEmpty(x.Source, "未分类"), StringComparer.OrdinalIgnoreCase)
                    .Select(x => new ProcessKeyFactorSourceBar
                    {
                        Label = x.Key,
                        Value = x.Count(),
                        ValueText = x.Count().ToString(CultureInfo.InvariantCulture) + "组",
                        BarValue = x.Count() * 100d / maxSourceCount,
                        Fill = ResolveSourceBrush(x.Key)
                    })
                    .OrderByDescending(x => x.Value)
                    .ThenBy(x => x.Label, StringComparer.OrdinalIgnoreCase)
                    .ToList(),
                EvidenceChips = evidence
                    .Take(4)
                    .Select(x => new ProcessKeyFactorEvidenceChip
                    {
                        Title = FirstNonEmpty(x.Name, x.Source, "证据"),
                        Detail = FirstNonEmpty(x.Value, x.Detail, x.Source)
                    })
                    .ToList()
            };
        }

        private static int ResolveFocusRank(string heatText)
        {
            var text = heatText ?? string.Empty;
            if (text.IndexOf("高", StringComparison.OrdinalIgnoreCase) >= 0)
                return 3;

            if (text.IndexOf("待", StringComparison.OrdinalIgnoreCase) >= 0
                || text.IndexOf("中", StringComparison.OrdinalIgnoreCase) >= 0)
                return 2;

            return 1;
        }

        private static Brush ResolveSourceBrush(string source)
        {
            var text = source ?? string.Empty;
            if (text.IndexOf("压力", StringComparison.OrdinalIgnoreCase) >= 0)
                return CreateBrush("#F59E0B");

            if (text.IndexOf("出站", StringComparison.OrdinalIgnoreCase) >= 0)
                return CreateBrush("#2563EB");

            return CreateBrush("#14B8A6");
        }

        private static string FirstNonEmpty(params string[] values)
        {
            return (values ?? Array.Empty<string>()).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)) ?? string.Empty;
        }

        private static Brush CreateBrush(string hex)
        {
            return (SolidColorBrush)new BrushConverter().ConvertFromString(hex);
        }
    }

    public sealed class ProcessKeyFactorSourceBar
    {
        public string Label { get; set; } = string.Empty;
        public int Value { get; set; }
        public string ValueText { get; set; } = string.Empty;
        public double BarValue { get; set; }
        public Brush Fill { get; set; } = Brushes.Transparent;
    }

    public sealed class ProcessKeyFactorEvidenceChip
    {
        public string Title { get; set; } = string.Empty;
        public string Detail { get; set; } = string.Empty;
    }

    public sealed class ProcessKeyFactorDistribution
    {
        public ProcessKeyFactorDistribution(string title, IList<ProcessKeyFactorDistributionBar> bars, string unit)
        {
            Title = title ?? string.Empty;
            Bars = bars ?? new List<ProcessKeyFactorDistributionBar>();
            var total = Bars.Sum(x => x.Value);
            TotalText = total > 0
                ? "共 " + total.ToString(CultureInfo.InvariantCulture) + unit
                : "暂无分布";

            foreach (var bar in Bars)
            {
                bar.ValueText = bar.Value.ToString(CultureInfo.InvariantCulture) + unit;
                bar.PercentText = total > 0
                    ? (bar.Value * 100d / total).ToString("0.#", CultureInfo.InvariantCulture) + "%"
                    : string.Empty;
                bar.BarValue = total > 0 ? bar.Value * 100d / total : 0;
            }
        }

        public string Title { get; }
        public string TotalText { get; }
        public IList<ProcessKeyFactorDistributionBar> Bars { get; }
    }

    public sealed class ProcessKeyFactorDistributionBar
    {
        public string Label { get; set; } = string.Empty;
        public int Value { get; set; }
        public string ValueText { get; set; } = string.Empty;
        public string PercentText { get; set; } = string.Empty;
        public double BarValue { get; set; }
        public Brush Fill { get; set; } = Brushes.Transparent;
    }
}
