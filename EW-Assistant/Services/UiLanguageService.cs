using EW_Assistant.Settings;
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;

namespace EW_Assistant.Services
{
    public static class UiLanguageService
    {
        public const string Chinese = "zh-CN";
        public const string English = "en-US";

        private static readonly DependencyProperty StaticTextAppliedProperty =
            DependencyProperty.RegisterAttached(
                "StaticTextApplied",
                typeof(bool),
                typeof(UiLanguageService),
                new PropertyMetadata(false));

        private static readonly Dictionary<string, string> EnglishText = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["当前模块"] = "Current Module",
            ["AI运行信息"] = "AI Activity",
            ["复制选中"] = "Copy Selected",
            ["复制全部"] = "Copy All",
            ["清空"] = "Clear",

            ["总览"] = "Dashboard",
            ["AI助手"] = "AI Assistant",
            ["AI文档"] = "AI Docs",
            ["产能看板"] = "Production Board",
            ["报警看板"] = "Alarm Board",
            ["状态分析"] = "State Analysis",
            ["异常诊断"] = "Exception Diagnosis",
            ["性能监控"] = "Performance Monitor",
            ["报表中心"] = "Reports",
            ["预警中心"] = "Warning Center",
            ["机台控制"] = "Machine Control",
            ["智能体控制"] = "Agent Control",
            ["库存管理"] = "Inventory",
            ["设置"] = "Settings",

            ["程序设置"] = "Program Settings",
            ["打开日志文件夹"] = "Open Logs",
            ["重新读取"] = "Reload",
            ["保存"] = "Save",
            ["设置保护："] = "Settings Lock:",
            ["锁定"] = "Lock",
            ["解锁密码："] = "Password:",
            ["解锁编辑"] = "Unlock",
            ["密码保护："] = "Password Lock:",
            ["启用设置页密码保护"] = "Enable settings password lock",
            ["新密码："] = "New Password:",
            ["确认密码："] = "Confirm:",
            ["界面语言："] = "UI Language:",
            ["切换为英文版"] = "Switch to English",
            ["切换为中文版"] = "Switch to Chinese",
            ["产能 CSV 路径："] = "Production CSV Path:",
            ["报警 CSV 路径："] = "Alarm CSV Path:",
            ["IO 映射 Excel："] = "IO Map Excel:",
            ["MCP Server 地址："] = "MCP Server:",
            ["机台命令网关："] = "Machine Gateway:",
            ["本地 HTTP 监听："] = "Local HTTP:",
            ["API URL："] = "API URL:",
            ["Auto API Key："] = "Auto API Key:",
            ["Chat API Key："] = "Chat API Key:",
            ["Document API Key："] = "Document API Key:",
            ["智能体 Dify Key："] = "Agent Dify Key:",
            ["分析类 Dify Key："] = "Analysis Dify Key:",
            ["预警 Key："] = "Warning Key:",
            ["性能监控 Key："] = "Performance Key:",
            ["性能监控开关："] = "Performance Monitor:",
            ["清除报警影子模式："] = "Alarm Clear Shadow Mode:",
            ["磁盘报警阈值(%)："] = "Disk Threshold (%):",
            ["报警文件层级模式："] = "Alarm Folder Mode:",
            ["OK/NG 分表模式："] = "OK/NG Split Tables:",
            ["机台编码："] = "Machine Code:",
            ["User："] = "User:",
            ["顶部标题栏："] = "Title Bar:",
            ["智能体控制模块："] = "Agent Control Module:",
            ["AUTO Windows 推送："] = "AUTO Windows Toast:",
            ["状态记录路径："] = "State Log Path:",

