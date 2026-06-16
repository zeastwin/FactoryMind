using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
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

        public string LgDataRootPath
        {
            get => _lgDataRootPath;
            set => SetValue(ref _lgDataRootPath, value);
        }
        private string _lgDataRootPath = string.Empty;

        public string SmDataRootPath
        {
            get => _smDataRootPath;
            set => SetValue(ref _smDataRootPath, value);
        }
        private string _smDataRootPath = string.Empty;

        public string ComparisonBaseMachineRootPath
        {
            get => _comparisonBaseMachineRootPath;
            set => SetValue(ref _comparisonBaseMachineRootPath, value);
        }
        private string _comparisonBaseMachineRootPath = string.Empty;

        public string ComparisonMachineARootPath
        {
            get => _comparisonMachineARootPath;
            set => SetValue(ref _comparisonMachineARootPath, value);
        }
        private string _comparisonMachineARootPath = string.Empty;

        public string ComparisonMachineBRootPath
        {
            get => _comparisonMachineBRootPath;
            set => SetValue(ref _comparisonMachineBRootPath, value);
        }
        private string _comparisonMachineBRootPath = string.Empty;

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

        public string FixedParameterLgFilePath
        {
            get => _fixedParameterLgFilePath;
            set => SetValue(ref _fixedParameterLgFilePath, value);
        }
        private string _fixedParameterLgFilePath = @"C:\EW-FactoryMind\Doc\视觉数据-523\吸头刚性精度-LG.xlsx";

        public string FixedParameterSmFilePath
        {
            get => _fixedParameterSmFilePath;
            set => SetValue(ref _fixedParameterSmFilePath, value);
        }
        private string _fixedParameterSmFilePath = @"C:\EW-FactoryMind\Doc\视觉数据-523\吸头刚性精度-SM.xlsx";

        public string FixedParameterLgRecheckFilePath
        {
            get => _fixedParameterLgRecheckFilePath;
            set => SetValue(ref _fixedParameterLgRecheckFilePath, value);
        }
        private string _fixedParameterLgRecheckFilePath = @"C:\EW-FactoryMind\Doc\视觉数据-523\LG\校验块复检-LG-523.xls";

        public string FixedParameterLgImprintImagePath
        {
            get => _fixedParameterLgImprintImagePath;
            set => SetValue(ref _fixedParameterLgImprintImagePath, value);
        }
        private string _fixedParameterLgImprintImagePath = @"C:\EW-FactoryMind\Doc\视觉数据-523\LG";

        public string FixedParameterSmRecheckFilePath
        {
            get => _fixedParameterSmRecheckFilePath;
            set => SetValue(ref _fixedParameterSmRecheckFilePath, value);
        }
        private string _fixedParameterSmRecheckFilePath = @"C:\EW-FactoryMind\Doc\视觉数据-523\SM\SM小铁片数据.xlsx";

        public string FixedParameterSmImprintImagePath
        {
            get => _fixedParameterSmImprintImagePath;
            set => SetValue(ref _fixedParameterSmImprintImagePath, value);
        }
        private string _fixedParameterSmImprintImagePath = @"C:\EW-FactoryMind\Doc\视觉数据-523\SM";

        public List<string> FixedParameterPromptExcludedKeys
        {
            get => _fixedParameterPromptExcludedKeys;
            set => SetValue(ref _fixedParameterPromptExcludedKeys, value ?? new List<string>());
        }
        private List<string> _fixedParameterPromptExcludedKeys = new List<string>();

        public DateTime UpdatedAt
        {
            get => _updatedAt;
            set => SetValue(ref _updatedAt, value);
        }
        private DateTime _updatedAt = DateTime.MinValue;

        public bool HasAnyPath =>
            !string.IsNullOrWhiteSpace(LgDataRootPath)
            || !string.IsNullOrWhiteSpace(SmDataRootPath);

        public bool HasComparisonPath =>
            !string.IsNullOrWhiteSpace(ComparisonBaseMachineRootPath)
            && (!string.IsNullOrWhiteSpace(ComparisonMachineARootPath)
                || !string.IsNullOrWhiteSpace(ComparisonMachineBRootPath));

        public bool HasQueryPath =>
            HasDateScopedQueryPath;

        public bool HasDateScopedQueryPath =>
            HasAnyPath
            && (!string.IsNullOrWhiteSpace(OutputDataRelativePath)
                || !string.IsNullOrWhiteSpace(PressureCurveDataRelativePath));

        public string Summary
        {
            get
            {
                var hasLgRoot = !string.IsNullOrWhiteSpace(LgDataRootPath);
                var hasSmRoot = !string.IsNullOrWhiteSpace(SmDataRootPath);
                var mode = "SN LG" + (hasLgRoot ? "已配置" : "未配置")
                    + " / SN SM" + (hasSmRoot ? "已配置" : "未配置");
                var output = HasAnyPath && !string.IsNullOrWhiteSpace(OutputDataRelativePath) ? "出站/视觉已配置" : "出站/视觉未配置";
                var curve = HasAnyPath && !string.IsNullOrWhiteSpace(PressureCurveDataRelativePath) ? "曲线已配置" : "曲线未配置";
                var fixedParameter = !string.IsNullOrWhiteSpace(FixedParameterLgFilePath)
                    || !string.IsNullOrWhiteSpace(FixedParameterSmFilePath)
                    || !string.IsNullOrWhiteSpace(FixedParameterLgRecheckFilePath)
                    || !string.IsNullOrWhiteSpace(FixedParameterSmRecheckFilePath)
                    || !string.IsNullOrWhiteSpace(FixedParameterLgImprintImagePath)
                    || !string.IsNullOrWhiteSpace(FixedParameterSmImprintImagePath)
                    ? "刚性已配置"
                    : "刚性未配置";
                return mode + " / " + output + " / " + curve + " / " + fixedParameter;
            }
        }

        public ProcessDataSourceConfig Clone()
        {
            return new ProcessDataSourceConfig
            {
                ProcessCode = ProcessCode,
                ProcessName = ProcessName,
                DataRootPath = DataRootPath,
                LgDataRootPath = LgDataRootPath,
                SmDataRootPath = SmDataRootPath,
                ComparisonBaseMachineRootPath = ComparisonBaseMachineRootPath,
                ComparisonMachineARootPath = ComparisonMachineARootPath,
                ComparisonMachineBRootPath = ComparisonMachineBRootPath,
                DateDirectoryPattern = DateDirectoryPattern,
                OutputDataRelativePath = OutputDataRelativePath,
                PressureCurveDataRelativePath = PressureCurveDataRelativePath,
                FixedParameterLgFilePath = FixedParameterLgFilePath,
                FixedParameterSmFilePath = FixedParameterSmFilePath,
                FixedParameterLgRecheckFilePath = FixedParameterLgRecheckFilePath,
                FixedParameterSmRecheckFilePath = FixedParameterSmRecheckFilePath,
                FixedParameterLgImprintImagePath = FixedParameterLgImprintImagePath,
                FixedParameterSmImprintImagePath = FixedParameterSmImprintImagePath,
                FixedParameterPromptExcludedKeys = FixedParameterPromptExcludedKeys == null
                    ? new List<string>()
                    : FixedParameterPromptExcludedKeys.Where(x => !string.IsNullOrWhiteSpace(x)).ToList(),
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
