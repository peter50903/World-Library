using System.Text.RegularExpressions;
using Godot;

namespace WorldSimulation.GodotClient;

/// <summary>
/// 第 08-85 章（使用者 2026-11-30：比對大戰略遊戲、盡量視覺化圖像化）：詳情裡的文字列改成圖示列（CK3 郡縣頁的數值列與修正值列表）——
/// ①【隸屬】【危機】這類重點：一列一個圖示＋小標＋值，危機亮紅底；② 其他每一行依內容配圖示；
/// ③「兒童｜成年｜老人」畫成三色組成條（維多利亞 3 的人口組成）；④「建築加成：A、B、C」拆成一顆顆小籤。
/// 原本的文字都還在（滑鼠移上去看整行）。
/// </summary>
public partial class ObserverRoot
{
    private static readonly Color TempDetailDim = new(0.40f, 0.32f, 0.22f);

    /// <summary>依一行字的內容挑圖示（第五批數值小圖示、第十二批分類圖示）。</summary>
    private static string LineIcon(string line) => line switch
    {
        _ when line.StartsWith("【隸屬】", StringComparison.Ordinal) || line.Contains("勢力", StringComparison.Ordinal) => "ic_stat_13",
        _ when line.StartsWith("【危機】", StringComparison.Ordinal) || line.Contains("天災", StringComparison.Ordinal) => "ic_stat_31",
        _ when line.StartsWith("【人口】", StringComparison.Ordinal) || line.StartsWith("人口", StringComparison.Ordinal) => "ic_stat_01",
        _ when line.StartsWith("【糧食】", StringComparison.Ordinal) || line.StartsWith("糧食", StringComparison.Ordinal) => "ic_stat_10",
        _ when line.Contains("家系", StringComparison.Ordinal) => "ic_stat_18",
        _ when line.Contains("文化", StringComparison.Ordinal) => "ic_stat_15",
        _ when line.Contains("信仰", StringComparison.Ordinal) || line.Contains("聖地", StringComparison.Ordinal) => "ic_stat_16",
        _ when line.Contains("士兵", StringComparison.Ordinal) || line.Contains("兵力", StringComparison.Ordinal) || line.Contains("戰", StringComparison.Ordinal) => "b12_ic_cat_military",
        _ when line.Contains("城牆", StringComparison.Ordinal) || line.Contains("塔", StringComparison.Ordinal) || line.Contains("城堡", StringComparison.Ordinal) => "ic_stat_26",
        _ when line.Contains("獵物", StringComparison.Ordinal) => "ic_stat_28",
        _ when line.Contains("升", StringComparison.Ordinal) || line.Contains("等級", StringComparison.Ordinal) => "ic_stat_22",
        _ when line.Contains("技術", StringComparison.Ordinal) || line.Contains("研究", StringComparison.Ordinal) => "ic_stat_14",
        _ when line.Contains("地下城", StringComparison.Ordinal) || line.Contains("怪物", StringComparison.Ordinal) => "ic_stat_33",
        _ when line.Contains("年", StringComparison.Ordinal) => "ic_stat_35",
        _ => "ic_stat_36"
    };

    private static TextureRect? SmallIcon(string name, float size)
        => PixelParts.Texture(name) is { } texture
            ? new TextureRect
            {
                Texture = texture, CustomMinimumSize = new Vector2(size, size), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, SizeFlagsVertical = SizeFlags.ShrinkBegin, MouseFilter = MouseFilterEnum.Ignore
            }
            : null;

