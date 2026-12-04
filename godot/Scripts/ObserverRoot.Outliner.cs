using System.Globalization;
using Godot;
using WorldSimulation.Core.World.Demo;

namespace WorldSimulation.GodotClient;

/// <summary>
/// 第 05 章 b2：右側關注清單（十字軍之王 3 大綱清單式）。預設顯示聚落清單（名稱、人口、糧食狀況，依人口排序），
/// 點一列→地圖置中、框出該聚落並開左側詳情（Core 點格查詢）。原「世界控制台」改為同位置的第二個分頁，
/// 由頂部兩顆按鈕切換；再按目前分頁的按鈕就收合。只讀 Core，不改世界。
/// </summary>
public partial class ObserverRoot
{
    private enum RightView
    {
        None,
        Outliner,
        Console,
        Chronicle, // 第 08-10b 章：編年史
        Saga // 第 05-1 章：史書
    }

    private RightView _rightView = RightView.Outliner;
    private PanelContainer _outlinerPanel = null!;
    private Label _outlinerTitle = null!;
    private Label _overviewText = null!;
    private VBoxContainer _outlinerRows = null!;
    private Button _outlinerToggle = null!;
    private readonly List<(int SettlementId, Button Row, Control Line)> _outlinerButtons = new();
    private List<bool> _outlinerRuins = new();
    private string _outlinerSignature = string.Empty;