            ["启用后，修改配置前需要先输入密码解锁；密码仅保存哈希值，不保存明文。"] = "When enabled, settings must be unlocked before editing. Only the password hash is stored.",
            ["关闭后保存会移除编辑保护；已启用时，留空新密码表示保持当前密码不变。"] = "Saving while disabled removes edit protection. Leave the new password blank to keep the current password.",
            ["当前已启用密码保护，设置页已解锁。"] = "Password protection is enabled. Settings are unlocked.",
            ["当前已启用密码保护，设置页已锁定。"] = "Password protection is enabled. Settings are locked.",
            ["当前未启用密码保护，本次保存后生效。"] = "Password protection is off. It will take effect after saving.",
            ["当前未启用密码保护，可直接编辑配置。"] = "Password protection is off. Settings can be edited directly.",
            ["当前界面语言：中文。点击按钮切换为英文版，保存并重启程序后生效。"] = "Current UI language: Chinese. Click the button to switch to English, then save and restart.",
            ["当前界面语言：英文。点击按钮切换回中文版，保存并重启程序后生效。"] = "Current UI language: English. Click the button to switch back to Chinese, then save and restart.",
            ["只切换界面展示文案；业务字段、日志、Dify 输入输出和内部中文路由不做强制翻译。"] = "Only display labels are switched. Business fields, logs, Dify I/O, and internal Chinese routes are not forced into translation.",
            ["机台控制与 MCP 机台命令统一使用该地址，例如 http://127.0.0.1:8081。"] = "Machine Control and MCP machine commands use this address, for example http://127.0.0.1:8081.",
            ["WorkHttpServer 监听地址，建议保留尾部 /，保存后重启程序生效。"] = "WorkHttpServer listener address. Keep the trailing /. Restart after saving.",
            ["本地路由分别使用 Brain Key 和 Executor Key。"] = "Local routing uses Brain Key and Executor Key separately.",
            ["状态分析模块使用 MachineState Key；为空时仍可生成本地统计，但不会生成 AI 分析。"] = "State Analysis uses MachineState Key. If empty, local stats still work but AI analysis is skipped.",
            ["开启后仅记录 ClearMachineAlarms 调用，不向机台下发真实清除报警命令。"] = "When enabled, ClearMachineAlarms is logged only and no real alarm-clear command is sent.",
            ["关闭后会隐藏左侧“智能体控制”入口，并停止本地 UI 自动化与粗识别图像联调入口。"] = "When disabled, the Agent Control entry is hidden and local UI automation/runtime entry points are stopped.",
            ["AUTO 触发后通过 Windows 通知提醒，点击可直接打开应用并切到异常诊断页面。"] = "After AUTO triggers, Windows toast opens the app directly on Exception Diagnosis.",
            ["报表生成时按日期读取 yyyy-MM-dd-状态记录表.csv，并纳入运行/空闲/LINEDOWN 分析。"] = "Reports read yyyy-MM-dd-状态记录表.csv by date and include running/idle/LINEDOWN analysis.",

            ["最小化"] = "Minimize",
            ["最大化/还原"] = "Maximize/Restore",
            ["智能体控制"] = "Agent Control",
            ["模块："] = "Module:",
            ["刷新状态"] = "Refresh Status",
            ["最新路由"] = "Latest Route",
            ["最新执行"] = "Latest Execution",

            ["AI 助手"] = "AI Assistant",
            ["生成中"] = "Generating",
            ["进度"] = "Progress",
            ["正在执行："] = "Running:",
            ["当日产能报表"] = "Daily Production Report",
            ["产能周报"] = "Weekly Production Report",
            ["当日报警报表"] = "Daily Alarm Report",
            ["报警周报"] = "Weekly Alarm Report",
            ["低良率扫描"] = "Low Yield Scan",
            ["移除"] = "Remove",
            ["上传图片"] = "Upload Image",
            ["发送"] = "Send",
            ["停止"] = "Stop",

            ["当前文档"] = "Current Document",
            ["选择文件"] = "Choose File",
            ["生成思维导图"] = "Generate Mind Map",
            ["生成 Checklist"] = "Generate Checklist",
            ["导出"] = "Export",
            ["拖入 .docx / .pdf 文档即可在此查看思维导图"] = "Drop a .docx / .pdf document here to view the mind map",
            ["选择文件后，请点击上方按钮生成 Mindmap 或 Checklist"] = "Choose a file, then use the buttons above to generate a Mindmap or Checklist",
            ["全部展开"] = "Expand All",
            ["全部折叠"] = "Collapse All",
            ["状态"] = "Status",
            ["备注"] = "Notes",
            ["暂未生成 Checklist"] = "No Checklist Generated",
            ["请选择文件并点击“生成 Checklist”"] = "Choose a file and click Generate Checklist",

