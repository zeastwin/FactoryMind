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
                "你现在做的是区域路由，不是直接执行动作。先判断为完成目标下一步最值得细看的对象。",
                "优先从 screen_json.targets[] 中选择，targetKind 只能是 desktop、taskbar 或 window，禁止编造不存在的对象。",
                "优先结合整屏截图判断真实可见内容，再用 screen_json 里的 targetId 约束输出。",
                "如果目标更可能从桌面图标或桌面入口进入，可优先选择 desktop。",
                "如果目标更可能从任务栏、开始入口或已固定应用进入，可优先选择 taskbar。",
                "如果目标窗口已经打开或某个业务窗口明显更相关，可选择对应 window。",
                "若一个区域只是暂时遮挡或当前没有焦点，但从截图看仍与目标强相关，仍可选为下一步细看对象。",
                "若可判断，应输出 inspect_target，并给出 targetKind 与 targetId。",
                "如果仍然无法安全判断，返回 need_human，不要硬猜。"
            };

            var scopeKey = (scope ?? string.Empty).Trim();
            if (scopeKey.Equals("full_screen", StringComparison.OrdinalIgnoreCase))
            {
                lines.Add("当前观察偏向全屏区域路由。desktop、taskbar 与普通业务窗口是并列候选，应综合屏幕布局统一判断。");
            }
            else if (scopeKey.Equals("foreground_window", StringComparison.OrdinalIgnoreCase))
            {
                lines.Add("当前观察更偏前台窗口；若截图里主要只有当前窗口内容，应优先考虑与当前窗口相关的 window 目标。");
            }
            else if (scopeKey.Equals("window_title", StringComparison.OrdinalIgnoreCase))
            {
                lines.Add("当前观察带有标题定向；如果标题过滤明确命中业务窗口，应优先考虑对应 window。");
            }

            var titleFilter = (windowTitleContains ?? string.Empty).Trim();
            if (!string.IsNullOrWhiteSpace(titleFilter))
            {
                lines.Add($"如果存在标题包含“{titleFilter}”的业务窗口，应优先考虑对应 window；若命中的是壳层对象则不要误判成业务窗口。");
            }
            else
            {
                lines.Add("如果标题线索不足，优先依赖截图中的真实布局、窗口内容和相对位置判断。");
            }

            return string.Join(Environment.NewLine, lines);
        }
    }
}
