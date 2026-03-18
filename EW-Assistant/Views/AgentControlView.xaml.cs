using EW_Assistant.Services;
using EW_Assistant.Settings;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace EW_Assistant.Views
{
    /// <summary>
    /// 智能体能力中心页面：统一承载任务控制、配置管理与界面感知子模块。
    /// </summary>
    public partial class AgentControlView : UserControl, INotifyPropertyChanged
    {
        public ObservableCollection<AgentModuleItem> ModuleItems { get; } = new ObservableCollection<AgentModuleItem>();
        public ObservableCollection<AgentRuntimeTaskDisplayItem> RuntimeTasks { get; } = new ObservableCollection<AgentRuntimeTaskDisplayItem>();
        public bool IsModuleEnabled => AgentAutomationService.ModuleEnabled;

        public string ToolExamples { get; }

        private string _latestSnapshotId = string.Empty;
        private string _latestTargetRef = "TARGET";

        private string _lastTestOutput = string.Empty;
        public string LastTestOutput
        {
            get => _lastTestOutput;
            set
            {
                if (!string.Equals(_lastTestOutput, value, StringComparison.Ordinal))
                {
                    _lastTestOutput = value;
                    OnPropertyChanged();
                }
            }
        }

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

        private string _taskRuntimeStatus = "任务状态加载中...";
        public string TaskRuntimeStatus
        {
            get => _taskRuntimeStatus;
            set
            {
                if (!string.Equals(_taskRuntimeStatus, value, StringComparison.Ordinal))
                {
                    _taskRuntimeStatus = value;
                    OnPropertyChanged();
                }
            }
        }

        private string _automationConfigStatus = "配置加载中...";
        public string AutomationConfigStatus
        {
            get => _automationConfigStatus;
            set
            {
                if (!string.Equals(_automationConfigStatus, value, StringComparison.Ordinal))
                {
                    _automationConfigStatus = value;
                    OnPropertyChanged();
                }
            }
        }

        private bool _enableDesktopVision;
        public bool EnableDesktopVision
        {
            get => _enableDesktopVision;
            set
            {
                if (_enableDesktopVision != value)
                {
                    _enableDesktopVision = value;
                    OnPropertyChanged();
                }
            }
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

        private bool _enableAgentAutomation = true;
        public bool EnableAgentAutomation
        {
            get => _enableAgentAutomation;
            set
            {
                if (_enableAgentAutomation != value)
                {
                    _enableAgentAutomation = value;
                    OnPropertyChanged();
                }
            }
        }

        private bool _enableAgentApproval = true;
        public bool EnableAgentApproval
        {
            get => _enableAgentApproval;
            set
            {
                if (_enableAgentApproval != value)
                {
                    _enableAgentApproval = value;
                    OnPropertyChanged();
                }
            }
        }

        private bool _agentApprovalHighRiskOnly = true;
        public bool AgentApprovalHighRiskOnly
        {
            get => _agentApprovalHighRiskOnly;
            set
            {
                if (_agentApprovalHighRiskOnly != value)
                {
                    _agentApprovalHighRiskOnly = value;
                    OnPropertyChanged();
                }
            }
        }

        private bool _agentDryRun;
        public bool AgentDryRun
        {
            get => _agentDryRun;
            set
            {
                if (_agentDryRun != value)
                {
                    _agentDryRun = value;
                    OnPropertyChanged();
                }
            }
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

        private string _selectedTaskId = string.Empty;
        private bool _runtimeSubscribed;
        private bool _configSubscribed;

        public AgentControlView()
        {
            InitializeComponent();
            DataContext = this;
            ToolExamples = BuildToolExamples();
            BuildModuleItems();
            LoadAutomationConfig(ConfigService.Current ?? ConfigService.Load());
            if (!IsModuleEnabled)
            {
                RuntimeStatus = "智能体控制模块已临时停用。";
                TaskRuntimeStatus = "模块已停用，任务控制不可用。";
                LastTestOutput = "模块已停用，全部测试与操作按钮已禁用。";
            }
            Loaded += AgentControlView_Loaded;
            Unloaded += AgentControlView_Unloaded;
        }

        private async void AgentControlView_Loaded(object sender, RoutedEventArgs e)
        {
            if (!IsModuleEnabled)
            {
                RefreshTaskRuntime();
                return;
            }

            if (!_configSubscribed)
            {
                ConfigService.ConfigChanged += ConfigService_ConfigChanged;
                _configSubscribed = true;
            }

            if (!_runtimeSubscribed)
            {
                AgentAutomationService.Instance.RuntimeChanged += AgentAutomationService_RuntimeChanged;
                _runtimeSubscribed = true;
            }

            LoadAutomationConfig(ConfigService.Current ?? ConfigService.Load());
            await RefreshRuntimeStatusAsync();
            RefreshTaskRuntime();
        }

        private void AgentControlView_Unloaded(object sender, RoutedEventArgs e)
        {
            if (_runtimeSubscribed)
            {
                AgentAutomationService.Instance.RuntimeChanged -= AgentAutomationService_RuntimeChanged;
                _runtimeSubscribed = false;
            }

            if (_configSubscribed)
            {
                ConfigService.ConfigChanged -= ConfigService_ConfigChanged;
                _configSubscribed = false;
            }
        }

        private void AgentAutomationService_RuntimeChanged(object sender, EventArgs e)
        {
            Dispatcher.BeginInvoke((Action)RefreshTaskRuntime, DispatcherPriority.Background);
        }

        private void ConfigService_ConfigChanged(object sender, AppConfig cfg)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                OnPropertyChanged(nameof(IsModuleEnabled));
                LoadAutomationConfig(cfg);
                RefreshTaskRuntime();
            }), DispatcherPriority.Background);
        }

        private void BuildModuleItems()
        {
            ModuleItems.Clear();
            ModuleItems.Add(new AgentModuleItem
            {
                Step = "步骤 1：会话队列",
                Scope = "已在 McpServer 增加 lane 串行与全局并发阈值，避免并发动作抢占同一上位机界面。",
                Status = "已实现"
            });
            ModuleItems.Add(new AgentModuleItem
            {
                Step = "步骤 2：动作策略",
                Scope = "已增加动作风险分级与确认门禁，危险动作（例如窗口关闭）必须显式 confirmed=true。",
                Status = "已实现"
            });
            ModuleItems.Add(new AgentModuleItem
            {
                Step = "步骤 3：Windows UI 工具",
                Scope = "已增加 UiSnapshot / UiActByRef / UiActByHwnd / UiWaitWindow，支持 snapshot-ref-act 闭环。",
                Status = "已实现"
            });
            ModuleItems.Add(new AgentModuleItem
            {
                Step = "步骤 4：AI 自动编排",
                Scope = "已接入 AUTO 分析后的 `agent_actions` 计划执行：解析 JSON 动作并调用 UiSnapshot/UiAct/UiWait，结果回写 AI 对话。",
                Status = "已实现"
            });
            ModuleItems.Add(new AgentModuleItem
            {
                Step = "步骤 5：审批与任务队列",
                Scope = "已增加任务控制台：支持审批、排队、暂停、恢复、终止，并可查看每个任务的进度与状态。",
                Status = "已实现"
            });
            ModuleItems.Add(new AgentModuleItem
            {
                Step = "步骤 6：动作验收与重试",
                Scope = "UiAct 系列动作增加执行后验收与 retries 机制，失败会自动返回明确错误并支持恢复重试。",
                Status = "已实现"
            });
            ModuleItems.Add(new AgentModuleItem
            {
                Step = "步骤 7：稳定选择器与监控缓存",
                Scope = "已增加 UiActBySelector 与 UiMonitorStatus，支持 selector 驱动和增量窗口缓存监控。",
                Status = "已实现"
            });
        }

        private void LoadAutomationConfig(AppConfig cfg)
        {
            if (cfg == null)
            {
                AutomationConfigStatus = "读取配置失败：配置对象为空。";
                return;
            }

            EnableDesktopVision = cfg.EnableDesktopVision;
            DesktopVisionIntervalSeconds = cfg.DesktopVisionIntervalSeconds;
            EnableAgentAutomation = cfg.EnableAgentAutomation;
            EnableAgentApproval = cfg.EnableAgentApproval;
            AgentApprovalHighRiskOnly = cfg.AgentApprovalHighRiskOnly;
            AgentDryRun = cfg.AgentDryRun;
            AgentMaxRetries = cfg.AgentMaxRetries;
            AgentActionVerifyTimeoutMs = cfg.AgentActionVerifyTimeoutMs;
            AutomationConfigStatus = $"配置已加载：{DateTime.Now:HH:mm:ss}";
        }

        private bool ValidateAutomationConfig(out string message)
        {
            var cfg = ConfigService.Current ?? ConfigService.Load();
            if (EnableDesktopVision &&
                (cfg == null
                 || string.IsNullOrWhiteSpace(cfg.URL)
                 || string.IsNullOrWhiteSpace(cfg.VisionKey)))
            {
                message = "启用桌面视觉前请先在设置页配置 URL 与 VisionKey。";
                return false;
            }

            if (DesktopVisionIntervalSeconds < 1 || DesktopVisionIntervalSeconds > 3600)
            {
                message = "桌面视觉间隔需在 1-3600 秒之间。";
                return false;
            }

            if (AgentMaxRetries < 0 || AgentMaxRetries > 3)
            {
                message = "智能体动作重试次数需在 0-3 之间。";
                return false;
            }

            if (AgentActionVerifyTimeoutMs < 200 || AgentActionVerifyTimeoutMs > 5000)
            {
                message = "智能体动作验收超时需在 200-5000 毫秒之间。";
                return false;
            }

            message = string.Empty;
            return true;
        }

        private bool SaveAutomationConfig(bool emitInfoLog)
        {
            if (!ValidateAutomationConfig(out var validationMessage))
            {
                AutomationConfigStatus = "保存失败：" + validationMessage;
                MainWindow.PostProgramInfo("[AgentControl] " + validationMessage, "warn");
                return false;
            }

            try
            {
                var cfg = ConfigService.Current ?? ConfigService.Load();
                if (cfg == null)
                {
                    AutomationConfigStatus = "保存失败：配置对象为空。";
                    MainWindow.PostProgramInfo("[AgentControl] 保存失败：配置对象为空。", "error");
                    return false;
                }

                cfg.EnableDesktopVision = EnableDesktopVision;
                cfg.DesktopVisionIntervalSeconds = DesktopVisionIntervalSeconds;
                cfg.EnableAgentAutomation = EnableAgentAutomation;
                cfg.EnableAgentApproval = EnableAgentApproval;
                cfg.AgentApprovalHighRiskOnly = AgentApprovalHighRiskOnly;
                cfg.AgentDryRun = AgentDryRun;
                cfg.AgentMaxRetries = AgentMaxRetries;
                cfg.AgentActionVerifyTimeoutMs = AgentActionVerifyTimeoutMs;
                ConfigService.Save(cfg);

                AutomationConfigStatus = $"配置已保存并应用：{DateTime.Now:HH:mm:ss}";
                if (emitInfoLog)
                    MainWindow.PostProgramInfo("[AgentControl] 已保存并应用截图分析与智能体执行配置。", "ok");
                return true;
            }
            catch (Exception ex)
            {
                AutomationConfigStatus = "保存失败：" + ex.Message;
                MainWindow.PostProgramInfo("[AgentControl] 保存配置失败：" + ex.Message, "error");
                return false;
            }
        }

        private void BtnSaveAutomationConfig_Click(object sender, RoutedEventArgs e)
        {
            SaveAutomationConfig(emitInfoLog: true);
        }

        private void BtnReloadAutomationConfig_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var fresh = ConfigService.Load();
                LoadAutomationConfig(fresh);
                MainWindow.PostProgramInfo("[AgentControl] 已重新读取截图分析与智能体配置。", "info");
            }
            catch (Exception ex)
            {
                AutomationConfigStatus = "读取失败：" + ex.Message;
                MainWindow.PostProgramInfo("[AgentControl] 重新读取配置失败：" + ex.Message, "error");
            }
        }

        private void BtnStartDesktopVision_Click(object sender, RoutedEventArgs e)
        {
            EnableDesktopVision = true;
            if (SaveAutomationConfig(emitInfoLog: false))
                MainWindow.PostProgramInfo("[AgentControl] 已开启桌面视觉截图分析。", "ok");
        }

        private void BtnStopDesktopVision_Click(object sender, RoutedEventArgs e)
        {
            EnableDesktopVision = false;
            if (SaveAutomationConfig(emitInfoLog: false))
                MainWindow.PostProgramInfo("[AgentControl] 已关闭桌面视觉截图分析。", "warn");
        }

        private async Task RefreshRuntimeStatusAsync()
        {
            if (!IsModuleEnabled)
            {
                RuntimeStatus = "智能体控制模块已临时停用。";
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
                RuntimeStatus = $"MCP 监听检查：{host}:{port} {statusText}；日志目录：D:\\Data\\AiLog\\McpTools";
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
            using var client = new TcpClient();
            var connectTask = client.ConnectAsync(host, port);
            var timeoutTask = Task.Delay(timeoutMs);
            var done = await Task.WhenAny(connectTask, timeoutTask).ConfigureAwait(false);
            if (done != connectTask)
                return false;

            try
            {
                await connectTask.ConfigureAwait(false);
                return client.Connected;
            }
            catch
            {
                return false;
            }
        }

        private static string BuildToolExamples()
        {
            return string.Join(Environment.NewLine, new[]
            {
                "1) 获取结构化快照",
                "UiSnapshot(lane=\"lineA\", windowTitleContains=\"上位机\", includeChildren=true, maxChildren=120)",
                "",
                "2) 基于 ref 激活窗口",
                "UiActByRef(snapshotId=\"snap-...\", refId=\"TARGET\", action=\"activate\", lane=\"lineA\")",
                "",
                "3) 基于 ref 单击控件",
                "UiActByRef(snapshotId=\"snap-...\", refId=\"C3\", action=\"click\", lane=\"lineA\")",
                "",
                "4) 基于 ref 写入文本",
                "UiActByRef(snapshotId=\"snap-...\", refId=\"C5\", action=\"set_text\", text=\"SN12345\", lane=\"lineA\")",
                "",
                "5) 高风险动作（需确认）",
                "UiActByRef(snapshotId=\"snap-...\", refId=\"TARGET\", action=\"close\", confirmed=true, lane=\"lineA\")",
                "",
                "6) 等待窗口出现",
                "UiWaitWindow(titleContains=\"报警\", timeoutMs=5000, pollMs=200, lane=\"lineA\")",
                "",
                "7) 基于稳定 selector 操作",
                "UiActBySelector(titleContains=\"上位机\", className=\"WindowsForms10.Window\", action=\"activate\", lane=\"lineA\")",
                "",
                "8) 查看监控缓存状态",
                "UiMonitorStatus(forceRefresh=false, lane=\"lineA\")"
            });
        }

        private async void BtnRefreshStatus_Click(object sender, RoutedEventArgs e)
        {
            await RefreshRuntimeStatusAsync();
            MainWindow.PostProgramInfo("[AgentControl] 已刷新智能体模块运行状态。", "info");
        }

        private void BtnRefreshTasks_Click(object sender, RoutedEventArgs e)
        {
            RefreshTaskRuntime();
            MainWindow.PostProgramInfo("[AgentControl] 已刷新任务控制台。", "info");
        }

        private void BtnPauseQueue_Click(object sender, RoutedEventArgs e)
        {
            if (!AgentAutomationService.Instance.PauseQueue())
                MainWindow.PostProgramInfo("[AgentControl] 队列已处于暂停状态。", "warn");
            RefreshTaskRuntime();
        }

        private void BtnResumeQueue_Click(object sender, RoutedEventArgs e)
        {
            if (!AgentAutomationService.Instance.ResumeQueue())
                MainWindow.PostProgramInfo("[AgentControl] 队列已处于运行状态。", "info");
            RefreshTaskRuntime();
        }

        private void BtnApproveTask_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_selectedTaskId))
            {
                MainWindow.PostProgramInfo("[AgentControl] 请先选择任务。", "warn");
                return;
            }

            if (!AgentAutomationService.Instance.ApproveTask(_selectedTaskId))
                MainWindow.PostProgramInfo("[AgentControl] 当前任务不可审批。", "warn");
            RefreshTaskRuntime();
        }

        private void BtnRejectTask_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_selectedTaskId))
            {
                MainWindow.PostProgramInfo("[AgentControl] 请先选择任务。", "warn");
                return;
            }

            if (!AgentAutomationService.Instance.RejectTask(_selectedTaskId))
                MainWindow.PostProgramInfo("[AgentControl] 当前任务不可拒绝。", "warn");
            RefreshTaskRuntime();
        }

        private void BtnCancelTask_Click(object sender, RoutedEventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_selectedTaskId))
            {
                MainWindow.PostProgramInfo("[AgentControl] 请先选择任务。", "warn");
                return;
            }

            if (!AgentAutomationService.Instance.CancelTask(_selectedTaskId))
                MainWindow.PostProgramInfo("[AgentControl] 当前任务不可终止。", "warn");
            RefreshTaskRuntime();
        }

        private void TaskList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            _selectedTaskId = (sender as ListView)?.SelectedItem is AgentRuntimeTaskDisplayItem item
                ? item.TaskId
                : string.Empty;
        }

        private async void BtnTestSnapshot_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var res = await AgentMcpBridgeClient.Instance.UiSnapshotAsync(
                    lane: "manual",
                    windowTitleContains: string.Empty,
                    includeChildren: false,
                    maxChildren: 40);

                _latestSnapshotId = res.Value<string>("snapshotId") ?? string.Empty;
                _latestTargetRef = "TARGET";

                LastTestOutput = BuildTestOutput("UiSnapshot", res);
                MainWindow.PostProgramInfo("[AgentControl] UiSnapshot 测试完成。", "info");
            }
            catch (Exception ex)
            {
                LastTestOutput = "UiSnapshot 测试异常：" + ex.Message;
                MainWindow.PostProgramInfo("[AgentControl] UiSnapshot 测试异常：" + ex.Message, "error");
            }
        }

        private async void BtnTestMonitorStatus_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var res = await AgentMcpBridgeClient.Instance.UiMonitorStatusAsync(forceRefresh: false, lane: "manual");
                LastTestOutput = BuildTestOutput("UiMonitorStatus", res);
                MainWindow.PostProgramInfo("[AgentControl] UiMonitorStatus 测试完成。", "info");
            }
            catch (Exception ex)
            {
                LastTestOutput = "UiMonitorStatus 测试异常：" + ex.Message;
                MainWindow.PostProgramInfo("[AgentControl] UiMonitorStatus 测试异常：" + ex.Message, "error");
            }
        }

        private async void BtnTestActivateTarget_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(_latestSnapshotId))
                {
                    var snapshot = await AgentMcpBridgeClient.Instance.UiSnapshotAsync(
                        lane: "manual",
                        windowTitleContains: string.Empty,
                        includeChildren: false,
                        maxChildren: 40);
                    _latestSnapshotId = snapshot.Value<string>("snapshotId") ?? string.Empty;
                }

                if (string.IsNullOrWhiteSpace(_latestSnapshotId))
                {
                    LastTestOutput = "测试激活失败：无法获取 snapshotId。";
                    MainWindow.PostProgramInfo("[AgentControl] 测试激活失败：无法获取 snapshotId。", "warn");
                    return;
                }

                var res = await AgentMcpBridgeClient.Instance.UiActByRefAsync(
                    snapshotId: _latestSnapshotId,
                    refId: _latestTargetRef,
                    action: "activate",
                    text: string.Empty,
                    confirmed: false,
                    lane: "manual",
                    idempotencyKey: "manual-activate-target");

                LastTestOutput = BuildTestOutput("UiActByRef(activate)", res);
                MainWindow.PostProgramInfo("[AgentControl] 测试激活 TARGET 完成。", "info");
            }
            catch (Exception ex)
            {
                LastTestOutput = "测试激活异常：" + ex.Message;
                MainWindow.PostProgramInfo("[AgentControl] 测试激活异常：" + ex.Message, "error");
            }
        }

        private async void BtnTestPolicyGuard_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(_latestSnapshotId))
                {
                    var snapshot = await AgentMcpBridgeClient.Instance.UiSnapshotAsync(
                        lane: "manual",
                        windowTitleContains: string.Empty,
                        includeChildren: false,
                        maxChildren: 40);
                    _latestSnapshotId = snapshot.Value<string>("snapshotId") ?? string.Empty;
                }

                if (string.IsNullOrWhiteSpace(_latestSnapshotId))
                {
                    LastTestOutput = "策略拦截测试失败：无法获取 snapshotId。";
                    MainWindow.PostProgramInfo("[AgentControl] 策略拦截测试失败：无法获取 snapshotId。", "warn");
                    return;
                }

                // 预期：因 confirmed=false 被拒绝，验证策略生效
                var res = await AgentMcpBridgeClient.Instance.UiActByRefAsync(
                    snapshotId: _latestSnapshotId,
                    refId: _latestTargetRef,
                    action: "close",
                    text: string.Empty,
                    confirmed: false,
                    lane: "manual",
                    idempotencyKey: string.Empty);

                LastTestOutput = BuildTestOutput("UiActByRef(close, confirmed=false)", res);
                MainWindow.PostProgramInfo("[AgentControl] 策略拦截测试完成。", "info");
            }
            catch (Exception ex)
            {
                LastTestOutput = "策略拦截测试异常：" + ex.Message;
                MainWindow.PostProgramInfo("[AgentControl] 策略拦截测试异常：" + ex.Message, "error");
            }
        }

        private void BtnOpenMcpLog_Click(object sender, RoutedEventArgs e)
        {
            OpenFolder(Path.Combine(@"D:\", "Data", "AiLog", "McpTools"), "MCP 工具日志");
        }

        private void BtnOpenVisionLog_Click(object sender, RoutedEventArgs e)
        {
            OpenFolder(Path.Combine(@"D:\", "Data", "AiLog", "VisionDeskTopLog"), "桌面视觉日志");
        }

        private static void OpenFolder(string path, string name)
        {
            try
            {
                Directory.CreateDirectory(path);
                Process.Start(new ProcessStartInfo("explorer.exe", path)
                {
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                MainWindow.PostProgramInfo($"[AgentControl] 打开{name}失败：{ex.Message}", "error");
            }
        }

        private static string BuildTestOutput(string title, JObject payload)
        {
            var header = $"[{DateTime.Now:HH:mm:ss}] {title}";
            if (payload == null)
            {
                return header + Environment.NewLine + "{}";
            }

            var type = payload.Value<string>("type") ?? string.Empty;
            if (string.Equals(type, "ui.snapshot", StringComparison.OrdinalIgnoreCase))
            {
                var sb = new StringBuilder();
                var ok = payload.Value<bool?>("ok") == true;
                var lane = payload.Value<string>("lane") ?? "default";
                var snapshotId = payload.Value<string>("snapshotId") ?? "(none)";
                var windowsCount = payload["windows"] is JArray windows ? windows.Count : 0;
                var childrenCount = payload["children"] is JArray children ? children.Count : 0;
                var targetTitle = payload["target"]?["title"]?.Value<string>() ?? "(none)";
                var targetHwnd = payload["target"]?["hwnd"]?.Value<long?>();
                var message = payload.Value<string>("message") ?? string.Empty;
                var tips = payload.Value<string>("tips") ?? string.Empty;

                sb.AppendLine(header);
                sb.AppendLine($"type: {type}, ok: {ok}, lane: {lane}");
                sb.AppendLine($"snapshotId: {snapshotId}");
                sb.AppendLine(targetHwnd.HasValue
                    ? $"target: {targetTitle} (hwnd={targetHwnd.Value})"
                    : $"target: {targetTitle}");
                sb.AppendLine($"windows: {windowsCount}, children: {childrenCount}");
                if (!string.IsNullOrWhiteSpace(message))
                    sb.AppendLine($"message: {message}");
                if (!string.IsNullOrWhiteSpace(tips))
                    sb.AppendLine($"tips: {tips}");

                return sb.ToString().TrimEnd();
            }

            if (string.Equals(type, "ui.monitor", StringComparison.OrdinalIgnoreCase))
            {
                var sb = new StringBuilder();
                var ok = payload.Value<bool?>("ok") == true;
                var lane = payload.Value<string>("lane") ?? "default";
                var version = payload.Value<int?>("monitorVersion") ?? 0;
                var count = payload.Value<int?>("windowCount") ?? 0;
                var hit = payload["cache"]?["hit"]?.Value<long?>() ?? 0;
                var miss = payload["cache"]?["miss"]?.Value<long?>() ?? 0;
                var lastRefresh = payload["cache"]?["lastRefreshUtc"]?.Value<string>() ?? string.Empty;

                sb.AppendLine(header);
                sb.AppendLine($"type: {type}, ok: {ok}, lane: {lane}");
                sb.AppendLine($"monitorVersion: {version}, windowCount: {count}");
                sb.AppendLine($"cache hit/miss: {hit}/{miss}");
                if (!string.IsNullOrWhiteSpace(lastRefresh))
                    sb.AppendLine($"lastRefreshUtc: {lastRefresh}");
                return sb.ToString().TrimEnd();
            }

            var json = payload.ToString(Formatting.Indented);
            const int maxOutputLength = 1800;
            if (json.Length > maxOutputLength)
            {
                json = json.Substring(0, maxOutputLength) + Environment.NewLine + "...(输出已截断)";
            }

            return header + Environment.NewLine + json;
        }

        private void RefreshTaskRuntime()
        {
            if (!IsModuleEnabled)
            {
                TaskRuntimeStatus = "模块已停用，任务控制不可用。";
                RuntimeTasks.Clear();
                return;
            }

            var snapshot = AgentAutomationService.Instance.GetRuntimeSnapshot();
            TaskRuntimeStatus =
                $"队列:{snapshot.QueueCount}  待审:{snapshot.PendingApprovalCount}  运行:{(string.IsNullOrWhiteSpace(snapshot.RunningTaskId) ? "-" : snapshot.RunningTaskId)}  状态:{(snapshot.IsPaused ? "已暂停" : "运行中")}";

            RuntimeTasks.Clear();
            foreach (var task in snapshot.Tasks)
            {
                RuntimeTasks.Add(new AgentRuntimeTaskDisplayItem
                {
                    TaskId = task.TaskId,
                    StatusText = task.Status.ToString(),
                    MachineCode = string.IsNullOrWhiteSpace(task.MachineCode) ? "-" : task.MachineCode,
                    ProgressText = $"{Math.Max(0, task.CompletedSteps)}/{Math.Max(0, task.TotalSteps)}",
                    Message = task.Message ?? string.Empty
                });
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        private void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }

    public sealed class AgentModuleItem
    {
        public string Step { get; set; }
        public string Scope { get; set; }
        public string Status { get; set; }
    }

    public sealed class AgentRuntimeTaskDisplayItem
    {
        public string TaskId { get; set; }
        public string StatusText { get; set; }
        public string MachineCode { get; set; }
        public string ProgressText { get; set; }
        public string Message { get; set; }
    }
}
