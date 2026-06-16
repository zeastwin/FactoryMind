using SkiaSharp;

namespace EW_Assistant.Services
{
    public static class UiFontService
    {
        public const string AppFontFamily =
            "Microsoft YaHei UI, Segoe UI Variable, Segoe UI, Microsoft YaHei";

        public const string ReportFontFamily =
            "Segoe UI Variable, Microsoft YaHei UI, Segoe UI, Microsoft YaHei";

        public static SKTypeface CreateSkiaTypeface(string sampleText)
        {
            string[] candidates =
            {
                "Microsoft YaHei UI",
                "Microsoft YaHei",
                "Segoe UI Variable",
                "Segoe UI",
                "SimHei",
                "SimSun"
            };

            foreach (var family in candidates)
            {
                try
                {
                    var typeface = SKTypeface.FromFamilyName(family);
                    if (typeface == null)
                    {
                        continue;
                    }

                    using var paint = new SKPaint { Typeface = typeface, TextSize = 12, IsAntialias = true };
                    if (string.IsNullOrWhiteSpace(sampleText) || paint.ContainsGlyphs(sampleText))
                    {
                        return typeface;
                    }

                    typeface.Dispose();
                }
                catch
                {
                    // 继续尝试下一个字体。
                }
            }

            return SKTypeface.Default;
        }
    }
}
