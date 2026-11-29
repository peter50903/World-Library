using Godot;
using WorldSimulation.Core.World.Demo;

namespace WorldSimulation.GodotClient;

/// <summary>
/// 第 08-18b 章第 5 節介面第一項：聚落與地點的滑鼠提示改成「小圖示＋數字」（第五批 ic_stat_* 圖示、ui_tooltip 底框）。
/// 提示的文字（<see cref="_GetTooltip"/>）照舊不變，冒煙測試比對得到；畫出來的是依同一格整理出的圖示列。素材缺少時退回文字提示。只改畫面。
/// </summary>
public partial class DemoHexMap
{
    private readonly List<(string Icon, string Text)> _tipRows = new();
    private string _tipTitle = "";

    // 第五批數值小圖示（assets/manifest.csv B5_IC_STAT_*）。
    private const string IcPeople = "ic_stat_01", IcFood = "ic_stat_10", IcRealm = "ic_stat_13",
        IcKnowledge = "ic_stat_14", IcCulture = "ic_stat_15", IcFaith = "ic_stat_16", IcTier = "ic_stat_22", IcDisaster = "ic_stat_31",
        IcDungeon = "ic_stat_33", IcPlace = "ic_stat_36";

    /// <summary>整理滑鼠所在格的圖示列（標題＋每列一個圖示與一段字）。</summary>
    private void BuildTipRows(DemoHexCell cell, string title, string status)
    {
        _tipRows.Clear();
        _tipTitle = title;
        var at = new DemoCellRef(cell.Column, cell.Row);
        if (VisibleSite(cell) is { } site && SettlementScale.TryGetValue(site.Id, out var scale))
        {
            _tipRows.Add((IcTier, DemoSettlementHistory.TierName(scale.Tier)));
            _tipRows.Add((IcPeople, $"{scale.Population} 人"));
            _tipRows.Add((IcFood, FoodStatuses.GetValueOrDefault(site.Id) switch
            {
                FoodStatus.Starving => "缺糧，有人挨餓",
                FoodStatus.Tight => "糧食吃緊",
                FoodStatus.Ample => "糧食充足",
                _ => "還沒有收成紀錄"
            }));
            if (CultureOf.TryGetValue(site.Id, out var culture))
                _tipRows.Add((IcCulture, CultureNames.GetValueOrDefault(culture, $"#{culture}")));
            if (FaithOf.TryGetValue(site.Id, out var faith))
                _tipRows.Add((IcFaith, FaithNames.GetValueOrDefault(faith, $"#{faith}") + (HolySites.Contains(site.Id) ? "（聖地）" : "")));
            _tipRows.Add((IcKnowledge, $"技術 {KnowledgeCounts.GetValueOrDefault(site.Id)} 項"));
        }
        if (Territory.Cells.TryGetValue(at, out var owner) && SiteName(owner.RealmId) is { } realm)
            _tipRows.Add((IcRealm, owner.RealmId == owner.SettlementId && VisibleSite(cell)?.Id == owner.SettlementId ? $"{realm}（勢力之首）" : $"{realm}的勢力"));
        else if (VisibleSite(cell) is null && cell.Terrain != DemoTerrain.Water) // 第 08-76 章：海上不寫「無主之地」
            _tipRows.Add((IcPlace, "無主之地"));
        foreach (var nest in MonsterNests)
            if (nest.Dungeon.Cell == at)
                _tipRows.Add((IcDungeon, nest.Dormant ? $"{nest.Dungeon.Name}：沉寂中" : $"{nest.Dungeon.Name}：怪物 {nest.Monsters}"));
            else if (nest.Cells.Contains(at))
                _tipRows.Add((IcDungeon, $"{nest.Dungeon.Name}的怪物出沒"));
        if (status.Length > 0)
            _tipRows.Add((IcDisaster, status));
    }

    private string? SiteName(int id)
        => Sites?.Settlements.FirstOrDefault(s => s.Id == id) is { } s && SettlementScale.TryGetValue(id, out var scale)
            ? DemoSettlementHistory.TitledName(s, scale.Tier) : null;

