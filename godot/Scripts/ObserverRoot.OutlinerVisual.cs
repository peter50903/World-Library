using System.Globalization;
using Godot;
using WorldSimulation.Core.World.Demo;

namespace WorldSimulation.GodotClient;

/// <summary>
/// 第 08-84 章（使用者 2026-11-30：比對大戰略遊戲的資訊量與顯示方式再優化，盡量視覺化、圖像化）：右側總覽——
/// ① 世界數值卡片（維多利亞 3 的總覽）：圖示＋大數字＋小趨勢線，滑鼠移上去看原本的整段總覽文字；
/// ② CK3 大綱式的可收合分區：勢力（色塊、名字、聚落數長條）、地下城威脅（等級點、怪物數長條、滿員變紅）、
///    聖地（信仰符號、爭奪數）；每列點一下地圖移過去。聚落清單照舊在最下面，多一條人口長條。
/// </summary>
public partial class ObserverRoot
{
    /// <summary>【TEMP】趨勢線最多記幾個點、每幾週記一點；每個分區最多列幾列。</summary>
    private const int TempTrendPoints = 52, TempTrendEveryWeeks = 4, TempOutlineRows = 8;

    private GridContainer? _overviewTiles;
    private VBoxContainer? _outlineSections;
    private string _outlineSignature = "";
    private int _trendWeek = -1;
    private readonly Dictionary<string, List<float>> _trends = new();
    private readonly Dictionary<string, bool> _outlineOpen = new() { ["勢力"] = true, ["地下城威脅"] = true, ["聖地"] = false };
    private readonly Dictionary<string, (Label Number, Sparkline Line)> _tileParts = new();

    private static readonly (string Key, string Icon, string Caption)[] OverviewTiles =
    {
        ("people", "ic_stat_01", "人口"), ("sites", "ic_stat_12", "聚落"), ("realms", "ic_stat_13", "勢力"),
        ("wars", "b11_sym_battle", "戰爭"), ("monsters", "ic_stat_33", "怪物"), ("faiths", "ic_stat_16", "信仰")
    };

    private void BuildOverviewTiles(VBoxContainer column, int at)
    {
        _overviewTiles = new GridContainer { Columns = 3, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _overviewTiles.AddThemeConstantOverride("h_separation", 4);
        _overviewTiles.AddThemeConstantOverride("v_separation", 4);
        foreach (var (key, icon, caption) in OverviewTiles)
        {
            var tile = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Pass };
            tile.AddThemeStyleboxOverride("panel", ArtAssets.Track(new StyleBoxFlat
            {
                BgColor = new Color(0.98f, 0.94f, 0.84f, 0.55f), BorderColor = new Color(0.55f, 0.42f, 0.25f, 0.8f),
                BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
                CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4, CornerRadiusBottomLeft = 4, CornerRadiusBottomRight = 4,
                ContentMarginLeft = 5, ContentMarginRight = 5, ContentMarginTop = 3, ContentMarginBottom = 3
            }));
            var box = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            box.AddThemeConstantOverride("separation", 0);
            tile.AddChild(box);
            var top = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            top.AddThemeConstantOverride("separation", 4);
            if (PixelParts.Texture(icon) is { } texture)
                top.AddChild(new TextureRect
                {
                    Texture = texture, CustomMinimumSize = new Vector2(20, 20), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkCenter
                });
            var number = new Label { Text = "0", MouseFilter = MouseFilterEnum.Ignore };
            number.AddThemeFontSizeOverride("font_size", 17);
            number.AddThemeColorOverride("font_color", TempInk);
            top.AddChild(number);
            box.AddChild(top);
            var label = new Label { Text = caption, MouseFilter = MouseFilterEnum.Ignore };
            label.AddThemeFontSizeOverride("font_size", 11);
            label.AddThemeColorOverride("font_color", new Color(0.40f, 0.32f, 0.22f));
            box.AddChild(label);
            var line = new Sparkline();
            box.AddChild(line);
            _tileParts[key] = (number, line);
            _overviewTiles.AddChild(tile);
        }
        column.AddChild(_overviewTiles);
        column.MoveChild(_overviewTiles, at);
    }

