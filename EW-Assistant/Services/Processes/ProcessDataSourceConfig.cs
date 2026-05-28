using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace EW_Assistant.Services.Processes
{
    public sealed class ProcessDataSourceConfig : INotifyPropertyChanged
    {
        public string ProcessCode
        {
            get => _processCode;
            set => SetValue(ref _processCode, value);
        }
        private string _processCode = string.Empty;

        public string ProcessName
        {
            get => _processName;
            set => SetValue(ref _processName, value);
        }
        private string _processName = string.Empty;

        public string DataRootPath
        {
            get => _dataRootPath;
            set => SetValue(ref _dataRootPath, value);
        }
        private string _dataRootPath = string.Empty;

        public string DateDirectoryPattern
        {
            get => _dateDirectoryPattern;
            set => SetValue(ref _dateDirectoryPattern, value);
        }
        private string _dateDirectoryPattern = "yyyy-MM-dd";

        public string OutputDataRelativePath
        {
            get => _outputDataRelativePath;
            set => SetValue(ref _outputDataRelativePath, value);
        }
        private string _outputDataRelativePath = @"Log\出站数据信息.csv";

        public string PressureCurveDataRelativePath
        {
            get => _pressureCurveDataRelativePath;
            set => SetValue(ref _pressureCurveDataRelativePath, value);
        }
        private string _pressureCurveDataRelativePath = "PressureData";

        public string PressureCurveImageRelativePath
        {
            get => _pressureCurveImageRelativePath;
            set => SetValue(ref _pressureCurveImageRelativePath, value);
        }
        private string _pressureCurveImageRelativePath = "PressurePIC";

        public string OutputDataPath
        {
            get => _outputDataPath;
            set => SetValue(ref _outputDataPath, value);
        }
        private string _outputDataPath = string.Empty;

        public string PressureCurveDataPath
        {
            get => _pressureCurveDataPath;
            set => SetValue(ref _pressureCurveDataPath, value);
        }
        private string _pressureCurveDataPath = string.Empty;

        public string PressureCurveImagePath
        {
            get => _pressureCurveImagePath;
            set => SetValue(ref _pressureCurveImagePath, value);
        }
        private string _pressureCurveImagePath = string.Empty;

        public DateTime UpdatedAt
        {
            get => _updatedAt;
            set => SetValue(ref _updatedAt, value);
        }
        private DateTime _updatedAt = DateTime.MinValue;

        public bool HasAnyPath =>
            !string.IsNullOrWhiteSpace(DataRootPath)
            || !string.IsNullOrWhiteSpace(OutputDataPath)
            || !string.IsNullOrWhiteSpace(PressureCurveDataPath)
            || !string.IsNullOrWhiteSpace(PressureCurveImagePath);

        public bool HasQueryPath =>
            HasDateScopedQueryPath
            || !string.IsNullOrWhiteSpace(OutputDataPath)
            || !string.IsNullOrWhiteSpace(PressureCurveDataPath);

        public bool HasDateScopedQueryPath =>
            !string.IsNullOrWhiteSpace(DataRootPath)
            && (!string.IsNullOrWhiteSpace(OutputDataRelativePath)
                || !string.IsNullOrWhiteSpace(PressureCurveDataRelativePath));

        public string Summary
        {
            get
            {
                var hasDateRoot = !string.IsNullOrWhiteSpace(DataRootPath);
                var mode = hasDateRoot ? "固定日期路径已配置" : "固定日期路径未配置";
                var output = !string.IsNullOrWhiteSpace(OutputDataPath) || (hasDateRoot && !string.IsNullOrWhiteSpace(OutputDataRelativePath)) ? "出站/视觉已配置" : "出站/视觉未配置";
                var curve = !string.IsNullOrWhiteSpace(PressureCurveDataPath) || (hasDateRoot && !string.IsNullOrWhiteSpace(PressureCurveDataRelativePath)) ? "曲线已配置" : "曲线未配置";
                var image = !string.IsNullOrWhiteSpace(PressureCurveImagePath) || (hasDateRoot && !string.IsNullOrWhiteSpace(PressureCurveImageRelativePath)) ? "图片路径兼容保留" : "图片未配置";
                return mode + " / " + output + " / " + curve + " / " + image;
            }
        }

        public ProcessDataSourceConfig Clone()
        {
            return new ProcessDataSourceConfig
            {
                ProcessCode = ProcessCode,
                ProcessName = ProcessName,
                DataRootPath = DataRootPath,
                DateDirectoryPattern = DateDirectoryPattern,
                OutputDataRelativePath = OutputDataRelativePath,
                PressureCurveDataRelativePath = PressureCurveDataRelativePath,
                PressureCurveImageRelativePath = PressureCurveImageRelativePath,
                OutputDataPath = OutputDataPath,
                PressureCurveDataPath = PressureCurveDataPath,
                PressureCurveImagePath = PressureCurveImagePath,
                UpdatedAt = UpdatedAt
            };
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void SetValue<T>(ref T field, T value, [CallerMemberName] string propertyName = null)
        {
            if (Equals(field, value))
                return;

            field = value;
            OnPropertyChanged(propertyName);
        }

        private void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
            if (!string.IsNullOrEmpty(propertyName) && propertyName != nameof(Summary))
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Summary)));
        }
    }
}
