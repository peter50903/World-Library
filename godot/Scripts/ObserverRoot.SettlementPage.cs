using System.Globalization;
using Godot;
using WorldSimulation.Core.World.Demo;

namespace WorldSimulation.GodotClient;

/// <summary>
/// 第 08-64 章（使用者 2026-11-29：聚落視窗的內容請仔細分類，不要全部塞在一起，分頁也是）：參考 CK3 的領地視窗與文明帝國 6 的城市面板——
/// 最上面一列是圖示數字（人口、存糧、兵力、建材、港口；滑鼠移上去看細節），下面是真的分頁（一次只看一頁）：
/// 領地（現況摘要＋領地圖與建築＋收起來的詳細現況）、戰況（打仗時）、人物、發展（人口、技術、研究）、歷史。
/// 勢力的概況與轄下聚落搬到勢力頁：點「勢力：…」或地圖上的勢力，同一個面板換成勢力頁（有返回），轄下聚落用表格一列一個。
/// </summary>
public partial class ObserverRoot
{
    /// <summary>第 08-64 章：聚落頁最上面的圖示數字列。</summary>
    private HFlowContainer _detailChips = null!;

    /// <summary>第 08-64 章：使用者打開的折疊段（每週重建頁面時保持打開）。</summary>
    private readonly HashSet<string> _openFolds = new(StringComparer.Ordinal);

    private static string N(long value) => value.ToString("N0", CultureInfo.InvariantCulture);

    private static VBoxContainer Column()
    {
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", 8);
        return column;
    }

    /// <summary>清掉詳情面板的分頁與數字列（重建前）。</summary>
    private void ResetDetailPages()
    {
        _detailRebuilt.Restart(); // 第 08-39 章：快轉時隔一陣子才再重建
        foreach (var child in _detailTabs.GetChildren())
        {
            _detailTabs.RemoveChild(child);
            child.QueueFree();
        }
        foreach (var child in _detailChips.GetChildren())
        {
            _detailChips.RemoveChild(child);
            child.QueueFree();
        }
        _detailChips.Visible = false;
    }

    /// <summary>每一頁包一層捲動，放進分頁；回到 <paramref name="keep"/> 那一頁；上面一排分頁按鈕。</summary>
    private void ShowDetailPages(IReadOnlyList<(string Title, Control Body)> pages, int keep)
    {
        foreach (var (title, body) in pages)
        {
            var scroll = new ScrollContainer { Name = title, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
            scroll.AddChild(body);
            _detailTabs.AddChild(scroll);
        }
        _tabSoundMuted = true; // 程式切的分頁不播音效
        if (keep >= 0 && keep < pages.Count)
            _detailTabs.CurrentTab = keep;
        _tabSoundMuted = false;
        BuildTabButtons(pages.Select(p => p.Title).ToList());
    }

    private Control SectionHeading(string title)
    {
        var box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 2);
        box.AddChild(new HSeparator());
        var label = new Label { Text = title };
        label.AddThemeFontSizeOverride("font_size", 18);
        label.AddThemeColorOverride("font_color", TempWarInk);
        box.AddChild(label);
        return box;
    }

