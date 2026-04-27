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
            sb.AppendLine("字段口径：所有 *Seconds 字段单位均为秒，Rate 字段为 0~1 的小数比例；展示时可换算为小时或百分比，但必须保证换算前后一致。");
            sb.AppendLine("停机口径：DowntimeSeconds 表示异常/停机、计划停机、日常维护等非运行时长合计；AbnormalSeconds 仅表示非计划异常/停机；PlannedDowntimeSeconds 仅表示计划停机。");
            sb.AppendLine("TopErrors 可能同时包含计划停机与非计划异常。分析时请先说明全部非运行/停机贡献，再单独说明非计划异常风险；不要把计划停机归因于安全、运动、气缸等故障类型。");
            sb.AppendLine("TopEntities、TopStations、TopLines 的 DowntimeSeconds 是全部停机贡献；若判断故障排查优先级，应优先参考 AbnormalSeconds 和异常次数，而不是只看计划停机时长。");
            sb.AppendLine("只能引用 JSON 已给出的累计时长和次数；不要写“单次最长”“平均时长”等 JSON 中没有的指标。若需要描述高频小停，请同时确认次数较高且累计时长/单次平均推断合理。");
            sb.AppendLine("改善建议需结合异常类型给出针对性方向：Safety Error 可建议排查安全回路、门禁/光栅/急停链路和传感器误报；Motion Error 可建议排查机械卡滞、导轨/电机/限位；Cylinder/Pneumatic 类异常可建议排查气路、气压、阀岛、气缸和磁性开关；Plan downtime 可建议复核维护窗口、排程节奏、换型/物料等待和计划停机合理性。仅在 JSON 中存在相关异常或计划停机数据时引用这些方向。");
            if (data != null && data.StartTime.HasValue && data.EndTime.HasValue)
            {
                sb.AppendLine(string.Format("分析时间范围：{0:yyyy-MM-dd HH:mm} ~ {1:yyyy-MM-dd HH:mm}。", data.StartTime.Value, data.EndTime.Value));
            }
            sb.AppendLine();
            sb.AppendLine("请只输出 Markdown，包含以下章节：");
            sb.AppendLine("1) ## 总体判断：概括运行率、待机率、异常停机率、计划停机占比和整体风险。");
            sb.AppendLine("2) ## 异常与停机贡献：结合 TopErrors 与状态占比，分别说明全部停机贡献和非计划异常贡献，明确主要异常类型。");
            sb.AppendLine("3) ## 重点机台/工站/产线：结合 TopEntities、TopStations、TopLines，区分总停机影响与异常停机风险，指出优先排查对象。");
            sb.AppendLine("4) ## 改进建议：给出 3-5 条可执行建议，明确关注对象、动作和验证指标。");
            sb.AppendLine("5) ## 数据注意事项：引用 warnings；若无明显问题写“无”。");
            sb.AppendLine();
            sb.AppendLine("写作要求：中文商务语气；结论必须来自 JSON；不要编造设备、时间或异常；不要输出代码块。");
            sb.AppendLine("质量校验：输出前自查百分比、秒/分钟/小时换算、分类归因是否一致；若 TopErrors 中计划停机贡献最大，应写清“全部停机贡献最大”，并另行指出非计划异常的主要风险。");
            return sb.ToString();
        }
    }

    public class MachineStatePromptPayload
    {
        public string Task { get; set; }
        public string DataJson { get; set; }
    }
}