    private void BuildOutliner()
    {
        _outlinerPanel = new PanelContainer();
        Skin(_outlinerPanel);
        _hud.AddChild(_outlinerPanel);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 6);
        _outlinerPanel.AddChild(column);
        // 第 08-2 章：世界總覽（人口、村莊、遷徙、年齡結構、糧食、今年生死；Core DemoWorldOverview）。
        var overviewTitle = new Label { Text = "世界總覽", MouseFilter = MouseFilterEnum.Pass };
        overviewTitle.AddThemeFontSizeOverride("font_size", 20);
        column.AddChild(overviewTitle);
        _overviewText = new Label
        {
            TooltipText = "世界總覽：資料來自已提交的世界狀態與週報（今年＝目前這一年，進行中）",
            MouseFilter = MouseFilterEnum.Pass,
            ClipText = true
        };
        column.AddChild(_overviewText);
        // 第 08-84 章：整段總覽文字收起來（滑鼠移到數值卡片上看），畫面上放圖示數值卡片。
        _overviewText.Visible = false;
        BuildOverviewTiles(column, column.GetChildCount());
        column.AddChild(new HSeparator());
        BuildTrackedSection(column); // 第 08-18i 章：追蹤清單
        // 不放會自動換行的說明文字：換行標籤在面板寬度定案前會撐高最小高度，讓面板超出視窗。
        _outlinerTitle = new Label
        {
            TooltipText = "點一列：地圖置中並開詳情。色塊＝糧食狀況（依最近一週聚落帳）。",
            MouseFilter = MouseFilterEnum.Pass,
            ClipText = true
        };
        _outlinerTitle.AddThemeFontSizeOverride("font_size", 18);
        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        column.AddChild(scroll);
        // 第 08-84 章：捲動區裡先是可收合的分區（勢力、地下城威脅、聖地），再是聚落清單。
        var content = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        content.AddThemeConstantOverride("separation", 4);
        scroll.AddChild(content);
        _outlineSections = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _outlineSections.AddThemeConstantOverride("separation", 1);
        content.AddChild(_outlineSections);
        content.AddChild(_outlinerTitle);
        _outlinerRows = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _outlinerRows.AddThemeConstantOverride("separation", 4);
        content.AddChild(_outlinerRows);
    }

    /// <summary>
    /// 聚落依人口由多到少（同人口依 ID）；第 08-11 章：有人的聚落在前、遺跡另成一段在後。每次刷新只在內容有變時重建列。
    /// </summary>
    private IReadOnlyList<(int Id, string Name, long Population, FoodStatus Food)> OutlinerEntries()
        => _world.Sites.Settlements
            .Where(s => !_hexMap.FadedRuins.Contains(s.Id)) // 第 08-11 章：已消失的遺跡不列
            .Select(s => (s.Id, Name: DemoSettlementHistory.TitledName(s, _world.ChronicleOf(s.Id).Tier), _world.SettlementPopulation(s.Id),
                _hexMap.FoodStatuses.TryGetValue(s.Id, out var food) ? food : FoodStatus.Unsettled, s.IsRuin))
            .OrderBy(e => e.IsRuin)
            .ThenByDescending(e => e.Item3)
            .ThenBy(e => e.Id)
            .Select(e => (e.Id, e.Name, e.Item3, e.Item4))
            .ToList();

    private readonly List<Control> _outlinerExtras = new();

    private void RefreshOutliner()
    {
        if (_outlinerRows is null)
            return;
        var overviewText = OverviewText();
        if (_overviewText.Text != overviewText)
            _overviewText.Text = overviewText;
        RefreshOverviewTiles(overviewText); // 第 08-84 章
        RefreshOutlineSections();
        Part("O_Overview"); // 第 08-52 章：清單拆開量
        var entries = OutlinerEntries();
        var signature = string.Join("|", entries.Select(e => $"{e.Id},{e.Population},{e.Food}"));
        if (signature == _outlinerSignature)
            return;
        _outlinerSignature = signature;
        var living = entries.Count(e => !IsRuin(e.Id));
        _outlinerTitle.Text = string.Create(CultureInfo.InvariantCulture, $"有人的聚落（{living}）");
        // 第 09-3 章（Godot 論壇：重複建立、刪除節點很貴，盡量重用）：聚落與順序沒變時只改文字與色塊，不重建每一列。
        var ruinNow = entries.Select(e => IsRuin(e.Id)).ToList();
        // 依人口排序，每週順序都會變：列依位置重用，點擊時讀列上記的聚落編號。
        if (_outlinerButtons.Count == entries.Count && _outlinerRuins.SequenceEqual(ruinNow))
        {
            var ink = ArtAssets.Texture(ArtAssets.UiPanelFrame) is not null;
            for (var i = 0; i < entries.Count; i++)
            {
                var (entry, (_, row, line)) = (entries[i], _outlinerButtons[i]);
                _outlinerButtons[i] = (entry.Id, row, line);
                row.SetMeta("settlement", entry.Id);
                row.TooltipText = $"聚落 #{entry.Id}：點一下地圖置中並開詳情";
                if (line.GetChild(0) is ColorRect swatch)
                    swatch.Color = DemoHexMap.FoodStatusColor(entry.Food);
                var text = ruinNow[i] ? entry.Name : string.Create(CultureInfo.InvariantCulture, $"{entry.Name}　人口 {entry.Population}");
                if (row.Text != text)
                    row.Text = text;
                if (line.GetChildCount() > 2 && line.GetChild(2) is MiniBar reused)
                    reused.Value = PopulationShare(entries, entry.Population); // 第 08-84 章
                if (ink)
                {
                    // 第 08-52 章：顏色沒變就不再設（每設一次主題覆寫，整列都要重新排版）。
                    var color = entry.Food == FoodStatus.Starving ? new Color(0.70f, 0.12f, 0.10f) : TempInk;
                    if (!row.HasThemeColorOverride("font_color") || row.GetThemeColor("font_color") != color)
                        foreach (var state in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color" })
                            row.AddThemeColorOverride(state, color);
                }
            }
            Part("O_Rows");
            return;
        }
        _outlinerRuins = ruinNow;
        foreach (var extra in _outlinerExtras)
        {
            _outlinerRows.RemoveChild(extra);
            extra.QueueFree();
        }
        _outlinerExtras.Clear();

        foreach (var (_, _, line) in _outlinerButtons)
        {
            _outlinerRows.RemoveChild(line);
            line.QueueFree();
        }
        _outlinerButtons.Clear();
        foreach (var entry in entries)
        {
            var ruin = IsRuin(entry.Id);
            if (ruin && !_outlinerExtras.Any())
            {
                // 第 08-11 章：遺跡另成一段（試玩回饋 4）。
                _outlinerRows.AddChild(new HSeparator());
                var heading = new Label { Text = string.Create(CultureInfo.InvariantCulture, $"遺跡（{entries.Count - living}）") };
                heading.AddThemeFontSizeOverride("font_size", 18);
                _outlinerRows.AddChild(heading);
                _outlinerExtras.Add((Control)_outlinerRows.GetChild(_outlinerRows.GetChildCount() - 2));
                _outlinerExtras.Add(heading);
            }
            var line = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            line.AddThemeConstantOverride("separation", 6);
            // 糧食狀況色塊（與地圖糧食模式同一組配色）。
            line.AddChild(new ColorRect
            {
                Color = DemoHexMap.FoodStatusColor(entry.Food),
                CustomMinimumSize = new Vector2(14, 14),
                SizeFlagsVertical = SizeFlags.ShrinkCenter,
                MouseFilter = MouseFilterEnum.Ignore
            });
            var row = new Button
            {
                Flat = true,
                Text = ruin ? entry.Name : string.Create(CultureInfo.InvariantCulture,
                    $"{entry.Name}　人口 {entry.Population}"), // 試玩回饋 2026-11-08 之 3：糧食狀況看左邊的色塊就好
                Alignment = HorizontalAlignment.Left,
                TooltipText = $"聚落 #{entry.Id}：點一下地圖置中並開詳情",
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                ClipText = true
            };
            // 羊皮紙面板上用墨色字，飢餓用紅字；沒有面板素材時（深色底）沿用預設字色。
            if (ArtAssets.Texture(ArtAssets.UiPanelFrame) is not null)
            {
                var ink = entry.Food == FoodStatus.Starving ? new Color(0.70f, 0.12f, 0.10f) : TempInk;
                foreach (var state in new[] { "font_color", "font_hover_color", "font_pressed_color", "font_focus_color" })
                    row.AddThemeColorOverride(state, ink);
            }
            if (ruin)
                line.Modulate = new Color(1, 1, 1, 0.6f);
            row.SetMeta("settlement", entry.Id);
            row.Pressed += () =>
            {
                FocusSettlement(row.GetMeta("settlement").AsInt32()); // 第 09-3 章：列會重用，編號記在列上
                CollapseRightForDetail(); // 第 08-18i 章（GPT 試玩回饋 02）
            };
            row.Pressed += PlayClick;
            line.AddChild(row);
            // 第 08-84 章：人口長條（比最多人的聚落）。
            line.AddChild(new MiniBar { Value = PopulationShare(entries, entry.Population), BarColor = new Color(0.45f, 0.33f, 0.18f), Visible = !ruin });
            _outlinerRows.AddChild(line);
            _outlinerButtons.Add((entry.Id, row, line));
        }
    }

    private static float PopulationShare(IReadOnlyList<(int Id, string Name, long Population, FoodStatus Food)> entries, long population)
        => population / (float)Math.Max(1L, entries.Count == 0 ? 1L : entries.Max(e => e.Population));

    private bool IsRuin(int settlementId) => _world.Sites.Settlements.Any(s => s.Id == settlementId && s.IsRuin);

    /// <summary>第 08-2 章：世界總覽文字（Core 共用列）。</summary>
    private string OverviewText()
    {
        // 世界狀態只在週結算時改變：同一世界、同一週、同一年就沿用上次的文字（快轉時不重算整份年帳）。
        var daysPerYear = _calendar?.DaysPerYear ?? 365;
        var week = _world.LatestWeek?.Week ?? 0;
        var year = Math.Max(0, _world.Snapshot().DaysElapsed - 1) / daysPerYear;
        if (_overviewKey is { } cached && ReferenceEquals(cached.World, _world) && cached.Week == week && cached.Year == year && cached.Debug == _showDebugInfo)
            return _overviewCache;
        _overviewKey = (_world, week, year, _showDebugInfo);
        // 試玩回饋 2026-11-08 之 3：玩家只看精簡的概況；詳細數字只在開發資訊開啟時。
        var overview = DemoWorldOverview.Of(_world, daysPerYear);
        _overviewCache = string.Join("\n", _showDebugInfo ? overview.Lines() : overview.PlayerLines());
        return _overviewCache;
    }

    private (WorldSimulation.Core.World.DemoObserverWorld World, int Week, int Year, bool Debug)? _overviewKey;
    private string _overviewCache = string.Empty;

    private void FocusSettlement(int settlementId)
    {
        var settlement = _world.Sites.Settlements.FirstOrDefault(s => s.Id == settlementId);
        if (settlement is null)
            return; // 清單比世界舊一拍（例如剛讀檔）時不做事。
        var cell = _world.Map.GetCell(settlement.Column, settlement.Row);
        OnCellSelected(cell); // 第 08-110 章：先開詳情，定位才知道左邊被詳情蓋住
        _hexMap.FocusCell(cell);
    }

    /// <summary>
    /// 第 08-18i 章（GPT 試玩回饋 02：左右兩個大面板把地圖夾在中間）：從右側清單打開詳情時，右側面板先收起來，
    /// 關掉詳情時再打開（中途自己按過右側分頁就不再自動恢復）。
    /// </summary>
    private void CollapseRightForDetail()
    {
        if (_rightView == RightView.None || !_detailOpen)
            return;
        _restoreRight = _rightView;
        _rightView = RightView.None;
        ApplyHudLayout();
    }

    private RightView? _restoreRight;

    /// <summary>關掉詳情時恢復被自動收起的右側面板。</summary>
    private void RestoreRightAfterDetail()
    {
        if (_restoreRight is not { } view || _rightView != RightView.None)
        {
            _restoreRight = null;
            return;
        }
        _restoreRight = null;
        _rightView = view;
        ApplyHudLayout();
        RefreshStalePanels(); // 第 08-21 章
    }

    /// <summary>頂部「聚落清單」「世界控制台」：按另一個就切換，按目前這個就收合。</summary>
    private void SetRightView(RightView view)
    {
        _restoreRight = null;
        _rightView = _rightView == view ? RightView.None : view;
        ApplyHudLayout();
        RefreshStalePanels(); // 第 08-21 章：延後的清單更新
        RefreshChronicle(); // 第 08-10b 章：切到編年史時立刻依目前世界重算。
        RefreshSaga(); // 第 05-1 章
    }

    /// <summary>第 05 章 b2 冒煙：清單預設開、排序與 Core 一致、點列＝地圖置中＋Core 點格查詢，分頁切換與收合。</summary>
    private string VerifyOutlinerSmoke(Action<string> fail)
    {
        if (_rightView != RightView.Outliner || !_outlinerPanel.Visible || _consolePanel.Visible)
            fail("settlement outliner is not the default right panel.");
        RefreshOutliner();
        if (_overviewText.Text != OverviewText() || !_overviewText.Text.Contains("世界人口", StringComparison.Ordinal))
            fail("world overview does not show Core's overview lines.");
        var expected = OutlinerEntries();
        if (_outlinerButtons.Count != _world.Sites.Settlements.Count(s => !_hexMap.FadedRuins.Contains(s.Id))
            || !_outlinerButtons.Select(b => b.SettlementId).SequenceEqual(expected.Select(e => e.Id))
            || expected.Zip(expected.Skip(1)).Any(p => p.First.Population < p.Second.Population))
            fail("outliner rows are not Core's settlements sorted by population.");

        var (topId, topRow, _) = _outlinerButtons[0];
        topRow.EmitSignal(BaseButton.SignalName.Pressed);
        var top = _world.Sites.Settlements.First(s => s.Id == topId);
        if (!_detailPanel.Visible || _detailShown != _world.PlayerDetail(top.Column, top.Row).Text
            || _hexMap.Highlight != (top.Column, top.Row))
            fail("clicking an outliner row did not focus the map and open Core's cell query.");
        HideDetail();

        _consoleToggle.EmitSignal(BaseButton.SignalName.Pressed);
        if (_rightView != RightView.Console || !_consolePanel.Visible || _outlinerPanel.Visible)
            fail("console tab did not replace the outliner.");
        _consoleToggle.EmitSignal(BaseButton.SignalName.Pressed);
        if (_consolePanel.Visible || _outlinerPanel.Visible)
            fail("pressing the active tab did not collapse the right panel.");
        _outlinerToggle.EmitSignal(BaseButton.SignalName.Pressed);
        if (!_outlinerPanel.Visible)
            fail("outliner did not reopen.");
        return $"Outliner={_outlinerButtons.Count}";
    }
}
