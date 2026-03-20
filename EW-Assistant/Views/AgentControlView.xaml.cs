using EW_Assistant.Services;
using EW_Assistant.Settings;
using System;
using System.ComponentModel;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace EW_Assistant.Views
{
    /// <summary>
    /// 智能体控制最小闭环验证页：聚焦整屏截图、Dify 多轮任务流与执行回传。
    /// </summary>
    public partial class AgentControlView : UserControl, INotifyPropertyChanged
    {
        public bool IsModuleEnabled => AgentAutomationService.ModuleEnabled;

        private string _runtimeStatus = "状态检测中...";
        public string RuntimeStatus
        {
            get => _runtimeStatus;
            set
            {
                if (!string.Equals(_runtimeStatus, value, StringComparison.Ordinal))
                {
                    _runtimeStatus = value;
                    OnPropertyChanged();
                }
            }
        }

        private string _moduleStatus = string.Empty;
        public string ModuleStatus
        {
            get => _moduleStatus;
            set
            {
                if (!string.Equals(_moduleStatus, value, StringComparison.Ordinal))
                {
                    _moduleStatus = value;
                    OnPropertyChanged();
                }
            }
        }

        private bool _configSubscribed;

        public AgentControlView()
        {
            InitializeComponent();
            DataContext = this;
            RefreshModuleStatus();
            Loaded += AgentControlView_Loaded;
            Unloaded += AgentControlView_Unloaded;
        }

        private async void AgentControlView_Loaded(object sender, RoutedEventArgs e)
        {
            if (!_configSubscribed)
            {
                ConfigService.ConfigChanged += ConfigService_ConfigChanged;
                _configSubscribed = true;
            }

            RefreshModuleStatus();
            await RefreshRuntimeStatusAsync();
        }

        private void AgentControlView_Unloaded(object sender, RoutedEventArgs e)
        {
            if (_configSubscribed)
            {
                ConfigService.ConfigChanged -= ConfigService_ConfigChanged;
                _configSubscribed = false;
            }
        }

        private void ConfigService_ConfigChanged(object sender, AppConfig cfg)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                OnPropertyChanged(nameof(IsModuleEnabled));
                RefreshModuleStatus();
                StartRuntimeStatusRefresh();
            }), DispatcherPriority.Background);
        }

        private void RefreshModuleStatus()
        {
            ModuleStatus = IsModuleEnabled
                ? "当前只保留多轮任务流入口，先验证“完整整屏截图 -> Dify workflow 循环执行 -> 执行回传”的核心流程。"
                : "模块已冻结，请先在设置页开启“智能体控制模块”。";
        }

        private async Task RefreshRuntimeStatusAsync()
        {
            if (!IsModuleEnabled)
            {
                RuntimeStatus = "智能体控制模块已冻结，本页不执行整屏抓图或多轮任务流。";
                return;
            }

            try
            {
                var cfg = ConfigService.Current ?? ConfigService.Load();
                var endpoint = cfg?.MCPServerIP;
                if (!TryParseEndpoint(endpoint, out var host, out var port))
                {
                    RuntimeStatus = $"MCP 地址无效：{endpoint}";
                    return;
                }

                var reachable = await ProbeTcpAsync(host, port, 1500);
                var statusText = reachable ? "在线" : "离线";
                RuntimeStatus = $"MCP 监听检查：{host}:{port} {statusText}。当前多轮任务流依赖 /runtime/observe、/runtime/capture 与 /runtime/command。";
            }
            catch (Exception ex)
            {
                RuntimeStatus = "状态刷新失败：" + ex.Message;
            }
        }

        private static bool TryParseEndpoint(string endpoint, out string host, out int port)
        {
            host = string.Empty;
            port = 0;
            if (string.IsNullOrWhiteSpace(endpoint))
                return false;

            var text = endpoint.Trim();
            if (!text.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !text.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                text = "http://" + text;
            }

            if (!Uri.TryCreate(text, UriKind.Absolute, out var uri))
                return false;

            if (string.IsNullOrWhiteSpace(uri.Host) || uri.Port <= 0)
                return false;

            host = uri.Host;
            port = uri.Port;
            return true;
        }

        private static async Task<bool> ProbeTcpAsync(string host, int port, int timeoutMs)
        {
            return await Task.Run(() =>
            {
                try
                {
                    using var client = new TcpClient();
                    var asyncResult = client.BeginConnect(host, port, null, null);
                    using (asyncResult.AsyncWaitHandle)
                    {
                        if (!asyncResult.AsyncWaitHandle.WaitOne(timeoutMs))
                            return false;
                    }

                    try
                    {
                        client.EndConnect(asyncResult);
                        return client.Connected;
                    }
                    catch
                    {
                        return false;
                    }
                }
                catch
                {
                    return false;
                }
            }, CancellationToken.None).ConfigureAwait(false);
        }

        private void StartRuntimeStatusRefresh()
        {
            var task = RefreshRuntimeStatusAsync();
            task.ContinueWith(
                t =>
                {
                    var _ = t.Exception;
                },
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }

        private async void BtnRefreshStatus_Click(object sender, RoutedEventArgs e)
        {
            await RefreshRuntimeStatusAsync();
            MainWindow.PostProgramInfo("[AgentControl] 已刷新智能体模块运行状态。", "info");
        }

        private void BtnOpenDebugWindow_Click(object sender, RoutedEventArgs e)
        {
            RuntimeView?.OpenDebugWindow();
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
