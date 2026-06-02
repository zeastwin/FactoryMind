using EW_Assistant.Services.Processes;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace EW_Assistant.Views.Processes
{
    public partial class ProcessParameterRecommendationWindow : Window, INotifyPropertyChanged
    {
        private readonly ProcessDataSourceConfig _config;
        private readonly IReadOnlyList<DateTime> _queryDates;
        private readonly ProcessParameterRecommendationService _service = new ProcessParameterRecommendationService();
        private bool _hasLoaded;

        public ObservableCollection<ProcessParameterRecommendationItem> RecommendationItems { get; } =
            new ObservableCollection<ProcessParameterRecommendationItem>();

        public ObservableCollection<ProcessVariantOption> VariantOptions { get; } =
            new ObservableCollection<ProcessVariantOption>
            {
                new ProcessVariantOption("LG", "LG"),
                new ProcessVariantOption("SM", "SM")
            };

        public string SelectedVariantCode
        {
            get => _selectedVariantCode;
            set
            {
                var normalized = NormalizeVariantCode(value);
                if (string.Equals(_selectedVariantCode, normalized, StringComparison.OrdinalIgnoreCase))
                    return;

                _selectedVariantCode = normalized;
                OnPropertyChanged(nameof(SelectedVariantCode));
                OnPropertyChanged(nameof(SelectedVariantName));
            }
        }
        private string _selectedVariantCode = "LG";

        public string SelectedVariantName => string.IsNullOrWhiteSpace(SelectedVariantCode) ? "LG" : SelectedVariantCode;

        public string StatusText
        {
            get => _statusText;
            private set
            {
                if (_statusText == value)
                    return;

                _statusText = value ?? string.Empty;
                OnPropertyChanged(nameof(StatusText));
            }
        }
        private string _statusText = "等待生成参数推荐。";

        public string SummaryText
        {
            get => _summaryText;
            private set
            {
                if (_summaryText == value)
                    return;

                _summaryText = value ?? string.Empty;
                OnPropertyChanged(nameof(SummaryText));
            }
        }
        private string _summaryText = string.Empty;

        public string PromptText
        {
            get => _promptText;
            private set
            {
                if (_promptText == value)
                    return;

                _promptText = value ?? string.Empty;
                OnPropertyChanged(nameof(PromptText));
            }
        }
        private string _promptText = string.Empty;

        public bool IsBusy
        {
            get => _isBusy;
            private set
            {
                if (_isBusy == value)
                    return;

                _isBusy = value;
                OnPropertyChanged(nameof(IsBusy));
                OnPropertyChanged(nameof(IsVariantSelectionEnabled));
            }
        }
        private bool _isBusy;

        public bool IsVariantSelectionEnabled => !IsBusy;

        public ProcessParameterRecommendationWindow(
            ProcessDataSourceConfig config,
            IEnumerable<DateTime> queryDates)
        {
            _config = config?.Clone();
            _selectedVariantCode = ResolveInitialVariantCode(_config);
            _queryDates = (queryDates ?? Enumerable.Empty<DateTime>())
                .Select(x => x.Date)
                .Distinct()
                .OrderByDescending(x => x)
                .ToList();

            InitializeComponent();
            DataContext = this;
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            if (_hasLoaded)
                return;

            _hasLoaded = true;
            await GenerateAsync();
        }

        private async void RegenerateButton_Click(object sender, RoutedEventArgs e)
        {
            await GenerateAsync();
        }

        private async void VariantComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_hasLoaded || IsBusy)
                return;

            await GenerateAsync();
        }

        private void CopyPromptButton_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(PromptText))
                return;

            try
            {
                Clipboard.SetText(PromptText);
                StatusText = "LLM 输入摘要已复制。";
            }
            catch (Exception ex)
            {
                StatusText = "复制 LLM 输入摘要失败：" + ex.Message;
            }
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private async Task GenerateAsync()
        {
            if (IsBusy)
                return;

            IsBusy = true;
            StatusText = "正在读取 " + SelectedVariantName + " 数据并生成推荐...";
            SummaryText = string.Empty;
            RecommendationItems.Clear();
            PromptText = string.Empty;

            try
            {
                var selectedVariantCode = SelectedVariantCode;
                var report = await Task.Run(() => _service.BuildReport(_config, _queryDates, selectedVariantCode));
                foreach (var item in report.Items)
                    RecommendationItems.Add(item);

                StatusText = report.StatusText;
                SummaryText = string.IsNullOrWhiteSpace(report.DateRangeText)
                    ? "类型：" + SelectedVariantName + "；生成时间：" + report.GeneratedAt.ToString("yyyy-MM-dd HH:mm:ss")
                    : "类型：" + SelectedVariantName + "；日期范围：" + report.DateRangeText + "；生成时间：" + report.GeneratedAt.ToString("yyyy-MM-dd HH:mm:ss");
                PromptText = report.PromptText;
            }
            catch (Exception ex)
            {
                StatusText = "生成参数推荐失败：" + ex.Message;
                PromptText = string.Empty;
            }
            finally
            {
                IsBusy = false;
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        private static string ResolveInitialVariantCode(ProcessDataSourceConfig config)
        {
            if (config != null && string.IsNullOrWhiteSpace(config.LgDataRootPath) && !string.IsNullOrWhiteSpace(config.SmDataRootPath))
                return "SM";

            return "LG";
        }

        private static string NormalizeVariantCode(string value)
        {
            var text = (value ?? string.Empty).Trim().ToUpperInvariant();
            return string.Equals(text, "SM", StringComparison.OrdinalIgnoreCase) ? "SM" : "LG";
        }
    }

    public sealed class ProcessVariantOption
    {
        public ProcessVariantOption(string code, string name)
        {
            Code = code ?? string.Empty;
            Name = name ?? string.Empty;
        }

        public string Code { get; }

        public string Name { get; }
    }
}
