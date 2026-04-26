using System;
using System.Linq;
using System.Text;
using EW_Assistant.Domain.MachineStates;

namespace EW_Assistant.Services.MachineStates
{
    /// <summary>
    /// 生成本地保存的机台状态分析 Markdown。
    /// </summary>
    public static class MachineStateMarkdownFormatter
    {
        public static string Render(MachineStateAnalysisData data, string analysisMarkdown)
        {
            var sb = new StringBuilder();
            sb.AppendLine("# 机台状态分析");
            sb.AppendLine();
            sb.AppendLine("- 文件：" + (data == null ? string.Empty : data.SourceFileName));
            sb.AppendLine("- 时间范围：" + FormatRange(data));
            sb.AppendLine("- 设备数：" + (data == null ? 0 : data.DeviceCount));
            sb.AppendLine("- 行数：" + (data == null ? 0 : data.RowCount) + "，有效片段：" + (data == null ? 0 : data.ParsedRowCount));
            sb.AppendLine();
            sb.AppendLine("## 概览指标");
            sb.AppendLine();
            sb.AppendLine("| 指标 | 数值 |");
            sb.AppendLine("| --- | ---: |");
            sb.AppendLine("| 总观测时长 | " + FormatDuration(data == null ? 0d : data.TotalObservedSeconds) + " |");
            sb.AppendLine("| 运行率 | " + FormatPercent(data == null ? 0d : data.RunningRate) + " |");
            sb.AppendLine("| 待机/空闲率 | " + FormatPercent(data == null ? 0d : data.IdleRate) + " |");
            sb.AppendLine("| 异常停机率 | " + FormatPercent(data == null ? 0d : data.AbnormalRate) + " |");
            sb.AppendLine("| 计划停机占比 | " + FormatPercent(data == null ? 0d : data.PlannedDowntimeRate) + " |");
            sb.AppendLine("| 日常维护占比 | " + FormatPercent(data == null ? 0d : data.MaintenanceRate) + " |");
            sb.AppendLine();

            sb.AppendLine("## Top 异常/停机");
            sb.AppendLine();
            sb.AppendLine("| 类型 | 次数 | 时长 | 占比 |");
            sb.AppendLine("| --- | ---: | ---: | ---: |");
            if (data != null && data.TopErrors != null && data.TopErrors.Count > 0)
            {
                foreach (var item in data.TopErrors.Take(10))
                {
                    sb.AppendLine("| " + Escape(item.ErrorMessage) + " | " + item.Count + " | " + FormatDuration(item.DurationSeconds) + " | " + FormatPercent(item.Rate) + " |");
                }
            }
            else
            {
                sb.AppendLine("| 无 | 0 | 0 分钟 | 0.0% |");
            }
            sb.AppendLine();

            sb.AppendLine("## AI 分析正文");
            sb.AppendLine();
            sb.AppendLine(string.IsNullOrWhiteSpace(analysisMarkdown) ? "未生成 AI 分析。" : analysisMarkdown.Trim());
            sb.AppendLine();

            if (data != null && data.Warnings != null && data.Warnings.Count > 0)
            {
                sb.AppendLine("## 数据注意事项");
                sb.AppendLine();
                foreach (var warning in data.Warnings.Take(20))
                {
                    sb.AppendLine("- " + warning);
                }
                sb.AppendLine();
            }

            return sb.ToString().TrimEnd() + Environment.NewLine;
        }

        internal static string FormatRange(MachineStateAnalysisData data)
        {
            if (data != null && data.StartTime.HasValue && data.EndTime.HasValue && data.StartTime.Value.Year > 1900)
            {
                return string.Format("{0:yyyy-MM-dd HH:mm} ~ {1:yyyy-MM-dd HH:mm}", data.StartTime.Value, data.EndTime.Value);
            }

            return "未识别时间范围";
        }

        internal static string FormatDuration(double seconds)
        {
            if (seconds <= 0d)
            {
                return "0 分钟";
            }

            var minutes = seconds / 60d;
            if (minutes < 60d)
            {
                return minutes.ToString("F1") + " 分钟";
            }

            return (minutes / 60d).ToString("F1") + " 小时";
        }

        internal static string FormatPercent(double value)
        {
            return (value * 100d).ToString("F1") + "%";
        }

        private static string Escape(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return "无";
            }

            return text.Replace("|", "\\|").Replace("\r", " ").Replace("\n", " ");
        }
    }
}
