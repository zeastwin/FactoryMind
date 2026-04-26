using System.Text;
using EW_Assistant.Domain.MachineStates;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace EW_Assistant.Services.MachineStates
{
    /// <summary>
    /// 构造机台状态分析 Workflow 的任务说明与结构化数据，最终通过 REPORT_TASK / REPORT_DATA_JSON 传入 Dify。
    /// </summary>
    public static class MachineStatePromptBuilder
    {
        public static MachineStatePromptPayload BuildPayload(MachineStateAnalysisData data)
        {
            var task = BuildTaskText(data).Trim();
            var workflowData = JObject.FromObject(data ?? new MachineStateAnalysisData());
            workflowData.Remove("SourceFilePath");
            var json = workflowData.ToString(Formatting.None);
            return new MachineStatePromptPayload
            {
                Task = task,
                DataJson = json
            };
        }

        private static string BuildTaskText(MachineStateAnalysisData data)
        {
            var sb = new StringBuilder();
            sb.AppendLine("你是一名工厂设备状态分析师，请基于本地程序整理后的 MACHINESTATE 结构化数据，撰写机台状态分析。");
            sb.AppendLine("本地程序已经完成 CSV 清洗、状态时长汇总、跨小时拆分、Top 异常和 Top 影响机台/工站统计；你只负责输出 AI 分析正文，不要复写原始 JSON。");
            sb.AppendLine("状态语义暂按当前项目约定：1=运行，2=待机/空闲，4=日常维护，5=异常/停机；Plan downtime 已单独归为计划停机。");
            if (data != null && data.StartTime.HasValue && data.EndTime.HasValue)
            {
                sb.AppendLine(string.Format("分析时间范围：{0:yyyy-MM-dd HH:mm} ~ {1:yyyy-MM-dd HH:mm}。", data.StartTime.Value, data.EndTime.Value));
            }
            sb.AppendLine();
            sb.AppendLine("请只输出 Markdown，包含以下章节：");
            sb.AppendLine("1) ## 总体判断：概括运行率、待机率、异常停机率、计划停机占比和整体风险。");
            sb.AppendLine("2) ## 异常与停机贡献：结合 TopErrors 与状态占比，指出主要异常类型和停机贡献。");
            sb.AppendLine("3) ## 重点机台/工站：结合 TopEntities、TopStations、TopLines，指出优先排查对象。");
            sb.AppendLine("4) ## 改进建议：给出 3-5 条可执行建议，明确关注对象、动作和验证指标。");
            sb.AppendLine("5) ## 数据注意事项：引用 warnings；若无明显问题写“无”。");
            sb.AppendLine();
            sb.AppendLine("写作要求：中文商务语气；结论必须来自 JSON；不要编造设备、时间或异常；不要输出代码块。");
            return sb.ToString();
        }
    }

    public class MachineStatePromptPayload
    {
        public string Task { get; set; }
        public string DataJson { get; set; }
    }
}
