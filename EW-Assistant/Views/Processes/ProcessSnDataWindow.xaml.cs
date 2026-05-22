using EW_Assistant.Services.Processes;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;

namespace EW_Assistant.Views.Processes
{
    public partial class ProcessSnDataWindow : Window, INotifyPropertyChanged
    {
        private readonly ProcessDataSourceConfig _config;
        private readonly IReadOnlyList<DateTime> _queryDates;
        private readonly ProcessBarcodeDataService _dataService = new ProcessBarcodeDataService();
        private readonly List<ProcessBarcodeListItem> _allBarcodeItems = new List<ProcessBarcodeListItem>();

        public ObservableCollection<ProcessBarcodeListItem> BarcodeItems { get; } =
            new ObservableCollection<ProcessBarcodeListItem>();

        public ObservableCollection<ProcessDataValue> DataValues { get; } =
            new ObservableCollection<ProcessDataValue>();

        public ObservableCollection<ProcessDataArtifact> DataArtifacts { get; } =
            new ObservableCollection<ProcessDataArtifact>();

        public string ProcessName { get; }

        public string DateRangeText { get; }

        public string SnFilterText
        {
            get => _snFilterText;
            set
            {
                if (_snFilterText == value)
                    return;

                _snFilterText = value ?? string.Empty;
                OnPropertyChanged(nameof(SnFilterText));
            }
        }
        private string _snFilterText = string.Empty;

        public string BarcodeCountText
        {
            get => _barcodeCountText;
            private set
            {
                if (_barcodeCountText == value)
                    return;

                _barcodeCountText = value ?? string.Empty;
                OnPropertyChanged(nameof(BarcodeCountText));
            }
        }
        private string _barcodeCountText = "0 条";

        public string DetailTitle
        {
            get => _detailTitle;
            private set
            {
                if (_detailTitle == value)
                    return;

                _detailTitle = value ?? string.Empty;
                OnPropertyChanged(nameof(DetailTitle));
            }
        }
        private string _detailTitle = "请选择 SN";

        public string DetailStatusText
        {
            get => _detailStatusText;
            private set
            {
                if (_detailStatusText == value)
                    return;

                _detailStatusText = value ?? string.Empty;
                OnPropertyChanged(nameof(DetailStatusText));
            }
        }
        private string _detailStatusText = "从左侧选择 SN 后显示详细工艺数据。";

        public string DetailSummaryText
        {
            get => _detailSummaryText;
            private set
            {
                if (_detailSummaryText == value)
                    return;

                _detailSummaryText = value ?? string.Empty;
                OnPropertyChanged(nameof(DetailSummaryText));
            }
        }
        private string _detailSummaryText = string.Empty;

        public ProcessBarcodeListItem SelectedBarcodeItem
        {
            get => _selectedBarcodeItem;
            set
            {
                if (_selectedBarcodeItem == value)
                    return;

                _selectedBarcodeItem = value;
                OnPropertyChanged(nameof(SelectedBarcodeItem));
                LoadSelectedBarcode();
            }
        }
        private ProcessBarcodeListItem _selectedBarcodeItem;

        public ProcessSnDataWindow(
            ProcessDataSourceConfig config,
            IEnumerable<DateTime> queryDates,
            string processName,
            string dateRangeText)
        {
            _config = config?.Clone();
            _queryDates = (queryDates ?? Enumerable.Empty<DateTime>())
                .Select(x => x.Date)
                .Distinct()
                .OrderByDescending(x => x)
                .ToList();
            ProcessName = string.IsNullOrWhiteSpace(processName) ? "B2B" : processName;
            DateRangeText = string.IsNullOrWhiteSpace(dateRangeText) ? "当前日期范围" : dateRangeText;

            InitializeComponent();
            DataContext = this;
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            LoadBarcodeList();
        }

        private void RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            LoadBarcodeList();
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void OpenArtifactImageButton_Click(object sender, RoutedEventArgs e)
        {
            var artifact = (sender as FrameworkElement)?.DataContext as ProcessDataArtifact;
            if (artifact == null || !artifact.IsImage)
                return;

            if (string.IsNullOrWhiteSpace(artifact.Path) || !File.Exists(artifact.Path))
            {
                MessageBox.Show(this, "图片文件不存在。", "曲线图片", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                var window = new ProcessImagePreviewWindow(artifact.Path)
                {
                    Owner = this
                };
                window.Show();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "打开图片失败：\n" + ex.Message, "曲线图片", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void FilterTextBox_KeyUp(object sender, KeyEventArgs e)
        {
            ApplyFilter();
        }

        private void LoadBarcodeList()
        {
            _allBarcodeItems.Clear();
            BarcodeItems.Clear();
            DataValues.Clear();
            DataArtifacts.Clear();
            SelectedBarcodeItem = null;
            DetailTitle = "请选择 SN";
            DetailStatusText = "正在加载 SN 列表...";
            DetailSummaryText = string.Empty;

            var items = _dataService.ListBarcodes(_config, _queryDates);
            _allBarcodeItems.AddRange(items);
            ApplyFilter();

            DetailStatusText = items.Count == 0
                ? "当前日期范围没有读取到 SN 数据。"
                : "从左侧选择 SN 后显示详细工艺数据。";
        }

        private void ApplyFilter()
        {
            var keyword = (SnFilterText ?? string.Empty).Trim();
            BarcodeItems.Clear();
            foreach (var item in _allBarcodeItems.Where(x => MatchesFilter(x, keyword)))
                BarcodeItems.Add(item);

            BarcodeCountText = BarcodeItems.Count + " / " + _allBarcodeItems.Count + " 条";
        }

        private static bool MatchesFilter(ProcessBarcodeListItem item, string keyword)
        {
            if (string.IsNullOrWhiteSpace(keyword))
                return true;

            return (item?.Barcode ?? string.Empty).IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void LoadSelectedBarcode()
        {
            DataValues.Clear();
            DataArtifacts.Clear();

            if (SelectedBarcodeItem == null)
                return;

            DetailTitle = "SN " + SelectedBarcodeItem.Barcode;
            DetailStatusText = "正在读取详细数据...";
            DetailSummaryText = string.Empty;

            var result = _dataService.QueryByBarcode(_config, SelectedBarcodeItem.Barcode, _queryDates);
            foreach (var item in result.Values)
                DataValues.Add(item);

            foreach (var item in result.Artifacts)
                DataArtifacts.Add(item);

            DetailStatusText = result.StatusText;
            DetailSummaryText = result.Summary;
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