            ["报警看板"] = "Alarm Board",
            ["◀ 前一天"] = "< Previous Day",
            ["今天"] = "Today",
            ["后一天 ▶"] = "Next Day >",
            ["刷新"] = "Refresh",
            ["打开报警CSV"] = "Open Alarm CSV",
            ["当日报警条数"] = "Daily Alarm Count",
            ["单位：条"] = "Unit: count",
            ["当日报警总时长"] = "Daily Alarm Duration",
            ["单位：秒 / 分钟自动换算"] = "Unit: seconds / minutes auto converted",
            ["平均单次时长"] = "Average Duration",
            ["单位：秒"] = "Unit: seconds",
            ["最近 7 天报警次数"] = "Alarm Count in Last 7 Days",
            ["报警时长占比"] = "Alarm Duration Share",
            ["24 小时报警次数"] = "24-Hour Alarm Count",
            ["报警类别 TOP"] = "Top Alarm Categories",
            ["最长连续报警窗口（当天）"] = "Longest Continuous Alarm Window (Day)",
            ["时间段："] = "Time Range:",
            ["持续时长："] = "Duration:",
            ["合计报警时长："] = "Total Alarm Duration:",
            ["明细 · 未选择"] = "Details - Not Selected",
            ["时间"] = "Time",
            ["代码"] = "Code",
            ["类别"] = "Category",
            ["时长"] = "Duration",
            ["内容"] = "Content",
            ["在上面的『报警类别 TOP』中点击一个类别条，查看该类别的原始记录"] = "Click a category bar in Top Alarm Categories above to view its raw records",

            ["最近一周产能趋势"] = "Production Trend in Last Week",
            ["统计：PASS+FAIL"] = "Stats: PASS+FAIL",
            ["今日良率"] = "Today's Yield",
            ["今日报警类型 TOP5"] = "Today's Top 5 Alarm Types",
            ["今日 24 小时产能分布"] = "Today's 24-Hour Production",
            ["今日 24 小时报警次数"] = "Today's 24-Hour Alarm Count",
            ["统计：按小时计数"] = "Stats: hourly count",
            ["最近一周报警次数"] = "Alarm Count in Last Week",
            ["统计：按天计数"] = "Stats: daily count",
            ["今日报警时长占比"] = "Today's Alarm Duration Share",

            ["预警中心"] = "Warning Center",
            ["待处理"] = "Pending",
            ["已处理"] = "Processed",
            ["已关闭"] = "Closed",
            ["标记已处理"] = "Mark Processed",
            ["时间："] = "Time:",
            ["指标："] = "Metric:",
            ["状态："] = "Status:",
            ["AI 分析"] = "AI Analysis",

            ["机台控制"] = "Machine Control",
            ["启动"] = "Start",
            ["暂停"] = "Pause",
            ["复位"] = "Reset",
            ["清除报警"] = "Clear Alarms",
            ["一键标定"] = "One-Click Calibration",
            ["一键点检"] = "One-Click Inspection",

            ["节点记录"] = "Node Records",
            ["MCP记录"] = "MCP Records",
            ["最近记录"] = "Recent Records",
            ["已归类"] = "Classified",
            ["CSV记录详情"] = "CSV Record Details",
            ["现象"] = "Symptom",
            ["人工对策"] = "Manual Countermeasure",
            ["报警内容"] = "Alarm Content",
            ["触发时间"] = "Trigger Time",
            ["AI回答"] = "AI Response",
            ["MCP调用"] = "MCP Calls",
            ["备选列表"] = "Candidate List",
            ["加入备选"] = "Add Candidate",
            ["更新选中"] = "Update Selected",
            ["删除选中"] = "Delete Selected",
            ["还没有备选项。可以先在左侧填写现象与人工对策，再加入备选。"] = "No candidates yet. Fill in Symptom and Manual Countermeasure on the left, then add one.",
            ["现象: "] = "Symptom: ",
            ["对策: "] = "Countermeasure: ",
            ["正在加载备选项..."] = "Loading candidates...",
            ["来源文件"] = "Source File",

