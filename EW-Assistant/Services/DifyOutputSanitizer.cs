using System;
using System.Text.RegularExpressions;

namespace EW_Assistant.Services
{
    /// <summary>
    /// Dify 返回文本的客户端兜底清洗，避免模型推理块进入 UI、日志摘要或 JSON 解析。
    /// </summary>
    internal static class DifyOutputSanitizer
    {
        private static readonly string[] ReasoningTags = { "think", "thinking", "reasoning" };

        public static string Clean(string text)
        {
            return StripReasoningBlocks(text).Trim();
        }

        public static string StripReasoningBlocks(string text)
        {
            if (string.IsNullOrEmpty(text))
                return text ?? string.Empty;

            var cleaned = text;
            foreach (var tag in ReasoningTags)
            {
                cleaned = Regex.Replace(
                    cleaned,
                    "<\\s*" + tag + "\\b[^>]*>.*?</\\s*" + tag + "\\s*>",
                    string.Empty,
                    RegexOptions.IgnoreCase | RegexOptions.Singleline);
            }

            cleaned = StripUnclosedReasoningBlocks(cleaned);
            return Regex.Replace(
                cleaned,
                "</\\s*(think|thinking|reasoning)\\s*>",
                string.Empty,
                RegexOptions.IgnoreCase | RegexOptions.Singleline);
        }

        private static string StripUnclosedReasoningBlocks(string text)
        {
            if (string.IsNullOrEmpty(text))
                return text ?? string.Empty;

            var cleaned = text;
            while (true)
            {
                var match = Regex.Match(
                    cleaned,
                    "<\\s*(think|thinking|reasoning)\\b[^>]*>",
                    RegexOptions.IgnoreCase | RegexOptions.Singleline);
                if (!match.Success)
                    return cleaned;

                var resumeIndex = FindResumeIndex(cleaned, match.Index + match.Length);
                cleaned = resumeIndex >= 0
                    ? cleaned.Substring(0, match.Index) + cleaned.Substring(resumeIndex)
                    : cleaned.Substring(0, match.Index);
            }
        }

        private static int FindResumeIndex(string text, int startIndex)
        {
            if (string.IsNullOrEmpty(text) || startIndex >= text.Length)
                return -1;

            var tail = text.Substring(startIndex);
            var markdownHeading = Regex.Match(tail, @"(^|[\r\n]+)[ \t]*(?=#{1,6}[ \t]+)");
            if (markdownHeading.Success)
                return startIndex + markdownHeading.Index + markdownHeading.Length;

            var jsonStart = Regex.Match(tail, @"(^|[\r\n]+)[ \t]*(?=[\{\[])");
            if (jsonStart.Success)
                return startIndex + jsonStart.Index + jsonStart.Length;

            return -1;
        }
    }
}
