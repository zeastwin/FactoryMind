using System;
using System.Collections.Generic;

namespace EW_Assistant.Services
{
    internal static class UiCoarseRecognitionHintBuilder
    {
        public static string BuildExtraHint(string scope, string windowTitleContains)
        {
            var lines = new List<string>
            {
                "不要选择桌面、任务栏、输入法、Program Manager、WorkerW、Progman 等系统壳窗口，除非任务明确要求。",
                "优先选择 isVisible=true 且 isMinimized=false 的真实业务窗口。",
                "综合 title、processName、className、ocrPreview、窗口大小和位置判断，不要只依赖前台焦点。",
                "如果两个窗口都明显相关且无法唯一确定，返回 inspect_top2，不要强行只选一个。",
                "如果任务描述不足以安全判断，返回 need_human，不要硬猜。",
                "只能从 windows[].windowId 中选择，禁止编造不存在的窗口。"
            };

            var scopeKey = (scope ?? string.Empty).Trim();
            if (scopeKey.Equals("full_screen", StringComparison.OrdinalIgnoreCase))
            {
                lines.Add("当前观察偏向全屏粗识别。即使窗口没有焦点，只要明显可见且内容相关，仍可作为候选。");
            }
            else if (scopeKey.Equals("foreground_window", StringComparison.OrdinalIgnoreCase))
            {
                lines.Add("当前观察更偏前台窗口，但仍要先排除桌面壳窗口，不要因为前台是桌面就误选 Program Manager。");
            }
            else if (scopeKey.Equals("window_title", StringComparison.OrdinalIgnoreCase))
            {
                lines.Add("当前观察带有标题定向，应优先关注标题命中的业务窗口，但不要把桌面壳窗口当作有效命中。");
            }

            var titleFilter = (windowTitleContains ?? string.Empty).Trim();
            if (!string.IsNullOrWhiteSpace(titleFilter))
            {
                lines.Add($"如果存在标题包含“{titleFilter}”的业务窗口，应优先纳入候选；若命中的是桌面壳窗口则忽略该命中。");
            }
            else
            {
                lines.Add("如果标题线索不足，优先依赖 OCR 预览、窗口内容和相对位置判断。");
            }

            return string.Join(Environment.NewLine, lines);
        }
    }
}