    private StyleBoxTexture? _tipStyle;
    private bool _tipStyleTried;

    /// <summary>
    /// ui_tooltip 的深色金邊底框（只取框的部分，下方的尖角不拉伸）；沒有素材回傳 null。
    /// 第 08-69 章（使用者 2026-11-29：文字外框無法完全蓋住文字）：原本取的範圍（18,21 起 64×50）上面多了 12 列透明、下面帶到尖角，
    /// 九宮格把透明的那幾列當成上邊框，金框整個往下移，標題露在框外；改成素材裡框真正的範圍（21,33 起 54×31，由不透明像素量出）。
    /// </summary>
    private StyleBoxTexture? TipStyle()
    {
        if (_tipStyleTried)
            return _tipStyle;
        _tipStyleTried = true;
        if (PixelParts.IsBatch5("ui_tooltip") && PixelParts.Texture("ui_tooltip") is { } texture)
            _tipStyle = ArtAssets.Track(new StyleBoxTexture
            {
                Texture = texture,
                RegionRect = new Rect2(21f, 33f, 54f, 31f), // 【TEMP】素材框的範圍（第 08-69 章量過）
                TextureMarginLeft = 6, TextureMarginRight = 6, TextureMarginTop = 6, TextureMarginBottom = 6,
                ContentMarginLeft = 12, ContentMarginRight = 12, ContentMarginTop = 8, ContentMarginBottom = 9
            });
        return _tipStyle;
    }

    /// <summary>
    /// 第 08-69 章：地圖的滑鼠提示只有一層框——提示視窗本身（TooltipPanel）換成金邊底框、字是淺色，
    /// 自訂提示的內容不再另外包一層框（原本外面是系統的深色方塊、裡面是金框，兩層對不齊）。
    /// </summary>
    private void ApplyTooltipTheme()
    {
        var theme = ArtAssets.Track(new Theme());
        theme.SetStylebox("panel", "TooltipPanel", (StyleBox?)TipStyle() ?? ArtAssets.Track(new StyleBoxFlat
        {
            BgColor = new Color(0.10f, 0.08f, 0.06f, 0.95f), BorderColor = new Color(0.62f, 0.50f, 0.26f),
            BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
            ContentMarginLeft = 10, ContentMarginRight = 10, ContentMarginTop = 6, ContentMarginBottom = 6
        }));
        theme.SetColor("font_color", "TooltipLabel", new Color(0.95f, 0.93f, 0.88f));
        Theme = theme;
    }

    public override GodotObject? _MakeCustomTooltip(string forText)
    {
        if (_tipRows.Count == 0 || PixelParts.Texture(IcPeople) is null)
            return null; // 沒有圖示素材：照舊文字提示
        var panel = new PanelContainer(); // 第 08-69 章：框由提示視窗本身畫（ApplyTooltipTheme），這裡不再包第二層
        panel.AddThemeStyleboxOverride("panel", ArtAssets.Track(new StyleBoxEmpty()));
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 2);
        panel.AddChild(column);
        var title = new Label { Text = _tipTitle };
        title.AddThemeColorOverride("font_color", new Color(0.98f, 0.88f, 0.60f));
        title.AddThemeFontSizeOverride("font_size", 15);
        column.AddChild(title);
        foreach (var (icon, text) in _tipRows)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 6);
            if (PixelParts.Texture(icon) is { } texture)
                row.AddChild(new TextureRect
                {
                    Texture = texture, CustomMinimumSize = new Vector2(18, 18), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, TextureFilter = TextureFilterEnum.Nearest
                });
            var label = new Label { Text = text };
            label.AddThemeColorOverride("font_color", new Color(0.95f, 0.93f, 0.88f));
            label.AddThemeFontSizeOverride("font_size", 13);
            row.AddChild(label);
            column.AddChild(row);
        }
        return panel;
    }
}