    /// <summary>每次刷新總覽：卡片數字、每 <see cref="TempTrendEveryWeeks"/> 週記一點趨勢；滑鼠提示是原本的整段總覽。</summary>
    private void RefreshOverviewTiles(string overview)
    {
        if (_overviewTiles is null)
            return;
        var living = _world.Sites.Settlements.Where(s => !s.IsRuin).Select(s => s.Id).ToList();
        var values = new Dictionary<string, float>
        {
            ["people"] = _world.WorldPopulation,
            ["sites"] = living.Count,
            ["realms"] = living.Select(id => _hexMap.Territory.RealmOf(id)).Distinct().Count(),
            ["wars"] = _hexMap.WarFronts.Count,
            ["monsters"] = _hexMap.MonsterNests.Where(n => !n.Dormant).Sum(n => n.Monsters),
            ["faiths"] = _world.Culture.Faith.Faiths.Count(f => f.ExtinctWeek == 0)
        };
        var week = _world.CommittedWeeks;
        if (_trendWeek < 0 || week < _trendWeek || week - _trendWeek >= TempTrendEveryWeeks)
        {
            if (week < _trendWeek)
                _trends.Clear(); // 換世界、讀檔
            _trendWeek = week;
            foreach (var (key, value) in values)
            {
                var list = _trends.TryGetValue(key, out var known) ? known : _trends[key] = new List<float>();
                list.Add(value);
                if (list.Count > TempTrendPoints)
                    list.RemoveAt(0);
            }
        }
        foreach (var (key, value) in values)
        {
            var (number, line) = _tileParts[key];
            var text = value >= 10_000 ? (value / 1000f).ToString("0.#", CultureInfo.InvariantCulture) + "k" : value.ToString("0", CultureInfo.InvariantCulture);
            if (number.Text != text)
                number.Text = text;
            if (_trends.TryGetValue(key, out var trend) && trend.Count >= 2)
            {
                line.Values = trend.ToArray();
                var rising = trend[^1] >= trend[0];
                // 怪物與戰爭變多是壞事（紅），其他變多是好事（綠）。
                var bad = key is "monsters" or "wars";
                line.LineColor = rising == bad ? new Color(0.70f, 0.18f, 0.12f) : new Color(0.22f, 0.50f, 0.20f);
            }
            if (number.GetParent()?.GetParent()?.GetParent() is Control tile && tile.TooltipText != overview)
                tile.TooltipText = overview;
        }
    }

    /// <summary>每次刷新總覽：勢力、地下城威脅、聖地三個可收合分區（內容沒變不重建）。</summary>
    private void RefreshOutlineSections()
    {
        if (_outlineSections is null)
            return;
        var living = _world.Sites.Settlements.Where(s => !s.IsRuin).ToList();
        var realms = living.GroupBy(s => _hexMap.Territory.RealmOf(s.Id)).Select(g => (Head: g.Key, Count: g.Count()))
            .OrderByDescending(x => x.Count).ThenBy(x => x.Head).ToList();
        var nests = _hexMap.MonsterNests.Where(n => !n.Dormant && n.Monsters > 0).OrderByDescending(n => n.Monsters).ToList();
        var holy = _hexMap.HolySiteClaimants.OrderByDescending(kv => kv.Value.Count).ThenBy(kv => kv.Key).ToList();
        var signature = string.Join(";", realms.Take(TempOutlineRows).Select(r => $"{r.Head}:{r.Count}")) + "|"
            + string.Join(";", nests.Take(TempOutlineRows).Select(n => $"{n.Dungeon.Name}:{n.Monsters}")) + "|"
            + string.Join(";", holy.Take(TempOutlineRows).Select(h => $"{h.Key}:{h.Value.Count}:{_hexMap.HolySiteFaiths.GetValueOrDefault(h.Key)}"))
            + "|" + string.Join(",", _outlineOpen.Values) + "|" + _hexMap.DemonRealm?.ThroneCellId; // 第 08-96 章
        if (signature == _outlineSignature)
            return;
        _outlineSignature = signature;
        foreach (var child in _outlineSections.GetChildren())
            child.QueueFree();
        string Titled(int id) => _world.Sites.Settlements.FirstOrDefault(s => s.Id == id) is { } s
            ? (_hexMap.RealmRank(id) is { } title ? s.Name + title : DemoSettlementHistory.TitledName(s, _world.ChronicleOf(id).Tier)) : $"#{id}"; // 第 08-98 章：帝國

        var most = Math.Max(1, realms.FirstOrDefault().Count);
        AddOutlineSection("勢力", realms.Count, realms.Take(TempOutlineRows).Select(r => OutlineRow(
            Swatch(_hexMap.PoliticalRealmColor(r.Head)), Titled(r.Head), r.Count / (float)most, _hexMap.PoliticalRealmColor(r.Head).Darkened(0.15f),
            $"{r.Count} 聚落", () => FocusSettlement(r.Head), $"{Titled(r.Head)}：{r.Count} 個聚落（點一下看）")));

        AddOutlineSection("地下城威脅", nests.Count, nests.Take(TempOutlineRows).Select(n =>
        {
            var cap = Math.Max(1, DemoMonsters.Cap(n.Dungeon));
            var full = n.Monsters >= cap;
            var lair = n.Dungeon.Cell;
            var seat = _hexMap.DemonRealm?.ThroneCellId == n.CellId ? "魔王・" : ""; // 第 08-96 章：魔王的巢穴
            return OutlineRow(Icon("ic_stat_33"), $"{seat}{n.Dungeon.Name} {new string('●', Math.Clamp(n.Dungeon.Layers, 1, 5))}", n.Monsters / (float)cap,
                full ? new Color(0.78f, 0.12f, 0.08f) : new Color(0.45f, 0.12f, 0.12f), $"{n.Monsters} 隻", () =>
                {
                    if (_world.Map.Contains(lair.Column, lair.Row))
                        _hexMap.FocusCell(_world.Map.GetCell(lair.Column, lair.Row));
                    ShowDetailAt(lair.Column, lair.Row);
                }, $"{n.Dungeon.Name}：{n.Dungeon.Layers} 級，怪物 {n.Monsters}／{cap}" + (full ? "，滿員，隨時爆發獸潮" : ""));
        }));

        AddOutlineSection("聖地", holy.Count, holy.Take(TempOutlineRows).Select(h =>
        {
            var holder = _hexMap.HolySiteFaiths.GetValueOrDefault(h.Key);
            var name = _hexMap.FaithNames.GetValueOrDefault(holder, "");
            Control lead = _hexMap.FaithSign(holder) is { } sign ? Picture(sign, 20) : Swatch(_hexMap.FaithColor(holder));
            return OutlineRow(lead, Titled(h.Key), null, default, h.Value.Count >= 2 ? $"{h.Value.Count} 教爭奪" : "", () => FocusSettlement(h.Key),
                $"聖地{Titled(h.Key)}：在「{name}」手中" + (h.Value.Count >= 2 ? $"，{h.Value.Count} 個信仰奉它為聖地" : ""));
        }));
    }