    /// <summary>
    /// 聚落的分頁：領地（現況摘要、領地圖與建築、收起來的詳細現況）、戰況、人物、發展（人口、技術、研究）、歷史；
    /// 其餘（開發資訊的「除錯」）照舊各一頁。
    /// </summary>
    private List<(string Title, Control Body)> SettlementPages(int settlementId, List<DemoDetailTab> tabs)
    {
        DemoDetailTab? Find(string title) => tabs.FirstOrDefault(t => t.Title == title);
        var used = new HashSet<string>(StringComparer.Ordinal) { "現況", "領地", "代表人物", "人口", "技術", "研究", "歷史", "勢力" };
        var pages = new List<(string Title, Control Body)>();
        FillSettlementChips(settlementId);

        var land = Column();
        var now = Find("現況");
        var lines = now?.Lines.ToList() ?? new List<string>();
        var cut = lines.IndexOf("── 詳細 ──");
        if (now is not null)
        {
            // 第一行是聚落名（標題已經有）；人口、糧食已在上面的數字列。
            var head = (cut < 0 ? lines : lines.Take(cut)).Skip(1)
                .Where(l => !l.StartsWith("【人口】", StringComparison.Ordinal) && !l.StartsWith("【糧食】", StringComparison.Ordinal)).ToList();
            land.AddChild(TabBody(now with { Lines = head }));
        }
        if (Find("領地") is { } holding)
            land.AddChild(TabBody(holding));
        if (cut >= 0)
            land.AddChild(Fold("詳細現況（隸屬與忠誠、兵力與防禦、地形與獵物、文化與信仰的比例）", lines.Skip(cut + 1)));
        pages.Add(("領地", land));

        if (WarSection(settlementId) is { } war)
            pages.Add(("戰況", war));
        if (Find("代表人物") is { } people)
            pages.Add(("人物", TabBody(people)));
        var growth = Column();
        foreach (var title in new[] { "人口", "技術", "研究" })
            if (Find(title) is { } part)
            {
                growth.AddChild(SectionHeading(title));
                growth.AddChild(TabBody(part));
            }
        if (growth.GetChildCount() > 0)
            pages.Add(("發展", growth));
        if (Find("歷史") is { } history)
            pages.Add(("歷史", TabBody(history)));
        pages.AddRange(tabs.Where(t => !used.Contains(t.Title)).Select(t => (t.Title, TabBody(t))));
        return pages;
    }

    /// <summary>可以點開、收起的一段（預設收起；使用者打開過的，每週重建時保持打開）。</summary>
    private Control Fold(string title, IEnumerable<string> lines)
    {
        var box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var body = DetailRows(lines); // 第 08-85 章：摺起來的細節也配圖示
        var open = _openFolds.Contains(title);
        body.Visible = open;
        var toggle = new Button { Text = (open ? "▾ " : "▸ ") + title, Flat = true, FocusMode = FocusModeEnum.None, Alignment = HorizontalAlignment.Left };
        toggle.Pressed += () =>
        {
            body.Visible = !body.Visible;
            toggle.Text = (body.Visible ? "▾ " : "▸ ") + title;
            if (body.Visible)
                _openFolds.Add(title);
            else
                _openFolds.Remove(title);
        };
        box.AddChild(toggle);
        box.AddChild(body);
        return box;
    }

    /// <summary>最近一週結算後的存糧還夠吃幾週（還沒結算＝null）、是不是在挨餓。</summary>
    private (long? Weeks, bool Starving) FoodWeeks(int settlementId)
    {
        var ledger = _world.LatestWeek?.Settlements.FirstOrDefault(l => l.SettlementId == settlementId);
        long? weeks = ledger is { FoodConsumed: > 0 } week ? week.FoodClosing / week.FoodConsumed : null;
        return (weeks, _world.IsStarving(settlementId));
    }

