using Godot;

namespace WorldSimulation.GodotClient;

/// <summary>
/// 第 08-91 章（使用者 2026-11-30：其他部分也這樣檢視、盡量視覺化）：說明視窗（參考 CK3／文明 VI 的教學與百科：按鍵畫成鍵帽、圖示配一句話）——
/// ① 操作：鍵帽＋說明；② 地圖模式：按鈕圖示＋說明；③ 畫面各區：圖示＋說明；④ 地圖符號圖例：圖示或色樣＋意思。內容照目前的介面重寫。
/// </summary>
public partial class ObserverRoot
{
    private Control HelpPage()
    {
        var page = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        page.AddThemeConstantOverride("separation", 8);

        var keys = HelpSection(page, "操作");
        HelpRow(keys, KeyCap("空白鍵"), "播放／暫停");
        HelpRow(keys, KeyCap($"1～{PlaybackClock.TempDaysPerSecondOptions.Count}"), $"切換速度（每秒 {string.Join("／", PlaybackClock.TempDaysPerSecondOptions)} 天）");
        HelpRow(keys, KeyCap("Esc"), "關閉視窗或左側詳情");
        HelpRow(keys, KeyCap("滾輪"), "放大／縮小地圖");
        HelpRow(keys, KeyCap("中鍵拖曳"), "移動地圖");
        HelpRow(keys, KeyCap("左鍵"), "點聚落、名牌或勢力範圍：開左側詳情；點戰鬥徽章、軍隊：看戰況");

        var modes = HelpSection(page, "地圖模式（左下功能列，滑鼠移到按鈕上看說明）");
        HelpRow(modes, HelpIcon(ArtAssets.Texture(ArtAssets.UiMapTerrain)), "地形：看山川地勢，只留國界線、不寫國名");
        HelpRow(modes, HelpSwatch(new Color(0.75f, 0.40f, 0.35f)), "勢力：同一個顏色＝同一個勢力，寫勢力名（王國寫某某王國，其他帶層級）");
        HelpRow(modes, HelpIcon(ArtAssets.Texture(ArtAssets.UiMapLineage)), "家系：同一個祖先聚落分出來的子孫，寫「某某家系」");
        HelpRow(modes, HelpIcon(ArtAssets.Texture(ArtAssets.UiMapCulture)), "文化：各地的人屬於哪個文化");
        HelpRow(modes, HelpIcon(ArtAssets.Texture(ArtAssets.UiMapFaith)), "信仰：各地的主要信仰與聖地（聖地 8 格內只有一座，各信仰會去搶）");

        var areas = HelpSection(page, "畫面各區");
        HelpRow(areas, HelpIcon(PixelParts.Texture("ic_stat_34")), "頂部：時代徽章（滑鼠移上去看時代進度）、人口／聚落／勢力與一年增減、日期");
        HelpRow(areas, HelpIcon(PixelParts.Texture("b11_sym_battle")), "左上：進行中的衝突（戰爭、內戰、遠征、獸潮），點一下移過去看戰況");
        HelpRow(areas, HelpIcon(PixelParts.Texture("ic_stat_12")), "右側：世界總覽（數值卡片＋趨勢線、勢力、地下城威脅、聖地、聚落清單）、編年史、史書");
        HelpRow(areas, HelpIcon(PixelParts.Texture("ic_stat_36")), "右上：重大事件通知（左框顏色分種類），左鍵定位、右鍵關掉");
        HelpRow(areas, HelpIcon(PixelParts.Texture("ic_stat_35")), "右下：時間控制（播放、+1 日、速度檔）");

        var legend = HelpSection(page, "地圖符號");
        HelpRow(legend, HelpSwatch(new Color(0.95f, 0.78f, 0.30f)), "王冠＝王國的首都；金色小旗＝其他勢力之首");
        HelpRow(legend, HelpIcon(PixelParts.Texture("b11_sym_battle")), "戰鬥徽章：左右是雙方勢力色，下方優劣條、兩側兵力與本週死傷、最下一行戰爭分數與階段");
        HelpRow(legend, HelpIcon(PixelParts.Texture("ic_stat_33")), "地下城：暗紅圓章，上方金點＝等級，右下數字＝怪物數（滿員變紅、外圈閃＝獸潮將至）");
        HelpRow(legend, HelpIcon(PixelParts.Texture("ic_stat_23")), "征服時代：左上卡片是霸主的國土 %（一統要 80%）；稱帝後寫「某某帝國」");
        HelpRow(legend, HelpSwatch(new Color(0.42f, 0.03f, 0.07f)), "魔王國（魔物時代）：整片深紅、黑紅粗邊；王座頭上黑王冠、插魔王旗；紅叉＝魔物佔領地（不能重建）");
        HelpRow(legend, HelpSwatch(new Color(0.36f, 0.62f, 0.98f)), "藍色虛線＝人出兵討伐怪物；紅色＝怪物襲擊；金色＝叛亂；鋼藍＝征服戰爭的野戰");
        HelpRow(legend, HelpIcon(PixelParts.Texture("ic_stat_16")), "聖地：金色光圈；「聖地·N 教爭奪」＝好幾個信仰奉它為聖地");
        HelpRow(legend, HelpSwatch(new Color(0.25f, 0.50f, 0.52f)), "河流與海同色；航線是虛線，船在上面航行（暫停時不動）");

        var note = new Label { Text = "所有人口、糧食與門檻都是 TEMP 示範值；介面操作不會改變世界。", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        note.AddThemeFontSizeOverride("font_size", 12);
        note.AddThemeColorOverride("font_color", new Color(0.40f, 0.32f, 0.22f));
        page.AddChild(note);
        return page;
    }

    private static VBoxContainer HelpSection(VBoxContainer page, string title)
    {
        var card = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        card.AddThemeStyleboxOverride("panel", ArtAssets.Track(new StyleBoxFlat
        {
            BgColor = new Color(0.98f, 0.94f, 0.84f, 0.6f), BorderColor = new Color(0.55f, 0.42f, 0.25f),
            BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
            CornerRadiusTopLeft = 5, CornerRadiusTopRight = 5, CornerRadiusBottomLeft = 5, CornerRadiusBottomRight = 5,
            ContentMarginLeft = 10, ContentMarginRight = 10, ContentMarginTop = 6, ContentMarginBottom = 8
        }));
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 4);
        var heading = new Label { Text = title };
        heading.AddThemeFontSizeOverride("font_size", 17);
        heading.AddThemeColorOverride("font_color", new Color(0.42f, 0.14f, 0.08f));
        box.AddChild(heading);
        card.AddChild(box);
        page.AddChild(card);
        return box;
    }