            ["性能监控"] = "Performance Monitor",
            ["规则事件"] = "Rule Events",
            ["AI 分析历史"] = "AI Analysis History",
            ["进程"] = "Process",
            ["CPU"] = "CPU",
            ["内存"] = "Memory",
            ["磁盘"] = "Disk",
            ["使用率"] = "Usage",

            ["报表类型"] = "Report Type",
            ["报表列表"] = "Report List",
            ["打开所在文件夹"] = "Open Folder",
            ["重新生成"] = "Regenerate",
            ["导出报表"] = "Export Report",
            ["摘要预览"] = "Summary Preview",
            ["当前页仅展示简版信息，完整图文报表请双击左侧列表项打开。"] = "This page shows a short preview only. Double-click an item on the left for the full report.",
            ["双击查看完整内容"] = "Double-click to View Full Content",
            ["概览图表"] = "Overview Chart",
            ["使用主图快速查看当前报表的核心趋势。"] = "Use the main chart to quickly inspect key trends.",
            ["摘要速览"] = "Summary Highlights",
            ["提炼 AI 分析正文中的核心结论，完整版本请在详情窗查看。"] = "Key conclusions extracted from the AI analysis. Open details for the full version.",
            ["未选择报表"] = "No Report Selected",
            ["双击当前摘要可查看完整图文内容、AI 正文和明细表。"] = "Double-click the summary to view full content, AI analysis, and detail tables.",
            ["报表详情"] = "Report Details",
            ["关键指标"] = "Key Metrics",
            ["AI 分析正文"] = "AI Analysis Text",
            ["注意事项"] = "Notes",
            ["图表详情"] = "Chart Details",
            ["摘要说明"] = "Summary",
            ["关键数据"] = "Key Data",
            ["明细信息"] = "Details",

            ["库存管理"] = "Inventory",
            ["新增"] = "Add",
            ["备件列表"] = "Spare Parts",
            ["名称"] = "Name",
            ["单位"] = "Unit",
            ["库位"] = "Location",
            ["规格"] = "Spec",
            ["规格/型号"] = "Spec/Model",
            ["库存"] = "Stock",
            ["安全库存"] = "Safety Stock",
            ["历史进出库记录"] = "Stock History",
            ["备件"] = "Part",
            ["类型"] = "Type",
            ["变更"] = "Change",
            ["变更后"] = "After",
            ["原因"] = "Reason",
            ["备件信息"] = "Part Info",
            ["计量单位"] = "Unit",
            ["当前库存"] = "Current Stock",
            ["编辑"] = "Edit",
            ["删除"] = "Delete",
            ["入库"] = "Inbound",
            ["出库"] = "Outbound",
            ["调整库存"] = "Adjust Stock",
            ["编辑备件"] = "Edit Part",
            ["新增备件"] = "Add Part",
            ["数量"] = "Quantity",
            ["调整后库存"] = "Adjusted Stock",
            ["取消"] = "Cancel",
            ["确定"] = "OK",
            ["套"] = "set",
            ["箱"] = "box",
            ["卷"] = "roll",
            ["袋"] = "bag",
            ["米"] = "m",
            ["公斤"] = "kg",

            ["选择 CSV"] = "Choose CSV",
            ["生成分析"] = "Generate Analysis",
            ["重新 AI 分析"] = "Reanalyze AI",
            ["打开目录"] = "Open Folder",
            ["状态占比"] = "State Share",
            ["小时状态趋势"] = "Hourly State Trend",
            ["Top 异常/停机"] = "Top Exceptions/Downtime",
            ["Top 影响机台停机结构"] = "Top Machine Downtime Structure",
            ["小时明细"] = "Hourly Details",
            ["小时"] = "Hour",
            ["运行"] = "Running",
            ["待机"] = "Idle",
            ["异常"] = "Exception",
            ["计划"] = "Planned",
            ["维护"] = "Maintenance",
            ["总时长"] = "Total Duration",
            ["正在生成状态分析"] = "Generating State Analysis",
            ["读取 CSV"] = "Read CSV",
            ["清洗聚合"] = "Clean and Aggregate",
            ["生成图表"] = "Generate Charts"
        };

