#nullable enable

public partial class NextWorkbench
{
    private sealed partial class ScrollView
    {
        private readonly record struct BetaThemeSpec(
            string Name,
            TouhouLocale Locale,
            bool Night,
            string Id,
            string Accent,
            string Secondary,
            string Panel,
            string Border,
            string BevelHi,
            string BevelLo,
            string ScrimRgb,
            string Ink,
            string Muted,
            int Radius,
            int Width,
            int CutProfile,
            int Pattern);

        private static readonly BetaThemeSpec[] BetaThemes =
        [
            new("博丽神社", TouhouLocale.Shrine, false, "hakurei_shrine",
                "#C93B2B", "#DFC083", "#1A100DCF", "#DFC08366", "#FFF0CE52", "#09040399", "#100908",
                "#F8F0E3", "#C2B09A", 0, 1, 0, 0),
            new("红魔馆", TouhouLocale.Scarlet, true, "scarlet_mansion",
                "#A61B34", "#CAA463", "#180A0FD6", "#CAA4635C", "#FFE2B248", "#070204AA", "#0E0509",
                "#F3E8EB", "#B59BA4", 0, 1, 1, 1),
            new("永远亭", TouhouLocale.Bamboo, false, "eientei",
                "#4AA89C", "#B8DFD0", "#0B181CC9", "#B8DFD052", "#E6FFF645", "#040B0E99", "#060F13",
                "#EBF6F3", "#8FB2AD", 2, 1, 2, 2),
            new("守矢神社", TouhouLocale.Mountain, false, "moriya_shrine",
                "#1D9A6C", "#DFC15B", "#0D1916D4", "#24AD7A66", "#F7E49E48", "#050B09A0", "#07100E",
                "#EFF7F3", "#93B0A6", 0, 1, 3, 3),
            new("地灵殿", TouhouLocale.Underground, true, "chireiden",
                "#9D4EDD", "#80D8EA", "#140B1DD4", "#9D4EDD6B", "#9CF0FF4A", "#08030EAA", "#0B0512",
                "#F3EBFA", "#AE98C4", 0, 1, 4, 4)
        ];

        private static string? BetaDecoration(string label)
        {
            if (string.IsNullOrWhiteSpace(label)) return null;
            string text = label.Trim();
            int i = 0;

            // 全文必须以折叠箭头开头。
            if (text[i] is '▼' or '▽') i++;
            else return null;

            // PRINTBUTTON_EX uses full-width signs and may pad before the rule.
            if (i + 2 >= text.Length || text[i] != '[' || text[i + 1] is not ('+' or '-' or '＋' or '－') || text[i + 2] != ']')
                return null;
            i += 3;
            if (i >= text.Length || text[i] != '[') return null;
            int tagEnd = text.IndexOf(']', i + 1);
            if (tagEnd < 0) return null;
            string tag = text.Substring(i + 1, tagEnd - i - 1);
            i = tagEnd + 1;
            while (i < text.Length && text[i] is ' ' or '　') i++;

            // 尾部至少两个同类 '-' 或 '='，且不能有其它残留字符。
            if (text.Length - i < 2 || text[i] is not ('-' or '=')) return null;
            char fill = text[i];
            int run = 0;
            while (i < text.Length && text[i] == fill)
            {
                run++;
                i++;
            }
            if (run < 2 || i != text.Length) return null;

            return tag switch
            {
                "Status" => "切换状态栏",
                "Palam" => "切换参数栏",
                "Look" => "切换观察栏",
                "Ex_COM" => "切换扩展指令",
                _ => null
            };
        }
    }
}