    /// <summary>重點列（【小標】值）：圖示＋小標＋大字的值；危機不是「無」時亮紅底。</summary>
    private Control GlanceRows(IEnumerable<string> glance)
    {
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", 3);
        foreach (var line in glance)
        {
            var close = line.IndexOf('】');
            var key = close > 1 ? line[1..close] : "";
            var value = close > 1 ? line[(close + 1)..] : line;
            var alarm = key == "危機" && value != "無";
            var card = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, TooltipText = line };
            card.AddThemeStyleboxOverride("panel", ArtAssets.Track(new StyleBoxFlat
            {
                BgColor = alarm ? new Color(0.86f, 0.55f, 0.45f) : new Color(0.90f, 0.84f, 0.70f), BorderColor = new Color(0.45f, 0.33f, 0.18f),
                BorderWidthLeft = alarm ? 3 : 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
                CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4, CornerRadiusBottomLeft = 4, CornerRadiusBottomRight = 4,
                ContentMarginLeft = 6, ContentMarginRight = 6, ContentMarginTop = 3, ContentMarginBottom = 3
            }));
            var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            row.AddThemeConstantOverride("separation", 8);
            if (SmallIcon(LineIcon(line), 26) is { } icon)
                row.AddChild(icon);
            var text = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
            text.AddThemeConstantOverride("separation", 0);
            var title = new Label { Text = key, MouseFilter = MouseFilterEnum.Ignore };
            title.AddThemeFontSizeOverride("font_size", 11);
            title.AddThemeColorOverride("font_color", TempDetailDim);
            text.AddChild(title);
            var body = WrapLabel(value);
            body.MouseFilter = MouseFilterEnum.Ignore;
            body.AddThemeFontSizeOverride("font_size", TempDetailFontSize + 1);
            if (alarm)
                body.AddThemeColorOverride("font_color", new Color(0.50f, 0.06f, 0.04f));
            text.AddChild(body);
            row.AddChild(text);
            card.AddChild(row);
            column.AddChild(card);
        }
        return column;
    }

    private static readonly Regex AgeLine = new(@"^兒童 (\d+)｜成年 (\d+)｜老人 (\d+)$", RegexOptions.Compiled);

    /// <summary>其他各行：依內容配圖示；年齡組成畫成三色條；「建築加成：…」拆成小籤。</summary>
    private Control DetailRows(IEnumerable<string> lines)
    {
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", 2);
        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.Length == 0)
                continue;
            if (AgeLine.Match(line) is { Success: true } age)
            {
                column.AddChild(AgeBar(long.Parse(age.Groups[1].Value), long.Parse(age.Groups[2].Value), long.Parse(age.Groups[3].Value)));
                continue;
            }
            var colon = line.IndexOf('：');
            if (colon > 0 && line[..colon].EndsWith("加成", StringComparison.Ordinal))
            {
                column.AddChild(BonusChips(line[..colon], line[(colon + 1)..].Split('、', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)));
                continue;
            }
            // 第 08-92 章：「某某：甲、乙、丙」這種短項目清單（特質、信條、技術…）拆成小籤。
            if (colon > 0 && colon <= 8 && line[(colon + 1)..].Split('、') is { Length: >= 2 } items && items.All(i => i.Trim().Length is > 0 and <= 10))
            {
                column.AddChild(BonusChips(line[..colon], items.Select(i => i.Trim())));
                continue;
            }
            var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, TooltipText = line };
            row.AddThemeConstantOverride("separation", 6);
            if (SmallIcon(LineIcon(line), 18) is { } icon)
                row.AddChild(icon);
            var label = WrapLabel(line);
            label.MouseFilter = MouseFilterEnum.Ignore;
            row.AddChild(label);
            column.AddChild(row);
        }
        return column;
    }

    /// <summary>年齡組成三色條（兒童淺綠、成年金褐、老人灰）＋圖例數字。</summary>
    private Control AgeBar(long children, long adults, long elders)
    {
        var box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, TooltipText = $"兒童 {children}｜成年 {adults}｜老人 {elders}" };
        box.AddThemeConstantOverride("separation", 2);
        var total = Math.Max(1L, children + adults + elders);
        var colors = new[] { new Color(0.55f, 0.72f, 0.40f), new Color(0.72f, 0.55f, 0.25f), new Color(0.55f, 0.52f, 0.48f) };
        var values = new[] { children, adults, elders };
        var names = new[] { "兒童", "成年", "老人" };
        var bar = new HBoxContainer { CustomMinimumSize = new Vector2(0, 12), SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        bar.AddThemeConstantOverride("separation", 0);
        for (var i = 0; i < 3; i++)
            if (values[i] > 0)
                bar.AddChild(new ColorRect { Color = colors[i], SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsStretchRatio = values[i] / (float)total,
                    MouseFilter = MouseFilterEnum.Ignore });
        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        head.AddThemeConstantOverride("separation", 6);
        if (SmallIcon("ic_stat_01", 18) is { } icon)
            head.AddChild(icon);
        head.AddChild(bar);
        box.AddChild(head);
        var legend = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        legend.AddThemeConstantOverride("separation", 10);
        for (var i = 0; i < 3; i++)
        {
            legend.AddChild(new ColorRect { Color = colors[i], CustomMinimumSize = new Vector2(10, 10), SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore });
            var text = new Label { Text = $"{names[i]} {values[i]}（{values[i] * 100 / total}%）", MouseFilter = MouseFilterEnum.Ignore };
            text.AddThemeFontSizeOverride("font_size", 12);
            text.AddThemeColorOverride("font_color", TempDetailDim);
            legend.AddChild(text);
        }
        box.AddChild(legend);
        return box;
    }

    /// <summary>「某某加成：A、B、C」→ 小標＋一顆顆小籤（滑鼠移上去看原本整行）。</summary>
    private static Control BonusChips(string title, IEnumerable<string> items)
    {
        var box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 2);
        var head = new HBoxContainer();
        head.AddThemeConstantOverride("separation", 6);
        if (SmallIcon("ic_stat_22", 18) is { } icon)
            head.AddChild(icon);
        var label = new Label { Text = title };
        label.AddThemeFontSizeOverride("font_size", 13);
        label.AddThemeColorOverride("font_color", TempDetailDim);
        head.AddChild(label);
        box.AddChild(head);
        var flow = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        flow.AddThemeConstantOverride("h_separation", 4);
        flow.AddThemeConstantOverride("v_separation", 4);
        foreach (var item in items)
            flow.AddChild(Chip(LineIcon(item), item, $"{title}：{item}", false));
        box.AddChild(flow);
        return box;
    }
}
