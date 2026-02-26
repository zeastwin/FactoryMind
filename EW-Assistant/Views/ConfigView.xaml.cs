// ConfigView.xaml.cs  —— 合并版（包含 ConfigView + AppConfig + ConfigService）
using EW_Assistant.Services;
using EW_Assistant.Warnings;
using Newtonsoft.Json;   // 需安装包：Install-Package Newtonsoft.Json
using Newtonsoft.Json.Linq;
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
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

                if (Config.DesktopVisionIntervalSeconds < 1 || Config.DesktopVisionIntervalSeconds > 3600)
                {
                    MainWindow.PostProgramInfo("桌面视觉间隔需在 1-3600 秒之间。", "warn");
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

        private async void BtnVisionTest_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(Config?.URL))
                {
                    MainWindow.PostProgramInfo("[VisionTest] URL 未配置。", "warn");
                    return;
                }

                if (string.IsNullOrWhiteSpace(Config.VisionKey))
                {
                    MainWindow.PostProgramInfo("[VisionTest] VisionKey 未配置。", "warn");
                    return;
                }

                var captureDir = Path.Combine(@"D:\", "Data", "AiLog", "VisionCapture");
                Directory.CreateDirectory(captureDir);

                var bounds = System.Windows.Forms.SystemInformation.VirtualScreen;
                if (bounds.Width <= 0 || bounds.Height <= 0)
                {
                    MainWindow.PostProgramInfo("[VisionTest] 当前桌面尺寸无效，无法截图。", "error");
                    return;
                }

                var fileName = "desktop-" + DateTime.Now.ToString("yyyyMMdd-HHmmssfff") + ".png";
                var filePath = Path.Combine(captureDir, fileName);
                using (var bitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb))
                {
                    using var graphics = Graphics.FromImage(bitmap);
                    graphics.CopyFromScreen(
                        sourceX: bounds.Left,
                        sourceY: bounds.Top,
                        destinationX: 0,
                        destinationY: 0,
                        blockRegionSize: new System.Drawing.Size(bounds.Width, bounds.Height),
                        copyPixelOperation: CopyPixelOperation.SourceCopy);
                    bitmap.Save(filePath, ImageFormat.Png);
                }

                var baseUrl = Config.URL.TrimEnd('/');
                var uploadUrl = baseUrl + "/files/upload";
                var runUrl = baseUrl + "/workflows/run";
                const string userId = "abc-123";
                const string mimeType = "image/png";

                MainWindow.PostProgramInfo("[VisionTest] 已截取当前桌面：" + filePath, "info");
                MainWindow.PostProgramInfo("[VisionTest] 开始上传截图：" + fileName, "info");

                using var http = new HttpClient();
                http.Timeout = TimeSpan.FromSeconds(60);
                http.DefaultRequestHeaders.Authorization =
                    new AuthenticationHeaderValue("Bearer", Config.VisionKey.Trim());

                using var form = new MultipartFormDataContent();
                using var stream = File.OpenRead(filePath);
                using var fileContent = new StreamContent(stream);
                fileContent.Headers.ContentType = new MediaTypeHeaderValue(mimeType);
                form.Add(fileContent, "file", fileName);
                form.Add(new StringContent(userId, Encoding.UTF8), "user");

                using var response = await http.PostAsync(uploadUrl, form);
                var body = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                {
                    MainWindow.PostProgramInfo(
                        $"[VisionTest] 上传失败，HTTP {(int)response.StatusCode}：{body}", "error");
                    MessageBox.Show(
                        $"视觉测试上传失败（HTTP {(int)response.StatusCode}）。\n{body}",
                        "视觉测试失败",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                    return;
                }

                string fileId = string.Empty;
                string uploadedName = fileName;
                string uploadedMime = mimeType;
                long uploadedSize = 0;

                try
                {
                    var json = JObject.Parse(body);
                    fileId = json.Value<string>("id") ?? string.Empty;
                    uploadedName = json.Value<string>("name") ?? uploadedName;
                    uploadedMime = json.Value<string>("mime_type") ?? uploadedMime;
                    uploadedSize = json.Value<long?>("size") ?? 0;
                }
                catch
                {
                }

                if (string.IsNullOrWhiteSpace(fileId))
                {
                    MainWindow.PostProgramInfo("[VisionTest] 上传成功但未返回 file_id。", "error");
                    MessageBox.Show(
                        "视觉测试上传成功，但未返回 file_id，无法继续调用 Workflow。",
                        "视觉测试失败",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                    return;
                }

                MainWindow.PostProgramInfo("[VisionTest] 上传成功，file_id=" + fileId, "ok");
                MainWindow.PostProgramInfo("[VisionTest] 开始调用 Workflow：inputs.picture(单文件) + inputs.prompt", "info");

                var runPayload = new JObject
                {
                    ["inputs"] = new JObject
                    {
                        ["picture"] = new JObject
                        {
                            ["type"] = "image",
                            ["transfer_method"] = "local_file",
                            ["upload_file_id"] = fileId
                        },
                        ["prompt"] = "请分析图片并提取关键信息。"
                    },
                    ["response_mode"] = "blocking",
                    ["user"] = userId
                };

                using var runContent = new StringContent(runPayload.ToString(Formatting.None), Encoding.UTF8, "application/json");
                using var runResponse = await http.PostAsync(runUrl, runContent);
                var runBody = await runResponse.Content.ReadAsStringAsync();

                if (!runResponse.IsSuccessStatusCode)
                {
                    MainWindow.PostProgramInfo(
                        $"[VisionTest] Workflow 调用失败，HTTP {(int)runResponse.StatusCode}：{runBody}", "error");
                    MessageBox.Show(
                        "视觉测试上传成功，但 Workflow 调用失败。\n"
                        + $"HTTP {(int)runResponse.StatusCode}\n"
                        + runBody,
                        "视觉测试失败",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                    return;
                }

                string workflowResult = string.Empty;
                try
                {
                    var runJson = JObject.Parse(runBody);
                    var data = runJson["data"] as JObject ?? runJson;
                    var status = data.Value<string>("status") ?? runJson.Value<string>("status") ?? string.Empty;
                    if (!string.Equals(status, "succeeded", StringComparison.OrdinalIgnoreCase))
                    {
                        var errorMsg = data["error"]?.ToString() ?? runJson["error"]?.ToString() ?? "未知错误";
                        throw new InvalidOperationException("Workflow 状态异常：" + status + "，" + errorMsg);
                    }

                    var outputs = data["outputs"] as JObject;
                    workflowResult = outputs?["text"]?.ToString();
                    if (string.IsNullOrWhiteSpace(workflowResult) && outputs != null)
                        workflowResult = outputs.ToString(Formatting.None);
                    if (string.IsNullOrWhiteSpace(workflowResult))
                        workflowResult = "(Workflow 未返回 text/outputs)";
                }
                catch (Exception ex)
                {
                    MainWindow.PostProgramInfo("[VisionTest] Workflow 响应解析失败：" + ex.Message, "warn");
                    workflowResult = "(解析失败) " + runBody;
                }

                MainWindow.PostProgramInfo("[VisionTest] Workflow 调用成功。", "ok");
                MessageBox.Show(
                    "视觉测试成功。\n"
                    + "file_id: " + fileId + "\n"
                    + "name: " + uploadedName + "\n"
                    + "mime: " + uploadedMime + "\n"
                    + "size: " + uploadedSize + " bytes\n\n"
                    + "workflow_result:\n" + workflowResult,
                    "视觉测试成功",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MainWindow.PostProgramInfo("[VisionTest] 上传异常：" + ex.Message, "error");
                MessageBox.Show(
                    "视觉上传测试异常：\n" + ex.Message,
                    "视觉测试异常",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private void DesktopVisionToggle_Changed(object sender, RoutedEventArgs e)
        {
            try
            {
                if (Config == null)
                    return;

                if (Config.DesktopVisionIntervalSeconds < 1)
                    Config.DesktopVisionIntervalSeconds = 10;
                if (Config.DesktopVisionIntervalSeconds > 3600)
                    Config.DesktopVisionIntervalSeconds = 3600;

                if (Config.EnableDesktopVision)
                {
                    DesktopVisionService.Instance.StartOrRestart(
                        Config.URL,
                        Config.VisionKey,
                        Config.DesktopVisionIntervalSeconds);
                }
                else
                {
                    DesktopVisionService.Instance.Stop();
                }
            }
            catch (Exception ex)
            {
                MainWindow.PostProgramInfo("[DesktopVision] 开关切换失败：" + ex.Message, "error");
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
    using System.Security.Policy;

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
    using System.Collections.Generic;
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
            cfg.WarningOptions = WarningRuleOptions.Normalize(cfg.WarningOptions);
        }

    }

    /// <summary>
    /// 桌面视觉轮询服务：按配置间隔执行“截图 -> 上传 -> Workflow 推理 -> 记录日志”。
    /// </summary>
    public sealed class DesktopVisionService
    {
        private static readonly Lazy<DesktopVisionService> s_lazy =
            new Lazy<DesktopVisionService>(() => new DesktopVisionService());

        private const string UserId = "abc-123";
        private const string PromptText = "请分析图片并提取关键信息。";
        private static readonly object s_logLock = new object();

        private readonly object _gate = new object();
        private CancellationTokenSource _cts;
        private Task _worker;
        private string _baseUrl = string.Empty;
        private string _apiKey = string.Empty;
        private int _intervalSeconds = 10;

        public static DesktopVisionService Instance => s_lazy.Value;

        private DesktopVisionService() { }

        public void ApplyConfig(AppConfig cfg)
        {
            if (cfg == null || !cfg.EnableDesktopVision)
            {
                Stop();
                return;
            }

            StartOrRestart(cfg.URL, cfg.VisionKey, cfg.DesktopVisionIntervalSeconds);
        }

        public void StartOrRestart(string baseUrl, string apiKey, int intervalSeconds)
        {
            var url = string.IsNullOrWhiteSpace(baseUrl) ? string.Empty : baseUrl.TrimEnd('/');
            var key = string.IsNullOrWhiteSpace(apiKey) ? string.Empty : apiKey.Trim();
            var interval = NormalizeIntervalSeconds(intervalSeconds);

            if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(key))
            {
                Stop();
                MainWindow.PostProgramInfo("[DesktopVision] 未启动：URL 或 VisionKey 未配置。", "warn");
                return;
            }

            bool started = false;
            lock (_gate)
            {
                var shouldRestart =
                    _cts == null
                    || _worker == null
                    || _worker.IsCompleted
                    || !string.Equals(_baseUrl, url, StringComparison.Ordinal)
                    || !string.Equals(_apiKey, key, StringComparison.Ordinal)
                    || _intervalSeconds != interval;

                if (!shouldRestart)
                    return;

                StopNoLock();

                _baseUrl = url;
                _apiKey = key;
                _intervalSeconds = interval;

                _cts = new CancellationTokenSource();
                var token = _cts.Token;
                _worker = Task.Run(() => LoopAsync(url, key, interval, token), token);
                started = true;
            }

            if (started)
                MainWindow.PostProgramInfo($"[DesktopVision] 已启动，间隔 {interval} 秒。", "ok");
        }

        public void Stop()
        {
            bool stopped;
            lock (_gate)
            {
                stopped = StopNoLock();
            }

            if (stopped)
                MainWindow.PostProgramInfo("[DesktopVision] 已停止。", "warn");
        }

        private bool StopNoLock()
        {
            if (_cts == null)
                return false;

            try { _cts.Cancel(); } catch { }
            _cts = null;
            _worker = null;
            _baseUrl = string.Empty;
            _apiKey = string.Empty;
            _intervalSeconds = 10;
            return true;
        }

        private async Task LoopAsync(string baseUrl, string apiKey, int intervalSeconds, CancellationToken token)
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(180) };
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

            while (!token.IsCancellationRequested)
            {
                try
                {
                    var result = await RunOneCycleAsync(http, baseUrl, token).ConfigureAwait(false);
                    var preview = BuildPreview(result.ResultText, 180);
                    MainWindow.PostProgramInfo("[DesktopVision] AI结果：" + preview, "ok");
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    MainWindow.PostProgramInfo("[DesktopVision] 本轮执行失败：" + ex.Message, "error");
                    WriteTrace("CycleFailed", null, null, ex.ToString());
                }

                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(intervalSeconds), token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }

        private async Task<DesktopVisionCycleResult> RunOneCycleAsync(HttpClient http, string baseUrl, CancellationToken token)
        {
            var rootDir = Path.Combine(@"D:\", "Data", "AiLog", "VisionDeskTopLog");
            Directory.CreateDirectory(rootDir);

            var bounds = System.Windows.Forms.SystemInformation.VirtualScreen;
            if (bounds.Width <= 0 || bounds.Height <= 0)
                throw new InvalidOperationException("桌面尺寸无效，无法截图。");

            var fileName = "desktop-" + DateTime.Now.ToString("yyyyMMdd-HHmmssfff") + ".png";
            var filePath = Path.Combine(rootDir, fileName);

            using (var bitmap = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format32bppArgb))
            {
                using var graphics = Graphics.FromImage(bitmap);
                graphics.CopyFromScreen(
                    sourceX: bounds.Left,
                    sourceY: bounds.Top,
                    destinationX: 0,
                    destinationY: 0,
                    blockRegionSize: new System.Drawing.Size(bounds.Width, bounds.Height),
                    copyPixelOperation: CopyPixelOperation.SourceCopy);
                bitmap.Save(filePath, ImageFormat.Png);
            }

            MainWindow.PostProgramInfo("[DesktopVision] 已抓取桌面截图：" + filePath, "info");

            var uploadUrl = baseUrl + "/files/upload";
            using var form = new MultipartFormDataContent();
            using var stream = File.OpenRead(filePath);
            using var fileContent = new StreamContent(stream);
            fileContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            form.Add(fileContent, "file", fileName);
            form.Add(new StringContent(UserId, Encoding.UTF8), "user");

            using var uploadResponse = await http.PostAsync(uploadUrl, form, token).ConfigureAwait(false);
            var uploadBody = await uploadResponse.Content.ReadAsStringAsync().ConfigureAwait(false);
            if (!uploadResponse.IsSuccessStatusCode)
                throw new InvalidOperationException("上传截图失败，HTTP " + (int)uploadResponse.StatusCode + "：" + uploadBody);

            var uploadJson = JObject.Parse(uploadBody);
            var fileId = uploadJson.Value<string>("id") ?? string.Empty;
            if (string.IsNullOrWhiteSpace(fileId))
                throw new InvalidOperationException("上传成功但未返回 file_id。");

            MainWindow.PostProgramInfo("[DesktopVision] 截图上传成功，file_id=" + fileId, "ok");

            var runPayload = new JObject
            {
                ["inputs"] = new JObject
                {
                    ["picture"] = new JObject
                    {
                        ["type"] = "image",
                        ["transfer_method"] = "local_file",
                        ["upload_file_id"] = fileId
                    },
                    ["prompt"] = PromptText
                },
                ["response_mode"] = "blocking",
                ["user"] = UserId
            };

            var runUrl = baseUrl + "/workflows/run";
            using var runContent = new StringContent(runPayload.ToString(Formatting.None), Encoding.UTF8, "application/json");
            using var runResponse = await http.PostAsync(runUrl, runContent, token).ConfigureAwait(false);
            var runBody = await runResponse.Content.ReadAsStringAsync().ConfigureAwait(false);
            if (!runResponse.IsSuccessStatusCode)
                throw new InvalidOperationException("Workflow 调用失败，HTTP " + (int)runResponse.StatusCode + "：" + runBody);

            var runJson = JObject.Parse(runBody);
            var data = runJson["data"] as JObject ?? runJson;
            var status = data.Value<string>("status") ?? runJson.Value<string>("status") ?? string.Empty;
            if (!string.Equals(status, "succeeded", StringComparison.OrdinalIgnoreCase))
            {
                var errorMsg = data["error"]?.ToString() ?? runJson["error"]?.ToString() ?? "未知错误";
                throw new InvalidOperationException("Workflow 状态异常：" + status + "，" + errorMsg);
            }

            var outputs = data["outputs"] as JObject;
            var resultText = outputs?["text"]?.ToString();
            if (string.IsNullOrWhiteSpace(resultText) && outputs != null)
                resultText = outputs.ToString(Formatting.None);
            if (string.IsNullOrWhiteSpace(resultText))
                resultText = "(Workflow 未返回 text/outputs)";

            WriteTrace("CycleSucceeded", filePath, fileId, resultText);
            return new DesktopVisionCycleResult
            {
                FilePath = filePath,
                FileId = fileId,
                ResultText = resultText
            };
        }

        private static int NormalizeIntervalSeconds(int seconds)
        {
            if (seconds < 1) return 10;
            if (seconds > 3600) return 3600;
            return seconds;
        }

        private static string BuildPreview(string text, int maxLength)
        {
            var value = text ?? string.Empty;
            var oneLine = value.Replace("\r", " ").Replace("\n", " ").Trim();
            if (oneLine.Length <= maxLength) return oneLine;
            return oneLine.Substring(0, maxLength) + "...";
        }

        private static void WriteTrace(string tag, string filePath, string fileId, string result)
        {
            try
            {
                var rootDir = Path.Combine(@"D:\", "Data", "AiLog", "VisionDeskTopLog");
                Directory.CreateDirectory(rootDir);
                var logPath = Path.Combine(rootDir, DateTime.Now.ToString("yyyy-MM-dd") + ".log");
                var sb = new StringBuilder();
                sb.AppendLine(new string('=', 72));
                sb.AppendLine("[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] " + tag);
                if (!string.IsNullOrWhiteSpace(filePath))
                    sb.AppendLine("screenshot: " + filePath);
                if (!string.IsNullOrWhiteSpace(fileId))
                    sb.AppendLine("file_id: " + fileId);
                sb.AppendLine("result:");
                sb.AppendLine(result ?? string.Empty);

                lock (s_logLock)
                {
                    File.AppendAllText(logPath, sb.ToString(), new UTF8Encoding(false));
                }
            }
            catch
            {
                // 日志失败时静默，不影响主流程
            }
        }

        private sealed class DesktopVisionCycleResult
        {
            public string FilePath { get; set; }
            public string FileId { get; set; }
            public string ResultText { get; set; }
        }
    }

}