    private static void HelpRow(VBoxContainer section, Control lead, string text)
    {
        var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddThemeConstantOverride("separation", 10);
        var slot = new CenterContainer { CustomMinimumSize = new Vector2(92, 0) };
        slot.AddChild(lead);
        row.AddChild(slot);
        var label = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = SizeFlags.ExpandFill,
            VerticalAlignment = VerticalAlignment.Center };
        label.AddThemeFontSizeOverride("font_size", 14);
        row.AddChild(label);
        section.AddChild(row);
    }

    /// <summary>鍵帽：淺色圓角方塊、深色邊、底下一條陰影。</summary>
    private static Control KeyCap(string key)
    {
        var cap = new PanelContainer();
        cap.AddThemeStyleboxOverride("panel", ArtAssets.Track(new StyleBoxFlat
        {
            BgColor = new Color(0.96f, 0.93f, 0.86f), BorderColor = new Color(0.35f, 0.26f, 0.15f),
            BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 3,
            CornerRadiusTopLeft = 5, CornerRadiusTopRight = 5, CornerRadiusBottomLeft = 5, CornerRadiusBottomRight = 5,
            ContentMarginLeft = 8, ContentMarginRight = 8, ContentMarginTop = 2, ContentMarginBottom = 2
        }));
        var label = new Label { Text = key, HorizontalAlignment = HorizontalAlignment.Center };
        label.AddThemeFontSizeOverride("font_size", 14);
        label.AddThemeColorOverride("font_color", new Color(0.20f, 0.14f, 0.08f));
        cap.AddChild(label);
        return cap;
    }

    private static Control HelpIcon(Texture2D? texture) => texture is null
        ? HelpSwatch(new Color(0.55f, 0.45f, 0.30f))
        : new TextureRect
        {
            Texture = texture, CustomMinimumSize = new Vector2(28, 28), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered
        };

    private static Control HelpSwatch(Color color) => new ColorRect { Color = color, CustomMinimumSize = new Vector2(24, 14) };
}
