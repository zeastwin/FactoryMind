using EW_Assistant.Services.Processes;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;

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

        public BitmapImage PressureCurveImageSource
        {
            get => _pressureCurveImageSource;
            private set
            {
                if (_pressureCurveImageSource == value)
                    return;

                _pressureCurveImageSource = value;
                OnPropertyChanged(nameof(PressureCurveImageSource));
                OnPropertyChanged(nameof(HasPressureCurveImage));
            }
        }
        private BitmapImage _pressureCurveImageSource;

        public bool HasPressureCurveImage => PressureCurveImageSource != null;

        public string PressureCurveImageFileName
        {
            get => _pressureCurveImageFileName;
            private set
            {
                if (_pressureCurveImageFileName == value)
                    return;

                _pressureCurveImageFileName = value ?? string.Empty;
                OnPropertyChanged(nameof(PressureCurveImageFileName));
            }
        }
        private string _pressureCurveImageFileName = string.Empty;

        public string PressureCurveImageStatusText
        {
            get => _pressureCurveImageStatusText;
            private set
            {
                if (_pressureCurveImageStatusText == value)
                    return;

                _pressureCurveImageStatusText = value ?? string.Empty;
                OnPropertyChanged(nameof(PressureCurveImageStatusText));
            }
        }
        private string _pressureCurveImageStatusText = "选择 SN 后显示压力曲线图片。";

        public string PressureJumpAnnotationText
        {
            get => _pressureJumpAnnotationText;
            private set
            {
                if (_pressureJumpAnnotationText == value)
                    return;

                _pressureJumpAnnotationText = value ?? string.Empty;
                OnPropertyChanged(nameof(PressureJumpAnnotationText));
                OnPropertyChanged(nameof(HasPressureJumpAnnotation));
            }
        }
        private string _pressureJumpAnnotationText = string.Empty;

        public bool HasPressureJumpAnnotation => !string.IsNullOrWhiteSpace(PressureJumpAnnotationText);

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

        private void FilterTextBox_KeyUp(object sender, KeyEventArgs e)
        {
            ApplyFilter();
        }

        private void LoadBarcodeList()
        {
            _allBarcodeItems.Clear();
            BarcodeItems.Clear();
            DataValues.Clear();
            ClearPressureCurvePreview();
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
            ClearPressureCurvePreview();

            if (SelectedBarcodeItem == null)
                return;

            DetailTitle = "SN " + SelectedBarcodeItem.Barcode;
            DetailStatusText = "正在读取详细数据...";
            DetailSummaryText = string.Empty;

            var queryKey = string.IsNullOrWhiteSpace(SelectedBarcodeItem.QueryKey)
                ? SelectedBarcodeItem.Barcode
                : SelectedBarcodeItem.QueryKey;
            var result = _dataService.QueryByBarcode(_config, queryKey, _queryDates);
            foreach (var item in result.Values)
                DataValues.Add(item);

            ApplyPressureCurvePreview(result);

            DetailStatusText = result.StatusText;
            DetailSummaryText = result.Summary;
        }

        private void ApplyPressureCurvePreview(ProcessBarcodeQueryResult result)
        {
            PressureJumpAnnotationText = FormatJumpAnnotation(result?.PressureCurve);

            var image = result?.Artifacts?
                .FirstOrDefault(x => x != null
                    && x.IsImage
                    && !string.IsNullOrWhiteSpace(result.PressureCurveImageFile)
                    && string.Equals(x.Path, result.PressureCurveImageFile, StringComparison.OrdinalIgnoreCase));
            if (image == null)
            {
                image = result?.Artifacts?
                    .FirstOrDefault(x => x != null
                        && x.IsImage
                        && (x.Kind ?? string.Empty).IndexOf("曲线", StringComparison.OrdinalIgnoreCase) >= 0);
            }
            if (image == null)
                image = result?.Artifacts?.FirstOrDefault(x => x != null && x.IsImage);

            if (image == null || string.IsNullOrWhiteSpace(image.Path) || !File.Exists(image.Path))
            {
                PressureCurveImageStatusText = "未找到该 SN 的压力曲线图片。";
                return;
            }

            var bitmap = LoadImage(image.Path);
            if (bitmap == null)
            {
                PressureCurveImageStatusText = "压力曲线图片读取失败。";
                return;
            }

            PressureCurveImageSource = bitmap;
            PressureCurveImageFileName = Path.GetFileName(image.Path);
            PressureCurveImageStatusText = string.Empty;
        }

        private void ClearPressureCurvePreview()
        {
            PressureCurveImageSource = null;
            PressureCurveImageFileName = string.Empty;
            PressureCurveImageStatusText = "选择 SN 后显示压力曲线图片。";
            PressureJumpAnnotationText = string.Empty;
        }

        private static string FormatJumpAnnotation(PressureCurveFeature feature)
        {
            if (feature == null)
                return string.Empty;

            if (feature.IsNgJump)
                return "NG 未识别跳变";

            if (!feature.HasJump)
                return string.Empty;

            if (feature.IsAbnormalJump)
                return $"异常跳变 {FormatNumber(feature.JumpPressure)} N @ {FormatNumber(feature.JumpAxis)}，平台Δ={FormatNumber(feature.JumpDelta)}";

            return $"{FormatNumber(feature.JumpPressure)} N @ {FormatNumber(feature.JumpAxis)}，Δ={FormatNumber(feature.JumpDelta)}";
        }

        private static string FormatNumber(double value)
        {
            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }

        private static BitmapImage LoadImage(string path)
        {
            try
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.UriSource = new Uri(path, UriKind.Absolute);
                image.EndInit();
                image.Freeze();
                return image;
            }
            catch
            {
                return null;
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
