// ConfigView.xaml.cs  —— 合并版（包含 ConfigView + AppConfig + ConfigService）
using EW_Assistant.Warnings;
using Newtonsoft.Json;   // 需安装包：Install-Package Newtonsoft.Json
using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace EW_Assistant.Views
{
    public partial class ConfigView : UserControl
    {
        public EW_Assistant.Settings.AppConfig Config { get; private set; }

        public ConfigView()
        {
            InitializeComponent();
            // 读取配置；没有就生成默认并保存
            Config = EW_Assistant.Services.ConfigService.Load();
            DataContext = Config;
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(Config.ProductionLogPath)
                    || string.IsNullOrWhiteSpace(Config.AlarmLogPath)
                    || string.IsNullOrWhiteSpace(Config.IoMapCsvPath)
                    || string.IsNullOrWhiteSpace(Config.MCPServerIP)
                    || string.IsNullOrWhiteSpace(Config.URL)
                    || string.IsNullOrWhiteSpace(Config.AutoKey)
                    || string.IsNullOrWhiteSpace(Config.User)
                    || string.IsNullOrWhiteSpace(Config.MachineCode)
                    || string.IsNullOrWhiteSpace(Config.ChatKey)
                    || string.IsNullOrWhiteSpace(Config.DocumentKey)
                    || string.IsNullOrWhiteSpace(Config.VisionKey)
                    || string.IsNullOrWhiteSpace(Config.ReportKey)
                    || string.IsNullOrWhiteSpace(Config.EarlyWarningKey)
                    || (Config.EnablePerformanceMonitor && string.IsNullOrWhiteSpace(Config.PerformanceKey)))
                {
                    MainWindow.PostProgramInfo(
                               $"内容不能为空。", "warn");
                    return;
                }

                if (Config.DiskUsageThresholdPercent <= 0f || Config.DiskUsageThresholdPercent > 100f)
                {
                    MainWindow.PostProgramInfo("磁盘报警阈值需在 1-100 之间。", "warn");
                    return;
                }

                EW_Assistant.Services.ConfigService.Save(Config);
                MainWindow.PostProgramInfo(
               $"配置已保存：{EW_Assistant.Services.ConfigService.FilePath}", "ok");
            }
            catch (Exception ex)
            {
                MessageBox.Show("保存失败：\n" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        private void BtnReload_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                // 从磁盘重新加载 AppConfig.json
                var fresh = EW_Assistant.Services.ConfigService.Load();

                if (this.Config != null)
                {
                    this.Config.ProductionLogPath = fresh.ProductionLogPath;
                    this.Config.AlarmLogPath = fresh.AlarmLogPath;
                    this.Config.IoMapCsvPath = fresh.IoMapCsvPath;
                    this.Config.MCPServerIP = fresh.MCPServerIP;
                    this.Config.URL = fresh.URL;
                    this.Config.AutoKey = fresh.AutoKey;
                    this.Config.TitleBarText = fresh.TitleBarText;
                    this.Config.User = fresh.User;
                    this.Config.MachineCode = fresh.MachineCode;
                    this.Config.ChatKey = fresh.ChatKey;
                    this.Config.DocumentKey = fresh.DocumentKey;
                    this.Config.VisionKey = fresh.VisionKey;
                    this.Config.ReportKey = fresh.ReportKey;
                    this.Config.EarlyWarningKey = fresh.EarlyWarningKey;
                    this.Config.PerformanceKey = fresh.PerformanceKey;
                    this.Config.EnablePerformanceMonitor = fresh.EnablePerformanceMonitor;
                    this.Config.EnableDesktopVision = fresh.EnableDesktopVision;
                    this.Config.DesktopVisionIntervalSeconds = fresh.DesktopVisionIntervalSeconds;
                    this.Config.DiskUsageThresholdPercent = fresh.DiskUsageThresholdPercent;
                    this.Config.EnableAgentControlModule = fresh.EnableAgentControlModule;
                    this.Config.EnableAgentAutomation = fresh.EnableAgentAutomation;
                    this.Config.EnableAgentApproval = fresh.EnableAgentApproval;
                    this.Config.AgentApprovalHighRiskOnly = fresh.AgentApprovalHighRiskOnly;
                    this.Config.AgentDryRun = fresh.AgentDryRun;
                    this.Config.AgentMaxRetries = fresh.AgentMaxRetries;
                    this.Config.AgentActionVerifyTimeoutMs = fresh.AgentActionVerifyTimeoutMs;
                    this.Config.ClearMachineAlarmsShadowMode = fresh.ClearMachineAlarmsShadowMode;
                    this.Config.FlatFileLayout = fresh.FlatFileLayout;
                    this.Config.UseOkNgSplitTables = fresh.UseOkNgSplitTables;
                    this.Config.WarningOptions = fresh.WarningOptions;
                }
                else
                {
                    this.Config = fresh;
                    this.DataContext = this.Config;
                }

                // 走信息流
                MainWindow.PostProgramInfo(
                    $"已从磁盘重新读取配置：{EW_Assistant.Services.ConfigService.FilePath}", "info");
            }
            catch (Exception ex)
            {
                MainWindow.PostProgramInfo("重新读取失败：" + ex.Message, "error");
            }
        }

        private void BtnOpenLog_Click(object sender, RoutedEventArgs e)
        {
            var logRoot = Path.Combine("D:\\", "Data", "AiLog");
            try
            {
                if (!Directory.Exists(logRoot))
                    Directory.CreateDirectory(logRoot);

                using var proc = Process.Start(new ProcessStartInfo("explorer.exe", logRoot)
                {
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                MainWindow.PostProgramInfo($"打开日志目录失败：{ex.Message}", "error");
            }
        }
    }
}

// === 同文件内：配置模型 ===
namespace EW_Assistant.Settings
{
    using System.ComponentModel;
    using System.Runtime.CompilerServices;

    public class AppConfig : INotifyPropertyChanged
    {
        private string _productionLogPath = @"";
        public string ProductionLogPath
        {
            get => _productionLogPath;
            set { if (_productionLogPath != value) { _productionLogPath = value; OnPropertyChanged(); } }
        }

        private string _alarmLogPath = @"";
        public string AlarmLogPath
        {
            get => _alarmLogPath;
            set { if (_alarmLogPath != value) { _alarmLogPath = value; OnPropertyChanged(); } }
        }

        private string _ioMapCsvPath = @"";
        public string IoMapCsvPath
        {
            get => _ioMapCsvPath;
            set { if (_ioMapCsvPath != value) { _ioMapCsvPath = value; OnPropertyChanged(); } }
        }

        private string _mcpServerIP = "127.0.0.1:8081";
        public string MCPServerIP
        {
            get => _mcpServerIP;
            set { if (_mcpServerIP != value) { _mcpServerIP = value; OnPropertyChanged(); } }
        }
        private string _URL = "";
        public string URL
        {
            get => _URL;
            set { if (_URL != value) { _URL = value; OnPropertyChanged(); } }
        }

        private string _autoKey = "";
        public string AutoKey
        {
            get => _autoKey;
            set { if (_autoKey != value) { _autoKey = value; OnPropertyChanged(); } }
        }

        private string _titleBarText = "T66-TCT Program Powered By EW AI";
        public string TitleBarText
        {
            get => _titleBarText;
            set { if (_titleBarText != value) { _titleBarText = value; OnPropertyChanged(); } }
        }

        private string _user = string.Empty;
        public string User
        {
            get => _user;
            set { if (_user != value) { _user = value; OnPropertyChanged(); } }
        }

        private string _machineCode = "";
        public string MachineCode
        {
            get => _machineCode;
            set { if (_machineCode != value) { _machineCode = value; OnPropertyChanged(); } }
        }

        private string _chatKey = "";
        public string ChatKey
        {
            get => _chatKey;
            set { if (_chatKey != value) { _chatKey = value; OnPropertyChanged(); } }
        }

        private string _documentKey = "";
        public string DocumentKey
        {
            get => _documentKey;
            set { if (_documentKey != value) { _documentKey = value; OnPropertyChanged(); } }
        }

        private string _visionKey = "";
        public string VisionKey
        {
            get => _visionKey;
            set { if (_visionKey != value) { _visionKey = value; OnPropertyChanged(); } }
        }

        private string _reportKey = "";
        public string ReportKey
        {
            get => _reportKey;
            set { if (_reportKey != value) { _reportKey = value; OnPropertyChanged(); } }
        }

        private string _earlyWarningKey = "";
        public string EarlyWarningKey
        {
            get => _earlyWarningKey;
            set { if (_earlyWarningKey != value) { _earlyWarningKey = value; OnPropertyChanged(); } }
        }

        private string _performanceKey = "";
        public string PerformanceKey
        {
            get => _performanceKey;
            set { if (_performanceKey != value) { _performanceKey = value; OnPropertyChanged(); } }
        }

        private bool _enablePerformanceMonitor = true;
        public bool EnablePerformanceMonitor
        {
            get => _enablePerformanceMonitor;
            set { if (_enablePerformanceMonitor != value) { _enablePerformanceMonitor = value; OnPropertyChanged(); } }
        }

        private bool _enableDesktopVision;
        public bool EnableDesktopVision
        {
            get => _enableDesktopVision;
            set { if (_enableDesktopVision != value) { _enableDesktopVision = value; OnPropertyChanged(); } }
        }

        private int _desktopVisionIntervalSeconds = 10;
        public int DesktopVisionIntervalSeconds
        {
            get => _desktopVisionIntervalSeconds;
            set
            {
                if (_desktopVisionIntervalSeconds != value)
                {
                    _desktopVisionIntervalSeconds = value;
                    OnPropertyChanged();
                }
            }
        }

        private float _diskUsageThresholdPercent = 90f;
        public float DiskUsageThresholdPercent
        {
            get => _diskUsageThresholdPercent;
            set
            {
                if (Math.Abs(_diskUsageThresholdPercent - value) > 0.01f)
                {
                    _diskUsageThresholdPercent = value;
                    OnPropertyChanged();
                }
            }
        }

        private bool _enableAgentControlModule = true;
        public bool EnableAgentControlModule
        {
            get => _enableAgentControlModule;
            set { if (_enableAgentControlModule != value) { _enableAgentControlModule = value; OnPropertyChanged(); } }
        }

        private bool _enableAgentAutomation = true;
        public bool EnableAgentAutomation
        {
            get => _enableAgentAutomation;
            set { if (_enableAgentAutomation != value) { _enableAgentAutomation = value; OnPropertyChanged(); } }
        }

        private bool _enableAgentApproval = true;
        public bool EnableAgentApproval
        {
            get => _enableAgentApproval;
            set { if (_enableAgentApproval != value) { _enableAgentApproval = value; OnPropertyChanged(); } }
        }

        private bool _agentApprovalHighRiskOnly = true;
        public bool AgentApprovalHighRiskOnly
        {
            get => _agentApprovalHighRiskOnly;
            set { if (_agentApprovalHighRiskOnly != value) { _agentApprovalHighRiskOnly = value; OnPropertyChanged(); } }
        }

        private bool _agentDryRun;
        public bool AgentDryRun
        {
            get => _agentDryRun;
            set { if (_agentDryRun != value) { _agentDryRun = value; OnPropertyChanged(); } }
        }

        private int _agentMaxRetries = 1;
        public int AgentMaxRetries
        {
            get => _agentMaxRetries;
            set
            {
                if (_agentMaxRetries != value)
                {
                    _agentMaxRetries = value;
                    OnPropertyChanged();
                }
            }
        }

        private int _agentActionVerifyTimeoutMs = 900;
        public int AgentActionVerifyTimeoutMs
        {
            get => _agentActionVerifyTimeoutMs;
            set
            {
                if (_agentActionVerifyTimeoutMs != value)
                {
                    _agentActionVerifyTimeoutMs = value;
                    OnPropertyChanged();
                }
            }
        }

        private bool _clearMachineAlarmsShadowMode;
        public bool ClearMachineAlarmsShadowMode
        {
            get => _clearMachineAlarmsShadowMode;
            set
            {
                if (_clearMachineAlarmsShadowMode != value)
                {
                    _clearMachineAlarmsShadowMode = value;
                    OnPropertyChanged();
                }
            }
        }

        private bool _flatFileLayout;
        [JsonProperty("flatFileLayout")]
        public bool FlatFileLayout
        {
            get => _flatFileLayout;
            set { if (_flatFileLayout != value) { _flatFileLayout = value; OnPropertyChanged(); } }
        }

        private bool _useOkNgSplitTables;
        public bool UseOkNgSplitTables
        {
            get => _useOkNgSplitTables;
            set { if (_useOkNgSplitTables != value) { _useOkNgSplitTables = value; OnPropertyChanged(); } }
        }

        private WarningRuleOptions _warningOptions = WarningRuleOptions.CreateDefault();
        [JsonProperty("warningOptions")]
        public WarningRuleOptions WarningOptions
        {
            get => _warningOptions;
            set
            {
                var normalized = WarningRuleOptions.Normalize(value);
                if (!ReferenceEquals(_warningOptions, normalized))
                {
                    _warningOptions = normalized;
                    OnPropertyChanged();
                }
                else
                {
                    _warningOptions = normalized;
                }
            }
        }
        public static AppConfig CreateDefault() => new AppConfig();

        public event PropertyChangedEventHandler PropertyChanged;
        private void OnPropertyChanged([CallerMemberName] string name = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}

// === 同文件内：配置读写服务 ===
namespace EW_Assistant.Services
{
    using EW_Assistant.Settings;
    using System.Text;

    public static class ConfigService
    {
        public static string FilePath { get; } =
            Path.Combine("D:\\", "AppConfig.json");

        // 共享实例：全 app 共用这一个，便于 XAML 绑定自动刷新
        private static AppConfig _current;
        public static AppConfig Current => _current ??= Load();

        public static event EventHandler<AppConfig> ConfigChanged;

        public static AppConfig Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var json = File.ReadAllText(FilePath, new UTF8Encoding(false));
                    var cfg = JsonConvert.DeserializeObject<AppConfig>(json);
                    if (cfg != null)
                    {
                        EnsureMcpFields(cfg);
                        _current = cfg;
                        ConfigChanged?.Invoke(null, _current);
                        return _current;
                    }
                }
            }
            catch { /* 忽略，走默认 */ }

            _current = AppConfig.CreateDefault();
            EnsureMcpFields(_current);
            Save(_current);                 // 首次落盘
            ConfigChanged?.Invoke(null, _current);
            return _current;
        }

        public static void Save(AppConfig cfg)
        {
            var dir = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            EnsureMcpFields(cfg);

            var json = JsonConvert.SerializeObject(cfg, Formatting.Indented);
            File.WriteAllText(FilePath, json, new UTF8Encoding(false));

            if (_current == null)
            {
                _current = cfg;
            }
            else
            {
                _current.ProductionLogPath = cfg.ProductionLogPath;
                _current.AlarmLogPath = cfg.AlarmLogPath;
                _current.IoMapCsvPath = cfg.IoMapCsvPath;
                _current.MCPServerIP = cfg.MCPServerIP;
                _current.URL = cfg.URL;
                _current.AutoKey = cfg.AutoKey;
                _current.TitleBarText = cfg.TitleBarText;
                _current.User = cfg.User;
                _current.MachineCode = cfg.MachineCode;
                _current.ChatKey = cfg.ChatKey;
                _current.DocumentKey = cfg.DocumentKey;
                _current.VisionKey = cfg.VisionKey;
                _current.ReportKey = cfg.ReportKey;
                _current.EarlyWarningKey = cfg.EarlyWarningKey;
                _current.PerformanceKey = cfg.PerformanceKey;
                _current.EnablePerformanceMonitor = cfg.EnablePerformanceMonitor;
                _current.EnableDesktopVision = cfg.EnableDesktopVision;
                _current.DesktopVisionIntervalSeconds = cfg.DesktopVisionIntervalSeconds;
                _current.DiskUsageThresholdPercent = cfg.DiskUsageThresholdPercent;
                _current.EnableAgentControlModule = cfg.EnableAgentControlModule;
                _current.EnableAgentAutomation = cfg.EnableAgentAutomation;
                _current.EnableAgentApproval = cfg.EnableAgentApproval;
                _current.AgentApprovalHighRiskOnly = cfg.AgentApprovalHighRiskOnly;
                _current.AgentDryRun = cfg.AgentDryRun;
                _current.AgentMaxRetries = cfg.AgentMaxRetries;
                _current.AgentActionVerifyTimeoutMs = cfg.AgentActionVerifyTimeoutMs;
                _current.ClearMachineAlarmsShadowMode = cfg.ClearMachineAlarmsShadowMode;
                _current.FlatFileLayout = cfg.FlatFileLayout;
                _current.UseOkNgSplitTables = cfg.UseOkNgSplitTables;
                _current.WarningOptions = cfg.WarningOptions ?? WarningRuleOptions.CreateDefault();
            }

            ConfigChanged?.Invoke(null, _current);
        }


        private static void EnsureMcpFields(AppConfig cfg)
        {
            if (cfg == null) return;

            if (string.IsNullOrWhiteSpace(cfg.ProductionLogPath))
                cfg.ProductionLogPath = @"D:\";

            if (string.IsNullOrWhiteSpace(cfg.AlarmLogPath))
                cfg.AlarmLogPath = @"D:\";

            if (string.IsNullOrWhiteSpace(cfg.IoMapCsvPath))
                cfg.IoMapCsvPath = @"D:\";
            if (string.IsNullOrWhiteSpace(cfg.MCPServerIP))
                cfg.MCPServerIP = "127.0.0.1:8081";
            if (cfg.ReportKey == null)
                cfg.ReportKey = string.Empty;
            if (cfg.VisionKey == null)
                cfg.VisionKey = string.Empty;
            if (cfg.TitleBarText == null)
                cfg.TitleBarText = "T66-TCT Program Powered By EW AI";
            if (string.IsNullOrWhiteSpace(cfg.User))
                cfg.User = Environment.MachineName;
            if (cfg.MachineCode == null)
                cfg.MachineCode = string.Empty;
            if (cfg.PerformanceKey == null)
                cfg.PerformanceKey = string.Empty;
            if (cfg.DesktopVisionIntervalSeconds <= 0)
                cfg.DesktopVisionIntervalSeconds = 10;
            if (cfg.DesktopVisionIntervalSeconds > 3600)
                cfg.DesktopVisionIntervalSeconds = 3600;
            if (cfg.DiskUsageThresholdPercent <= 0f)
                cfg.DiskUsageThresholdPercent = 90f;
            if (cfg.DiskUsageThresholdPercent > 100f)
                cfg.DiskUsageThresholdPercent = 100f;
            if (cfg.AgentMaxRetries < 0)
                cfg.AgentMaxRetries = 0;
            if (cfg.AgentMaxRetries > 3)
                cfg.AgentMaxRetries = 3;
            if (cfg.AgentActionVerifyTimeoutMs < 200)
                cfg.AgentActionVerifyTimeoutMs = 900;
            if (cfg.AgentActionVerifyTimeoutMs > 5000)
                cfg.AgentActionVerifyTimeoutMs = 5000;
            cfg.WarningOptions = WarningRuleOptions.Normalize(cfg.WarningOptions);
        }

        public static bool IsAgentControlModuleEnabled(AppConfig cfg = null)
        {
            var current = cfg ?? _current;
            if (current == null)
                current = Load();

            return current?.EnableAgentControlModule ?? true;
        }

    }
}
