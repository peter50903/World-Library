using Godot;
using System.Globalization;
using WorldSimulation.Core.World.Demo;

namespace WorldSimulation.GodotClient;

/// <summary>
/// 第 08-47 章（戰爭表現三章之三，參考 CK3 的戰爭視窗）：戰爭總覽——每場進行中的征服戰爭一塊：雙方與兵力、宣戰理由與目標、戰況、
/// 戰爭分數條與分項、會戰清單（野戰、圍城的地點、雙方死傷與勝負）、攻陷與佔領；下面是最近結束的戰爭（史書的那一段）。
/// 從功能列的「戰爭」、宣戰／攻陷／野戰的消息打開。只讀，不改世界。
/// </summary>
public partial class ObserverRoot
{
    private readonly VBoxContainer _warPage = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill };
    private int? _warWeek;

    /// <summary>【TEMP】戰爭視窗：最大寬高、每場最多列幾場會戰、列幾場最近結束的戰爭。</summary>
    private const float TempWarWindowWidth = 780f, TempWarWindowHeight = 640f;
    private const int TempWarBattleRows = 10, TempWarRecentEnded = 3;

    private void BuildWarPage() => AddModalPage("war", "戰爭", _warPage);

    /// <summary>視窗是羊皮紙底：標題用深紅褐（金色字在淺底上看不見）。</summary>
    private static readonly Color TempWarInk = new(0.42f, 0.14f, 0.08f);

    /// <summary>打開戰爭總覽（已經開著就只更新）。</summary>
    private void OpenWar()
    {
        if (_modalOpen != "war")
            ToggleModal("war");
        else
            RefreshWarWindow();
    }

    /// <summary>由 <see cref="Refresh"/> 呼叫：視窗開著、又過了一週就更新。</summary>
    private void RefreshWarIfOpen()
    {
        if (_modalOpen == "war" && _world.LatestWeek?.Week != _warWeek && !HoldingBusy())
            RefreshWarWindow();
    }

    private static string WarYear(int week) => DemoSettlementHistory.YearOfDay(Math.Max(1, week * 7)).ToString(CultureInfo.InvariantCulture);

    private Label WarLabel(string text, int size = 15, Color? color = null)
    {
        var label = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        label.AddThemeFontSizeOverride("font_size", size);
        if (color is { } c)
            label.AddThemeColorOverride("font_color", c);
        return label;
    }

    /// <summary>第 08-81 章：不換行的短字（放在橫排、小章裡；會換行的字在橫排裡會被擠成一字一行）。</summary>
    private static Label WarText(string text, int size, Color color)
    {
        var label = new Label { Text = text, VerticalAlignment = VerticalAlignment.Center };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        return label;
    }

    private void RefreshWarWindow()
    {
        _warWeek = _world.LatestWeek?.Week;
        foreach (var child in _warPage.GetChildren())
            child.QueueFree();
        var week = _world.CommittedWeeks;
        var reports = DemoWarReports.All(_world.SettlementEvents(), _world.Sites);
        var ongoing = reports.Where(r => r.EndWeek == 0).GroupBy(r => r.AttackerId).ToDictionary(g => g.Key, g => g.Last());
        var wars = _wars.OrderBy(w => w.StartWeek).ThenBy(w => w.AttackerId).ToList();
        _modalTitle.Text = wars.Count == 0 ? "戰爭" : $"戰爭（進行中 {wars.Count} 場）";
        if (wars.Count == 0)
            _warPage.AddChild(WarLabel("現在沒有進行中的征服戰爭。", 16));
        foreach (var w in wars)
            AddWarBlock(_warPage, w, ongoing.GetValueOrDefault(w.AttackerId), week);
        var ended = reports.Where(r => r.EndWeek > 0).TakeLast(TempWarRecentEnded).Reverse().ToList();
        if (ended.Count > 0)
        {
            _warPage.AddChild(new HSeparator());
            _warPage.AddChild(WarLabel("最近結束的戰爭", 18, TempWarInk));
            foreach (var r in ended)
                _warPage.AddChild(EndedWarRow(r)); // 第 08-81 章
        }
    }

    /// <summary>
    /// 第 08-81 章（使用者 2026-11-29：這一頁太醜了，都是文字，需要更多視覺化圖像化的表達；提案後「你直接做」）：每場戰爭一張卡片（參考 CK3 的戰爭視窗）——
    /// ① 對峙標頭：左右雙方紋章（框是勢力色），中間雙方名字與小章（戰爭種類、目標、第幾週）；② 戰爭分數量尺與各項來源的圖示小籤；
    /// ③ 兵力對比長條（死傷畫暗紅）；④ 戰程時間軸；⑤ 會戰與圍城小卡（圖示、地點、雙方死傷條、結果章）；⑥ 在地圖上看。
    /// </summary>
    private void AddWarBlock(Container parent, DemoWar w, DemoWarReport? report, int week)
    {
        var front = _hexMap.WarFronts.FirstOrDefault(f => f.Key == w.AttackerId);
        var attackerColor = _hexMap.PoliticalRealmColor(_hexMap.Territory.RealmOf(w.AttackerId));
        var defenderColor = _hexMap.PoliticalRealmColor(_hexMap.Territory.RealmOf(w.TargetId));
        var card = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        card.AddThemeStyleboxOverride("panel", ArtAssets.Track(new StyleBoxFlat
        {
            BgColor = new Color(0.98f, 0.94f, 0.84f, 0.75f), BorderColor = new Color(0.55f, 0.42f, 0.25f),
            BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
            CornerRadiusTopLeft = 5, CornerRadiusTopRight = 5, CornerRadiusBottomLeft = 5, CornerRadiusBottomRight = 5,
            ContentMarginLeft = 10, ContentMarginRight = 10, ContentMarginTop = 8, ContentMarginBottom = 8
        }));
        parent.AddChild(card);
        var block = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        block.AddThemeConstantOverride("separation", 6);
        card.AddChild(block);

        // ① 對峙標頭。
        var header = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        header.AddThemeConstantOverride("separation", 10);
        header.AddChild(WarShield(w.AttackerId, attackerColor));
        var middle = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        middle.AddThemeConstantOverride("separation", 4);
        var names = WarLabel($"{SiteName(w.AttackerId)}　⚔　{SiteName(w.DefenderId)}", 20, TempWarInk);
        names.HorizontalAlignment = HorizontalAlignment.Center;
        middle.AddChild(names);
        var chips = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, Alignment = FlowContainer.AlignmentMode.Center };
        chips.AddThemeConstantOverride("h_separation", 4);
        var holy = w.Cause.Contains("聖戰", StringComparison.Ordinal);
        chips.AddChild(Chip(holy ? "ic_stat_16" : "b11_sym_battle", holy ? "聖戰" : "征服戰爭", w.Cause.Length > 0 ? w.Cause : "征服戰爭", false));
        chips.AddChild(Chip("ic_stat_36", "目標：" + (w.WholeRealm ? $"整個{SiteName(w.DefenderId)}" : SiteName(w.TargetId)), "戰爭目標", false));
        chips.AddChild(Chip("ic_stat_35", $"第 {WarYear(w.StartWeek)} 年宣戰・已打 {Math.Max(0, week - w.StartWeek)} 週", "宣戰時間", false));
        middle.AddChild(chips);
        header.AddChild(middle);
        header.AddChild(WarShield(w.DefenderId, defenderColor));
        block.AddChild(header);

        // ② 戰爭分數量尺與來源。
        var score = DemoRealms.WarScore(w, week);
        static string Signed(int v) => v > 0 ? $"+{v}" : v.ToString(CultureInfo.InvariantCulture);
        var lead = score > 0 ? "攻方佔上風" : score < 0 ? "守方佔上風" : "勢均力敵";
        block.AddChild(WarLabel($"戰爭分數 {Signed(score)}（{lead}）", 15, TempWarInk));
        block.AddChild(new WarGauge
        {
            Score = score, Attacker = attackerColor, Defender = defenderColor,
            LoseScore = DemoRealms.TempLoseScore, TermsScore = DemoRealms.TempTermsScore
        });
        var (battle, occupy, time, holdings) = DemoRealms.WarScoreParts(w, week);
        var parts = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        parts.AddThemeConstantOverride("h_separation", 4);
        parts.AddChild(Chip("b11_sym_battle", $"會戰 {Signed(battle)}", "會戰：雙方累計死亡差", battle < 0));
        parts.AddChild(Chip("ic_stat_12", $"攻陷 {Signed(occupy)}", "攻陷戰爭目標", false));
        parts.AddChild(Chip("ic_stat_35", $"佔領時間 {Signed(time)}", "攻陷後每週加分", false));
        parts.AddChild(Chip("ic_stat_13", $"又佔 {w.Holdings.Count} 座 {Signed(holdings)}", "攻下目標後又佔領的聚落", false));
        block.AddChild(parts);

        // ③ 兵力對比。
        if (front is not null)
            block.AddChild(new WarForces
            {
                AttackArmy = front.AttackerArmy, DefendArmy = front.DefenderArmy, AttackLosses = w.AttackerLosses, DefendLosses = w.DefenderLosses,
                Attacker = attackerColor, Defender = defenderColor
            });

        // ④ 戰程時間軸。
        var status = _world.WarStatus(w);
        block.AddChild(WarTimeline(w, status, report));

        // ⑤ 會戰與圍城小卡。
        if (report is not null && report.Battles.Count > 0)
        {
            var list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            list.AddThemeConstantOverride("separation", 3);
            foreach (var b in report.Battles.Where(b => b.Field).Reverse().Take(TempWarBattleRows))
                list.AddChild(BattleCard(true, $"野戰・{b.Place}", $"第 {WarYear(b.Week)} 年", b.AttackerDeaths, b.DefenderDeaths, attackerColor, defenderColor));
            foreach (var g in report.Battles.Where(b => !b.Field).GroupBy(b => b.Besieged == 0 ? w.TargetId : b.Besieged))
                list.AddChild(BattleCard(false, $"圍城・{SiteName(g.Key)}",
                    $"第 {WarYear(g.Min(b => b.Week))}～{WarYear(g.Max(b => b.Week))} 年・{g.Count()} 週交戰" + (report.Occupations.Any(o => o.SettlementId == g.Key) ? "・已攻陷" : ""),
                    g.Sum(b => b.AttackerDeaths), g.Sum(b => b.DefenderDeaths), attackerColor, defenderColor));
            block.AddChild(list);
        }

        // ⑥ 在地圖上看。
        var look = new Button { Text = "在地圖上看戰況", FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
        var at = status.ArmyAt;
        look.Pressed += () =>
        {
            CloseModal();
            if (_world.Map.Contains(at.Column, at.Row))
                _hexMap.FocusCell(_world.Map.GetCell(at.Column, at.Row));
        };
        block.AddChild(look);
    }

    /// <summary>第 08-81 章：勢力紋章（框是勢力色）；沒有紋章時畫勢力色的盾形色塊與名字的第一個字。</summary>
    private Control WarShield(int settlementId, Color realmColor)
    {
        const float size = 64f;
        var frame = new PanelContainer { CustomMinimumSize = new Vector2(size + 8f, size + 8f), SizeFlagsVertical = SizeFlags.ShrinkCenter,
            TooltipText = SiteName(settlementId) };
        frame.AddThemeStyleboxOverride("panel", ArtAssets.Track(new StyleBoxFlat
        {
            BgColor = realmColor.Darkened(0.2f), BorderColor = realmColor.Lightened(0.15f),
            BorderWidthLeft = 3, BorderWidthRight = 3, BorderWidthTop = 3, BorderWidthBottom = 3,
            CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4, CornerRadiusBottomLeft = 30, CornerRadiusBottomRight = 30,
            ContentMarginLeft = 4, ContentMarginRight = 4, ContentMarginTop = 4, ContentMarginBottom = 4
        }));
        if (_world.Culture.MainCultureOf(settlementId) is { } culture && _hexMap.CultureEmblems.TryGetValue(culture, out var emblem)
            && Heraldry.Emblem(emblem, _hexMap.CultureColor(culture)) is { } shield)
            frame.AddChild(Picture(shield, size));
        else
        {
            var initial = new Label { Text = SiteName(settlementId)[..1], HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            initial.AddThemeFontSizeOverride("font_size", 30);
            initial.AddThemeColorOverride("font_color", new Color(0.98f, 0.94f, 0.84f));
            frame.AddChild(initial);
        }
        return frame;
    }

    /// <summary>第 08-81 章：戰程時間軸——宣戰 → 行軍 → 野戰 → 圍城 → 攻陷 → 議和；走過的實心、現在的金底、還沒到的空心。</summary>
    private Control WarTimeline(DemoWar w, DemoWarStatus status, DemoWarReport? report)
    {
        var fielded = report?.Battles.Any(b => b.Field) == true;
        var current = status.Stage switch
        {
            DemoWarStage.Marching => 1,
            DemoWarStage.Besieging => 3,
            _ => 4
        };
        var steps = new (string Text, bool Skipped)[]
        {
            ("宣戰", false), ("行軍", false), ("野戰", !fielded && current > 2), (status.Stage == DemoWarStage.Besieging && status.SiegeNeed > 0
                ? $"圍城 {Math.Min(status.SiegeDone, status.SiegeNeed)}/{status.SiegeNeed} 週" : "圍城", false),
            (w.Holdings.Count > 0 ? $"攻陷・佔 {1 + w.Holdings.Count} 座" : "攻陷", false), ("議和", false)
        };
        var row = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddThemeConstantOverride("h_separation", 2);
        for (var i = 0; i < steps.Length; i++)
        {
            if (i > 0)
                row.AddChild(WarText("→", 14, new Color(0.45f, 0.33f, 0.18f)));
            var done = i < current;
            var now = i == current;
            var step = new PanelContainer();
            step.AddThemeStyleboxOverride("panel", ArtAssets.Track(new StyleBoxFlat
            {
                BgColor = now ? new Color(0.95f, 0.78f, 0.30f) : done ? new Color(0.62f, 0.48f, 0.28f) : new Color(0f, 0f, 0f, 0f),
                BorderColor = new Color(0.45f, 0.33f, 0.18f),
                BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
                CornerRadiusTopLeft = 9, CornerRadiusTopRight = 9, CornerRadiusBottomLeft = 9, CornerRadiusBottomRight = 9,
                ContentMarginLeft = 8, ContentMarginRight = 8, ContentMarginTop = 1, ContentMarginBottom = 2
            }));
            var text = steps[i].Skipped ? $"（{steps[i].Text}）" : steps[i].Text;
            step.AddChild(WarText(text, 13, done ? new Color(0.98f, 0.94f, 0.84f) : TempWarInk));
            row.AddChild(step);
        }
        return row;
    }

    /// <summary>第 08-81 章：一場會戰或一座城的圍城——圖示、地點與時間、雙方死傷對比條、結果章。</summary>
    private Control BattleCard(bool field, string title, string when, long attackDeaths, long defendDeaths, Color attacker, Color defender)
    {
        var card = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        card.AddThemeStyleboxOverride("panel", ArtAssets.Track(new StyleBoxFlat
        {
            BgColor = new Color(0.90f, 0.84f, 0.70f, 0.6f), BorderColor = new Color(0.60f, 0.48f, 0.30f),
            BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
            CornerRadiusTopLeft = 3, CornerRadiusTopRight = 3, CornerRadiusBottomLeft = 3, CornerRadiusBottomRight = 3,
            ContentMarginLeft = 6, ContentMarginRight = 6, ContentMarginTop = 3, ContentMarginBottom = 3
        }));
        var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddThemeConstantOverride("separation", 8);
        card.AddChild(row);
        if (PixelParts.Texture(field ? "b11_sym_battle" : "ic_stat_12") is { } icon)
            row.AddChild(new TextureRect
            {
                Texture = icon, CustomMinimumSize = new Vector2(26, 26), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, SizeFlagsVertical = SizeFlags.ShrinkCenter
            });
        var text = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        text.AddThemeConstantOverride("separation", 0);
        text.AddChild(WarText(title, 14, TempWarInk));
        text.AddChild(WarText(when, 12, new Color(0.40f, 0.32f, 0.22f)));
        row.AddChild(text);
        // 雙方死傷條：左攻方、右守方，長度依死傷。
        var total = Math.Max(1L, attackDeaths + defendDeaths);
        var bars = new VBoxContainer { CustomMinimumSize = new Vector2(150, 0), SizeFlagsVertical = SizeFlags.ShrinkCenter };
        bars.AddThemeConstantOverride("separation", 1);
        var strip = new HBoxContainer { CustomMinimumSize = new Vector2(150, 8) };
        strip.AddThemeConstantOverride("separation", 0);
        strip.AddChild(new ColorRect { Color = attacker, SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsStretchRatio = Math.Max(0.02f, attackDeaths / (float)total) });
        strip.AddChild(new ColorRect { Color = defender, SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsStretchRatio = Math.Max(0.02f, defendDeaths / (float)total) });
        bars.AddChild(strip);
        bars.AddChild(WarText($"死 {attackDeaths} 對 {defendDeaths}", 12, new Color(0.40f, 0.32f, 0.22f)));
        row.AddChild(bars);
        var result = attackDeaths < defendDeaths ? "攻方勝" : attackDeaths == defendDeaths ? "不分勝負" : "守方勝";
        bool? good = attackDeaths < defendDeaths ? true : attackDeaths == defendDeaths ? null : false;
        var stamp = new PanelContainer { SizeFlagsVertical = SizeFlags.ShrinkCenter };
        stamp.AddThemeStyleboxOverride("panel", ArtAssets.Track(new StyleBoxFlat
        {
            BgColor = good switch { true => attacker.Darkened(0.2f), false => defender.Darkened(0.2f), _ => new Color(0.55f, 0.50f, 0.42f) },
            CornerRadiusTopLeft = 3, CornerRadiusTopRight = 3, CornerRadiusBottomLeft = 3, CornerRadiusBottomRight = 3,
            ContentMarginLeft = 6, ContentMarginRight = 6, ContentMarginTop = 1, ContentMarginBottom = 2
        }));
        stamp.AddChild(WarText(result, 13, new Color(0.98f, 0.95f, 0.88f)));
        row.AddChild(stamp);
        return card;
    }

    /// <summary>第 08-81 章：最近結束的戰爭一列——雙方色塊、結果章、年份、死傷；點一下展開史書那一段。</summary>
    private Control EndedWarRow(DemoWarReport r)
    {
        var box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddThemeConstantOverride("separation", 6);
        box.AddChild(row);
        var attacker = _hexMap.PoliticalRealmColor(_hexMap.Territory.RealmOf(r.AttackerId));
        var defender = _hexMap.PoliticalRealmColor(_hexMap.Territory.RealmOf(r.TargetId));
        row.AddChild(new ColorRect { Color = attacker, CustomMinimumSize = new Vector2(12, 12), SizeFlagsVertical = SizeFlags.ShrinkCenter });
        row.AddChild(WarText($"{SiteName(r.AttackerId)} → {SiteName(r.TargetId)}", 14, TempWarInk));
        row.AddChild(new ColorRect { Color = defender, CustomMinimumSize = new Vector2(12, 12), SizeFlagsVertical = SizeFlags.ShrinkCenter });
        var outcome = r.Won ? "征服" : r.EndText.Contains("敗退", StringComparison.Ordinal) || r.EndText.Contains("擊潰", StringComparison.Ordinal) ? "敗退"
            : r.EndText.Contains("撤兵", StringComparison.Ordinal) || r.EndText.Contains("收兵", StringComparison.Ordinal) ? "撤兵" : "白和平";
        row.AddChild(Chip(r.Won ? "b11_sym_battle" : "ic_stat_36", outcome, r.EndText, !r.Won));
        var years = WarText($"第 {WarYear(r.StartWeek)}～{WarYear(r.EndWeek)} 年｜死 {r.AttackerDeaths} 對 {r.DefenderDeaths}", 13, new Color(0.40f, 0.32f, 0.22f));
        years.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(years);
        var story = WarLabel(r.EndText + "。" + DemoWarReports.Story(r, SiteName), 13);
        story.Visible = false;
        box.AddChild(story);
        var more = new Button { Text = "經過", Flat = true, FocusMode = FocusModeEnum.None };
        more.Pressed += () => story.Visible = !story.Visible;
        row.AddChild(more);
        return box;
    }

    /// <summary>
    /// 第 08-52 章（試玩回饋 2026-11-26 之 2：看不到戰況，點選時只會出現勢力資訊）：這個聚落的勢力正在打的征服戰爭
    /// （攻方、守方或目標是它），每場一塊，跟戰爭總覽同一套內容；沒有戰爭＝null。
    /// </summary>
    private Control? WarSection(int settlementId)
    {
        if (_wars.Count == 0)
            return null;
        var top = _hexMap.Territory.RealmOf(settlementId);
        var mine = _wars.Where(w => w.TargetId == settlementId || w.AttackerId == settlementId || w.DefenderId == settlementId
            || _hexMap.Territory.RealmOf(w.AttackerId) == top || _hexMap.Territory.RealmOf(w.DefenderId) == top).ToList();
        if (mine.Count == 0)
            return null;
        var reports = DemoWarReports.All(_world.SettlementEvents(), _world.Sites).Where(r => r.EndWeek == 0)
            .GroupBy(r => r.AttackerId).ToDictionary(g => g.Key, g => g.Last());
        var box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        foreach (var w in mine)
            AddWarBlock(box, w, reports.GetValueOrDefault(w.AttackerId), _world.CommittedWeeks);
        return box;
    }

    /// <summary>第 08-52 章：在地圖上點到軍隊、圍城、比分條時，左邊的詳情直接換成這場戰爭的戰況（不另開視窗）。</summary>
    private void ShowWarDetail(int key)
    {
        if (key < 0)
        {
            // 獨立戰爭、內戰：開叛離的聚落（現況寫著戰爭）。
            if (_world.Sites.Settlements.FirstOrDefault(s => s.Id == -key) is { } rebel)
                ShowDetailAt(rebel.Column, rebel.Row);
            return;
        }
        if (_wars.FirstOrDefault(w => w.AttackerId == key) is not { } war
            || _world.Sites.Settlements.FirstOrDefault(s => s.Id == war.TargetId) is not { } target)
        {
            OpenWar();
            return;
        }
        ShowDetailAt(target.Column, target.Row);
        SelectDetailTab("戰況");
    }

    /// <summary>第 08-47 章冒煙測試：打開戰爭視窗、有內容、關掉；世界不變（由呼叫端檢查）。</summary>
    private void VerifyWarSmoke(Action<string> fail)
    {
        OpenWar();
        if (_modalOpen != "war")
            fail("戰爭視窗打不開。");
        RefreshWarWindow();
        if (_warPage.GetChildCount() == 0)
            fail("戰爭視窗是空的。");
        CloseModal();
    }
}