    private void AddOutlineSection(string title, int count, IEnumerable<Control> rows)
    {
        var open = _outlineOpen.GetValueOrDefault(title, true);
        var header = new Button
        {
            Text = $"{(open ? "▼" : "▶")} {title}（{count}）", Flat = true, Alignment = HorizontalAlignment.Left,
            FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        header.AddThemeFontSizeOverride("font_size", 16);
        foreach (var state in new[] { "font_color", "font_hover_color", "font_pressed_color" })
            header.AddThemeColorOverride(state, new Color(0.42f, 0.14f, 0.08f));
        header.Pressed += () =>
        {
            _outlineOpen[title] = !open;
            RefreshOutlineSections();
        };
        _outlineSections!.AddChild(header);
        if (!open)
            return;
        foreach (var row in rows)
            _outlineSections.AddChild(row);
    }

    /// <summary>一列：前面的小圖（色塊、圖示、符號）、名字、比例長條、右邊的數字；整列可點。</summary>
    private Control OutlineRow(Control lead, string text, float? share, Color barColor, string right, Action open, string tip)
    {
        var button = new Button { Flat = true, FocusMode = FocusModeEnum.None, TooltipText = tip, CustomMinimumSize = new Vector2(0, 24),
            SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseDefaultCursorShape = CursorShape.PointingHand };
        button.Pressed += open;
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        row.AddThemeConstantOverride("separation", 6);
        lead.MouseFilter = MouseFilterEnum.Ignore;
        lead.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(lead);
        var name = new Label { Text = text, MouseFilter = MouseFilterEnum.Ignore, ClipText = true, SizeFlagsHorizontal = SizeFlags.ExpandFill,
            VerticalAlignment = VerticalAlignment.Center };
        name.AddThemeFontSizeOverride("font_size", 14);
        name.AddThemeColorOverride("font_color", TempInk);
        row.AddChild(name);
        if (share is { } value)
            row.AddChild(new MiniBar { Value = value, BarColor = barColor });
        if (right.Length > 0)
        {
            var tail = new Label { Text = right, MouseFilter = MouseFilterEnum.Ignore, VerticalAlignment = VerticalAlignment.Center };
            tail.AddThemeFontSizeOverride("font_size", 12);
            tail.AddThemeColorOverride("font_color", new Color(0.40f, 0.32f, 0.22f));
            row.AddChild(tail);
        }
        button.AddChild(row);
        return button;
    }

    private static Control Swatch(Color color) => new ColorRect { Color = color, CustomMinimumSize = new Vector2(16, 16), MouseFilter = MouseFilterEnum.Ignore };

    private static Control Icon(string name) => PixelParts.Texture(name) is { } texture
        ? new TextureRect
        {
            Texture = texture, CustomMinimumSize = new Vector2(18, 18), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = MouseFilterEnum.Ignore
        }
        : Swatch(new Color(0.45f, 0.12f, 0.12f));
}
