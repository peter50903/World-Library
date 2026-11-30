using Godot;
using WorldSimulation.Core.World.Demo;

namespace WorldSimulation.GodotClient;

/// <summary>
/// 第 08-18i 章（GPT 試玩回饋 08：重大事件被日常紀錄夾住；參考 RimWorld 的事件信件）：
/// 播放中發生重大事件時，地圖右上角跳出一張小通知（圖示＋一句話），點一下定位並打開那個聚落，右鍵關掉；
/// 每張停留 <see cref="TempLetterSeconds"/> 秒（真實時間）後自動消失，最多疊 <see cref="TempMaxLetters"/> 張（新的在上）。
/// 讀檔、換世界時已經發生的事件不跳。不自動暫停（自動暫停仍在開發資訊）。只改介面。
/// </summary>
public partial class ObserverRoot
{
    /// <summary>【TEMP】通知停留秒數、最多幾張、寬度。</summary>
    /// <summary>
    /// 【TEMP】第 08-52 章（試玩回饋 2026-11-26 之 5：右上角的資訊一直卡著不會消失）：通知 8 秒後自己淡出消失（最後 2 秒淡出；滑鼠停在上面時不消失），
    /// 同時最多 3 封；一次來太多時只留最重要的 3 封（壞消息優先、新的優先）。原本 25 秒、5 封，而且只在畫面更新時才收，暫停時永遠不會消失。
    /// </summary>
    private const double TempLetterSeconds = 8, TempLetterFadeSeconds = 2;
    private const int TempMaxLetters = 3;
    private const float TempLetterWidth = 300f;

    private VBoxContainer? _letters;
    private long _letterWatermark;
    private readonly List<(Button Button, double Born)> _letterCards = new();
    private readonly System.Diagnostics.Stopwatch _letterClock = System.Diagnostics.Stopwatch.StartNew();

    private void BuildLetters()
    {
        _letters = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _letters.AddThemeConstantOverride("separation", 4);
        _hud.AddChild(_letters);
        // 第 08-39 章（試玩回饋 2026-11-19 之 5：右上角的通知擋住視窗的關閉鈕）：通知放在疊加視窗底下——
        // 視窗打開時被遮罩蓋住（變暗、點不到），不會擋住視窗右上角的 ✕。
        if (_modalBackdrop is not null)
            _hud.MoveChild(_letters, _modalBackdrop.GetIndex());
        ResetLetters();
    }

    /// <summary>換世界：清掉通知，已有的事件都算看過。</summary>
    private void ResetLetters()
    {
        _letterWatermark = _world.EventHistory.LastEventId;
        foreach (var (button, _) in _letterCards)
            button.QueueFree();
        _letterCards.Clear();
    }

    /// <summary>由 <see cref="ApplyHudLayout"/> 呼叫：放在右側面板左邊（面板收起時貼右邊），頂部列下面。</summary>
    private void PlaceLetters(HudFrame frame)
    {
        if (_letters is null)
            return;
        var right = _rightView != RightView.None ? frame.Console.X - 8 : (int)_hud.Size.X - 8;
        _letters.Position = new Vector2(right - TempLetterWidth, frame.TopBar.Y + frame.TopBar.Height + 8);
        _letters.Size = new Vector2(TempLetterWidth, 10);
    }