        public static string Normalize(string language)
        {
            var raw = (language ?? string.Empty).Trim();
            if (raw.Equals(English, StringComparison.OrdinalIgnoreCase) ||
                raw.Equals("en", StringComparison.OrdinalIgnoreCase) ||
                raw.Equals("english", StringComparison.OrdinalIgnoreCase))
            {
                return English;
            }

            return Chinese;
        }

        public static bool IsEnglish(string language)
        {
            return string.Equals(Normalize(language), English, StringComparison.Ordinal);
        }

        public static bool IsEnglish(AppConfig cfg)
        {
            return IsEnglish(cfg?.UiLanguage);
        }

        public static string Text(string chineseText, AppConfig cfg)
        {
            if (!IsEnglish(cfg))
                return chineseText ?? string.Empty;

            return TranslateToEnglish(chineseText);
        }

        public static string TranslateToEnglish(string chineseText)
        {
            if (chineseText == null)
                return string.Empty;

            return EnglishText.TryGetValue(chineseText, out var translated)
                ? translated
                : chineseText;
        }

        public static void ApplyStaticText(DependencyObject root, AppConfig cfg)
        {
            if (!IsEnglish(cfg) || root == null)
                return;

            if ((bool)root.GetValue(StaticTextAppliedProperty))
                return;

            root.SetValue(StaticTextAppliedProperty, true);
            var visited = new HashSet<DependencyObject>();
            ApplyStaticTextCore(root, visited);
        }

        private static void ApplyStaticTextCore(DependencyObject current, HashSet<DependencyObject> visited)
        {
            if (current == null || !visited.Add(current))
                return;

            ApplyElementText(current);

            try
            {
                foreach (var child in LogicalTreeHelper.GetChildren(current))
                {
                    if (child is DependencyObject childObject)
                        ApplyStaticTextCore(childObject, visited);
                }
            }
            catch
            {
                // 仅做显示文案适配，遍历失败时跳过该分支，避免影响页面运行。
            }
        }

        private static void ApplyElementText(DependencyObject element)
        {
            if (element is TextBlock textBlock &&
                BindingOperations.GetBindingExpression(textBlock, TextBlock.TextProperty) == null)
            {
                textBlock.Text = TranslateToEnglish(textBlock.Text);
            }

            if (element is HeaderedContentControl headeredContent &&
                headeredContent.Header is string headerText &&
                BindingOperations.GetBindingExpression(headeredContent, HeaderedContentControl.HeaderProperty) == null)
            {
                headeredContent.Header = TranslateToEnglish(headerText);
            }

            if (element is HeaderedItemsControl headeredItems &&
                headeredItems.Header is string itemsHeaderText &&
                BindingOperations.GetBindingExpression(headeredItems, HeaderedItemsControl.HeaderProperty) == null)
            {
                headeredItems.Header = TranslateToEnglish(itemsHeaderText);
            }

            if (element is ContentControl contentControl &&
                contentControl.Content is string contentText &&
                BindingOperations.GetBindingExpression(contentControl, ContentControl.ContentProperty) == null)
            {
                contentControl.Content = TranslateToEnglish(contentText);
            }

            if (element is FrameworkElement frameworkElement &&
                frameworkElement.ToolTip is string toolTipText &&
                BindingOperations.GetBindingExpression(frameworkElement, FrameworkElement.ToolTipProperty) == null)
            {
                frameworkElement.ToolTip = TranslateToEnglish(toolTipText);
            }

            if (element is Window window &&
                BindingOperations.GetBindingExpression(window, Window.TitleProperty) == null)
            {
                window.Title = TranslateToEnglish(window.Title);
            }

            if (element is DataGrid dataGrid)
            {
                foreach (var column in dataGrid.Columns)
                {
                    if (column?.Header is string columnHeader)
                        column.Header = TranslateToEnglish(columnHeader);
                }
            }

            if (element is Run run)
            {
                run.Text = TranslateToEnglish(run.Text);
            }
        }
    }
}
