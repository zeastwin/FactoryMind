// ConfigView.xaml.cs
using EW_Assistant.Services;
using EW_Assistant.Settings;
using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace EW_Assistant.Views
{
    public partial class ConfigView : UserControl
    {
        public AppConfig Config { get; private set; }

        public ConfigView()
        {
            InitializeComponent();
            Config = ConfigService.Load();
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
                    || string.IsNullOrWhiteSpace(Config.MachineCommandBaseUrl)
                    || string.IsNullOrWhiteSpace(Config.WorkHttpServerPrefix)
                    || string.IsNullOrWhiteSpace(Config.URL)
                    || string.IsNullOrWhiteSpace(Config.AutoKey)
                    || string.IsNullOrWhiteSpace(Config.User)
                    || string.IsNullOrWhiteSpace(Config.MachineCode)
                    || string.IsNullOrWhiteSpace(Config.ChatKey)
                    || string.IsNullOrWhiteSpace(Config.DocumentKey)
                    || string.IsNullOrWhiteSpace(Config.ReportKey)
                    || string.IsNullOrWhiteSpace(Config.EarlyWarningKey)
                    || (Config.EnablePerformanceMonitor && string.IsNullOrWhiteSpace(Config.PerformanceKey)))
                {
                    MainWindow.PostProgramInfo(
                               $"内容不能为空。", "warn");
                    return;
                }

                if (!ConfigService.TryNormalizeHttpAddress(Config.MachineCommandBaseUrl, ensureTrailingSlash: false, out var normalizedMachineCommandBaseUrl))
                {
                    MainWindow.PostProgramInfo("机台命令网关地址格式无效，请输入类似 http://127.0.0.1:8081 的地址。", "warn");
                    return;
                }

                if (!ConfigService.TryNormalizeHttpAddress(Config.WorkHttpServerPrefix, ensureTrailingSlash: true, out var normalizedWorkHttpServerPrefix))
                {
                    MainWindow.PostProgramInfo("本地 HTTP 监听地址格式无效，请输入类似 http://127.0.0.1:8091/ 的地址。", "warn");
                    return;
                }

                Config.MachineCommandBaseUrl = normalizedMachineCommandBaseUrl;
                Config.WorkHttpServerPrefix = normalizedWorkHttpServerPrefix;

                if (Config.DiskUsageThresholdPercent <= 0f || Config.DiskUsageThresholdPercent > 100f)
                {
                    MainWindow.PostProgramInfo("磁盘报警阈值需在 1-100 之间。", "warn");
                    return;
                }

                ConfigService.Save(Config);
                MainWindow.PostProgramInfo(
               $"配置已保存：{ConfigService.FilePath}。IP/端口相关修改请重启程序后生效。", "ok");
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
                // 从磁盘重新加载配置
                var fresh = ConfigService.Load();

                if (this.Config != null)
                {
                    this.Config.CopyFrom(fresh);
                }
                else
                {
                    this.Config = fresh;
                    this.DataContext = this.Config;
                }

                // 走信息流
                MainWindow.PostProgramInfo(
                    $"已从磁盘重新读取配置：{ConfigService.FilePath}", "info");
            }
            catch (Exception ex)
            {
                MainWindow.PostProgramInfo("重新读取失败：" + ex.Message, "error");
            }
        }

        private void BtnOpenLog_Click(object sender, RoutedEventArgs e)
        {
            var logRoot = AgentControlPaths.AiLogRoot;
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