    /// <summary>這筆事件要不要跳通知；要的話回傳（圖示、一句話、是不是壞消息）。</summary>
    private static (string Icon, string Text, bool Bad)? LetterOf(DemoSettlementEvent e) => e.Kind switch
    {
        DemoSettlementEventKind.SettlementRuined => ("☠", $"{e.SettlementName}成為遺跡", true),
        DemoSettlementEventKind.Earthquake or DemoSettlementEventKind.Tornado or DemoSettlementEventKind.Meteorite or DemoSettlementEventKind.Flood
            => ("⚡", $"{DemoDisasters.Name(e.Kind)}襲擊{e.SettlementName}" + (e.Count > 0 ? $"，{e.Count} 人罹難" : ""), true),
        DemoSettlementEventKind.MonsterRaid when e.Count >= TempLetterRaidDeaths => ("⚔", $"怪物襲擊{e.SettlementName}，{e.Count} 人死亡", true),
        DemoSettlementEventKind.DungeonAppeared => ("⚔", $"{e.SettlementName}附近出現了地下城", true),
        DemoSettlementEventKind.MonsterSwarm => ("☠", DemoPlayerDetail.Clean(e.Cause), true), // 第 12-2h 章：獸潮
        DemoSettlementEventKind.SwarmSetOut => ("☠", DemoPlayerDetail.Clean(e.Cause), true), // 第 08-51 章：獸潮出巢的預警
        DemoSettlementEventKind.ExpeditionSetOut => ("⚔", DemoPlayerDetail.Clean(e.Cause), false), // 第 08-80 章：遠征出發也通知
        DemoSettlementEventKind.DungeonCleared => ("★", DemoPlayerDetail.Clean(e.Cause), false), // 第 08-51 章：地下城被殺光
        DemoSettlementEventKind.SecessionArmed => ("⚔", DemoPlayerDetail.Clean(e.Cause), true),
        DemoSettlementEventKind.SecessionPeaceful => ("✊", DemoPlayerDetail.Clean(e.Cause), false),
        DemoSettlementEventKind.WarDeclared => ("⚔", DemoPlayerDetail.Clean(e.Cause), true), // 第 08-19e 章
        DemoSettlementEventKind.Conquered => ("⚔", DemoPlayerDetail.Clean(e.Cause), true),
        DemoSettlementEventKind.Occupied => ("🏰", DemoPlayerDetail.Clean(e.Cause), true), // 第 08-22a 章：攻陷
        DemoSettlementEventKind.CivilWar => ("⚔", DemoPlayerDetail.Clean(e.Cause), true), // 第 08-19f 章
        DemoSettlementEventKind.ConquestBattle when e.Cause.StartsWith("野戰", StringComparison.Ordinal) && e.Cause.Contains("守軍出城", StringComparison.Ordinal)
            => ("⚔", DemoPlayerDetail.Clean(e.Cause), true), // 第 08-47 章：野戰
        DemoSettlementEventKind.Usurped => ("★", DemoPlayerDetail.Clean(e.Cause), true),
        DemoSettlementEventKind.Succession => ("★", $"{e.SettlementName}：{DemoPlayerDetail.Clean(e.Cause)}", false),
        DemoSettlementEventKind.Independence when !e.Cause.StartsWith("隨", StringComparison.Ordinal) => ("★", DemoPlayerDetail.Clean(e.Cause), false),
        DemoSettlementEventKind.EraBegan => ("★", DemoKnowledge.MilestoneName((DemoEra)e.Count), false),
        DemoSettlementEventKind.CultureSplit or DemoSettlementEventKind.FaithFounded or DemoSettlementEventKind.FaithSchism => ("✦", $"{e.SettlementName}{DemoPlayerDetail.Clean(e.Cause)}", false),
        DemoSettlementEventKind.StarvationDeath when e.Count >= TempLetterStarved => ("☠", $"{e.SettlementName}有 {e.Count} 人餓死", true),
        _ => null
    };

    /// <summary>第 08-90 章：通知的字元圖示換成美術圖示（缺素材＝null，照舊用字元）。</summary>
    private static Texture2D? LetterPicture(string icon) => PixelParts.Texture(icon switch
    {
        "⚔" => "b11_sym_battle",
        "☠" => "ic_stat_33",
        "⚡" => "ic_stat_31",
        "★" => "ic_stat_23",
        "✦" => "ic_stat_16",
        "🏰" => "ic_stat_12",
        "✊" => "ic_stat_13",
        _ => "ic_stat_36"
    });

    /// <summary>第 08-90 章：通知左框的顏色（戰爭紅、怪物暗紅、天災橙、信仰紫、好消息金）。</summary>
    private static Color LetterEdge(string icon) => icon switch
    {
        "⚔" or "🏰" => new Color(0.90f, 0.30f, 0.18f),
        "☠" => new Color(0.65f, 0.10f, 0.12f),
        "⚡" => new Color(0.95f, 0.55f, 0.15f),
        "✦" => new Color(0.65f, 0.40f, 0.85f),
        _ => TempGold
    };

    /// <summary>【TEMP】怪物襲擊死幾人以上、一週餓死幾人以上才跳通知（太小的事不打擾）。</summary>
    private const long TempLetterRaidDeaths = 3, TempLetterStarved = 5;

    /// <summary>每次刷新：新事件裡值得通知的跳出來；過期的收掉。</summary>
    private void RefreshLetters()
    {
        if (_letters is null)
            return;
        var now = _letterClock.Elapsed.TotalSeconds;
        ExpireLetters();
        var latest = _world.EventHistory.LastEventId;
        if (latest <= _letterWatermark)
            return;
        var fresh = _world.WeekReports().Where(w => w.Week >= _world.CommittedWeeks - 2).SelectMany(w => w.Events)
            .Where(e => e.EventId > _letterWatermark).OrderBy(e => e.EventId).ToList();
        _letterWatermark = latest;
        // 第 08-52 章：一次來太多時只留最重要的幾封（壞消息優先、新的優先），舊的照原順序顯示。
        var picked = fresh.Select(e => (Event: e, Letter: LetterOf(e))).Where(x => x.Letter is not null)
            .OrderByDescending(x => x.Letter!.Value.Bad).ThenByDescending(x => x.Event.EventId).Take(TempMaxLetters)
            .OrderBy(x => x.Event.EventId).ToList();
        foreach (var (e, letter) in picked)
            AddLetter(e, letter!.Value.Icon, letter.Value.Text, letter.Value.Bad, now);
    }