    /// <summary>圖示數字列的一塊（滑鼠移上去看細節；<paramref name="alarm"/>＝紅底，例如挨餓）。</summary>
    private static Control Chip(string icon, string text, string tip, bool alarm)
    {
        var chip = new PanelContainer { TooltipText = tip, MouseFilter = MouseFilterEnum.Stop };
        chip.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = alarm ? new Color(0.86f, 0.62f, 0.52f) : new Color(0.90f, 0.84f, 0.70f), BorderColor = new Color(0.45f, 0.33f, 0.18f),
            BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
            CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4, CornerRadiusBottomLeft = 4, CornerRadiusBottomRight = 4,
            ContentMarginLeft = 6, ContentMarginRight = 8, ContentMarginTop = 2, ContentMarginBottom = 2
        });
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 4);
        if (PixelParts.Texture(icon) is { } texture)
            row.AddChild(new TextureRect
            {
                Texture = texture, CustomMinimumSize = new Vector2(20, 20), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = MouseFilterEnum.Ignore
            });
        var label = new Label { Text = text, MouseFilter = MouseFilterEnum.Ignore, VerticalAlignment = VerticalAlignment.Center };
        label.AddThemeFontSizeOverride("font_size", 15);
        label.AddThemeColorOverride("font_color", alarm ? new Color(0.36f, 0.04f, 0.02f) : TempDetailInk);
        row.AddChild(label);
        chip.AddChild(row);
        return chip;
    }

    /// <summary>第 08-64 章：聚落頁最上面的圖示數字（遺跡沒有）。</summary>
    private void FillSettlementChips(int settlementId)
    {
        if (_world.Sites.Settlements.FirstOrDefault(s => s.Id == settlementId) is not { IsRuin: false } site)
            return;
        var people = _world.SettlementPopulation(settlementId);
        var glance = DemoPlayerDetail.Glance(_world, site);
        string Tip(string key) => glance.FirstOrDefault(l => l.StartsWith(key, StringComparison.Ordinal)) is { } line ? line[key.Length..] : "";
        var (weeks, starving) = FoodWeeks(settlementId);
        var levy = DemoRealms.Army(people);
        var force = _world.CombatForceOf(settlementId);
        _detailChips.AddChild(Chip("ic_stat_01", $"人口 {N(people)}", Tip("【人口】"), false));
        _detailChips.AddChild(Chip("ic_stat_10", starving ? "挨餓" : weeks is { } w ? $"存糧 {w} 週" : "存糧 —",
            Tip("【糧食】") + (weeks is { } left ? $"\n最近一週結算後還夠吃 {left} 週" : ""), starving));
        _detailChips.AddChild(Chip("b12_ic_cat_military", $"兵力 {N(levy + force.Soldiers)}",
            force.Soldiers > 0 ? $"戰時徵兵 {N(levy)} 人、常備士兵 {N(force.Soldiers)} 人（{force.SoldierLevel} 級）" : $"戰時徵兵 {N(levy)} 人", false));
        if (_world.HoldingOf(settlementId) is { } holding)
            _detailChips.AddChild(Chip("b12_ic_cat_resource", $"建材 {N(holding.Wood + holding.Stone + holding.Iron)}",
                $"木 {N(holding.Wood)}、石 {N(holding.Stone)}、鐵 {N(holding.Iron)}", false));
        if (_world.IsPort(settlementId))
            _detailChips.AddChild(Chip("b12_ic_cat_transport", "港口", "有完好的港口：可以開航線、出海作戰", false));
        else if (_world.CanSail(settlementId))
            _detailChips.AddChild(Chip("b12_ic_cat_transport", "會造船", "靠海又會造船：出得了海，可以和海怪海戰", false));
        _detailChips.Visible = _detailChips.GetChildCount() > 0;
    }

    /// <summary>
    /// 第 08-64 章：勢力頁（點「勢力：…」、地圖上的勢力、圖例的勢力名）。同一個面板換成勢力頁，不另外疊視窗；
    /// 分頁：戰況（打仗時，先看這頁）、概況、聚落（表格：聚落、等級、人口、存糧、兵力，名字可以點）。「返回」回到原本的聚落。
    /// </summary>
    private void ShowRealmDetail(int realmId)
    {
        var top = _hexMap.Territory.RealmOf(realmId);
        if (_world.Sites.Settlements.FirstOrDefault(s => s.Id == top) is not { } capital)
            return;
        if (RealmTab(top) is not { } overview)
        {
            ShowDetailAt(capital.Column, capital.Row);
            return;
        }
        var keep = _detailRealm == top ? _detailTabs.CurrentTab : 0;
        if (!_detailOpen || _detailCell is null)
            _detailCell = (capital.Column, capital.Row);
        _detailRealm = top;
        _detailBelief = null;
        _detailFixed = false;
        ResetDetailPages();
        var pages = new List<(string Title, Control Body)>();
        if (WarSection(top) is { } war)
            pages.Add(("戰況", war));
        pages.Add(("概況", RealmOverview(top, overview.Lines))); // 第 08-89 章：紋章、等級章、數值小籤、圖示列
        pages.Add(("聚落", RealmTable(top)));
        ShowDetailPages(pages, keep);
        _detailTitle.Text = $"{TitledName(capital)}（勢力）";
        _detailShown = _detailTitle.Text;
        _detailBack.Visible = _detailCell != (capital.Column, capital.Row);
        SetTrackSubject(null);
        SetCrumbs(new List<(string, Action)> { ($"首都：{TitledName(capital)}", () => ShowDetailAt(capital.Column, capital.Row)) });
        if (!_detailOpen)
            PlayUi("ui_open");
        _detailOpen = true;
        ApplyHudLayout();
    }

    /// <summary>第 08-64 章：勢力轄下的聚落，一列一個（依隸屬樹縮排）：聚落、等級、人口、存糧、兵力。</summary>
    private Control RealmTable(int top)
    {
        var rows = new List<(int Id, int Depth)>();
        void Walk(int id, int depth)
        {
            if (depth > 12 || rows.Any(r => r.Id == id))
                return;
            rows.Add((id, depth));
            foreach (var vassal in _hexMap.Territory.VassalsOf(id))
                Walk(vassal, depth + 1);
        }
        Walk(top, 0);
        var most = rows.Select(r => _world.SettlementPopulation(r.Id)).DefaultIfEmpty(1L).Max();
        var grid = new GridContainer { Columns = 5, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        grid.AddThemeConstantOverride("h_separation", 14);
        grid.AddThemeConstantOverride("v_separation", 2);
        foreach (var heading in new[] { "聚落", "等級", "人口", "存糧", "兵力" })
        {
            var label = new Label { Text = heading };
            label.AddThemeColorOverride("font_color", TempWarInk);
            grid.AddChild(label);
        }
        foreach (var (id, depth) in rows)
        {
            if (_world.Sites.Settlements.FirstOrDefault(s => s.Id == id) is not { IsRuin: false } site)
                continue;
            var (column, row) = (site.Column, site.Row);
            var name = new Button
            {
                Text = new string('　', depth) + (depth > 0 ? "└ " : "") + TitledName(site), Flat = true, FocusMode = FocusModeEnum.None,
                Alignment = HorizontalAlignment.Left, TooltipText = "打開這個聚落"
            };
            name.Pressed += () =>
            {
                _hexMap.FocusCell(_world.Map.GetCell(column, row));
                ShowDetailAt(column, row);
            };
            grid.AddChild(name);
            grid.AddChild(new Label { Text = _hexMap.SettlementScale.TryGetValue(id, out var scale) ? DemoSettlementHistory.TierName(scale.Tier) : "" });
            var people = _world.SettlementPopulation(id);
            // 第 08-89 章：人口畫長條（比勢力裡最多人的聚落）、存糧前面一個糧食燈號。
            var peopleCell = new HBoxContainer();
            peopleCell.AddThemeConstantOverride("separation", 4);
            peopleCell.AddChild(new MiniBar { Value = people / (float)Math.Max(1L, most), BarColor = new Color(0.45f, 0.33f, 0.18f), CustomMinimumSize = new Vector2(44, 9) });
            peopleCell.AddChild(new Label { Text = N(people) });
            grid.AddChild(peopleCell);
            var (weeks, starving) = FoodWeeks(id);
            var foodCell = new HBoxContainer();
            foodCell.AddThemeConstantOverride("separation", 4);
            foodCell.AddChild(new ColorRect { Color = DemoHexMap.FoodStatusColor(_hexMap.FoodStatuses.TryGetValue(id, out var status) ? status : FoodStatus.Unsettled),
                CustomMinimumSize = new Vector2(10, 10), SizeFlagsVertical = SizeFlags.ShrinkCenter });
            var food = new Label { Text = starving ? "挨餓" : weeks is { } w ? $"{w} 週" : "—" };
            if (starving)
                food.AddThemeColorOverride("font_color", new Color(0.62f, 0.10f, 0.06f));
            foodCell.AddChild(food);
            grid.AddChild(foodCell);
            var force = _world.CombatForceOf(id);
            var levy = DemoRealms.Army(people);
            grid.AddChild(new Label
            {
                Text = N(levy + force.Soldiers), HorizontalAlignment = HorizontalAlignment.Right, MouseFilter = MouseFilterEnum.Stop,
                TooltipText = force.Soldiers > 0 ? $"戰時徵兵 {N(levy)} 人、常備士兵 {N(force.Soldiers)} 人（{force.SoldierLevel} 級）" : $"戰時徵兵 {N(levy)} 人"
            });
        }
        var page = Column();
        page.AddChild(grid);
        page.AddChild(WrapLabel("點聚落名字打開它的頁面。存糧＝最近一週結算後還夠吃幾週；兵力＝戰時徵兵＋常備士兵。"));
        return page;
    }
}