    /// <summary>
    /// 第 08-52 章：每幀由 <see cref="_Process"/> 呼叫——到時間的通知淡出、收掉（暫停時也會消失）；滑鼠停在上面的那封重新計時。
    /// </summary>
    private void ExpireLetters()
    {
        if (_letterCards.Count == 0)
            return;
        var now = _letterClock.Elapsed.TotalSeconds;
        var mouse = GetViewport().GetMousePosition();
        for (var i = _letterCards.Count - 1; i >= 0; i--)
        {
            var (button, born) = _letterCards[i];
            if (!IsInstanceValid(button))
            {
                _letterCards.RemoveAt(i);
                continue;
            }
            if (button.IsVisibleInTree() && button.GetGlobalRect().HasPoint(mouse))
            {
                _letterCards[i] = (button, now - TempLetterFadeSeconds); // 滑鼠移開後再留一會兒
                button.Modulate = Colors.White;
                continue;
            }
            var age = now - born;
            if (age > TempLetterSeconds)
            {
                DropLetter(button);
                continue;
            }
            var fade = (float)Math.Clamp((TempLetterSeconds - age) / TempLetterFadeSeconds, 0, 1);
            button.Modulate = new Color(1f, 1f, 1f, fade);
        }
    }

    private void AddLetter(DemoSettlementEvent e, string icon, string text, bool bad, double now)
    {
        // 第 08-90 章：通知的圖示改用美術圖示（交叉雙劍、地下城、天災、聲望、信仰…），左框顏色依種類。
        var picture = LetterPicture(icon);
        var button = new Button
        {
            Text = picture is null ? $"{icon} {text}" : text,
            Icon = picture,
            Alignment = HorizontalAlignment.Left,
            ClipText = true,
            CustomMinimumSize = new Vector2(TempLetterWidth, 30),
            FocusMode = FocusModeEnum.None,
            TooltipText = $"第 {DemoSettlementHistory.YearOfDay(Math.Max(1, (int)e.WorldTime.TotalDays))} 年：{DemoPlayerDetail.Clean(e.Cause)}\n"
                + (e.Kind is DemoSettlementEventKind.WarDeclared or DemoSettlementEventKind.Occupied or DemoSettlementEventKind.ConquestBattle ? "左鍵：打開戰爭總覽" : "左鍵：定位並打開") + "　右鍵：關掉"
        };
        var tint = bad ? new Color(0.45f, 0.10f, 0.07f, 0.92f) : new Color(0.30f, 0.22f, 0.08f, 0.92f);
        var edge = LetterEdge(icon);
        button.AddThemeConstantOverride("icon_max_width", 24);
        button.AddThemeStyleboxOverride("normal", new StyleBoxFlat
        {
            BgColor = tint, BorderColor = edge, BorderWidthLeft = 5, BorderWidthTop = 1, BorderWidthRight = 1, BorderWidthBottom = 1,
            ContentMarginLeft = 8, ContentMarginRight = 6, ContentMarginTop = 4, ContentMarginBottom = 4
        });
        button.AddThemeStyleboxOverride("hover", new StyleBoxFlat
        {
            BgColor = tint.Lightened(0.15f), BorderColor = edge, BorderWidthLeft = 5, BorderWidthTop = 1, BorderWidthRight = 1, BorderWidthBottom = 1,
            ContentMarginLeft = 8, ContentMarginRight = 6, ContentMarginTop = 4, ContentMarginBottom = 4
        });
        button.AddThemeColorOverride("font_color", new Color(1f, 0.95f, 0.85f));
        button.AddThemeColorOverride("font_hover_color", Colors.White);
        var settlementId = e.SettlementId;
        var warLetter = e.Kind is DemoSettlementEventKind.WarDeclared or DemoSettlementEventKind.Occupied or DemoSettlementEventKind.ConquestBattle;
        button.GuiInput += input =>
        {
            if (input is not InputEventMouseButton { Pressed: true } click)
                return;
            // 第 08-47 章：宣戰、攻陷、野戰的消息打開戰爭總覽（戰爭還在打時）。
            if (click.ButtonIndex == MouseButton.Left && warLetter && _wars.Count > 0)
            {
                OpenWar();
                DropLetter(button);
                return;
            }
            if (click.ButtonIndex == MouseButton.Left && _world.Sites.Settlements.FirstOrDefault(s => s.Id == settlementId) is { } site)
            {
                _hexMap.FocusCell(_world.Map.GetCell(site.Column, site.Row));
                ShowDetailAt(site.Column, site.Row);
            }
            if (click.ButtonIndex is MouseButton.Left or MouseButton.Right)
                DropLetter(button);
        };
        _letters!.AddChild(button);
        _letters.MoveChild(button, 0); // 新的在上
        _letterCards.Add((button, now));
        while (_letterCards.Count > TempMaxLetters)
            DropLetter(_letterCards.OrderBy(x => x.Born).First().Button);
    }

    private void DropLetter(Button button)
    {
        _letterCards.RemoveAll(x => x.Button == button);
        button.QueueFree();
    }
}
