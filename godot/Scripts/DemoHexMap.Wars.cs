using Godot;
using WorldSimulation.Core.World.Demo;

namespace WorldSimulation.GodotClient;

/// <summary>
/// 第 08-18m 章：一條戰線（進行中的征服戰爭、獨立戰爭或內戰）。攻方從 <see cref="From"/> 出兵圍攻 <see cref="Target"/>。
/// <see cref="AttackerRealm"/>、<see cref="DefenderRealm"/>＝決定旗色的勢力（叛軍用 <see cref="RebelColor"/>）。
/// </summary>
public sealed record WarFront(int Key, string Label, DemoCellRef From, DemoCellRef Target, int TargetSettlement,
    int AttackerRealm, int DefenderRealm, long AttackerArmy, long DefenderArmy, long AttackerLosses, long DefenderLosses, int Weeks,
    Color? RebelColor = null, bool RebelsAttack = false)
{
    /// <summary>第 08-22a 章：征服戰爭的目標已被攻陷（政治地圖畫佔領斜紋）。</summary>
    public bool Occupied { get; init; }

    /// <summary>第 08-22a 章：征服戰爭的戰爭分數（−100～100；null＝不是征服戰爭，比分條照雙方死亡）。</summary>
    public int? Score { get; init; }

    /// <summary>第 08-46 章：征服戰爭的戰況（行軍路線、軍隊所在格、圍城進度；null＝獨立戰爭、內戰照舊畫法）。</summary>
    public DemoWarStatus? Status { get; init; }

    /// <summary>第 08-46 章：攻下目標後又佔領的聚落（政治地圖畫佔領斜紋）。</summary>
    public IReadOnlyList<int> Holdings { get; init; } = Array.Empty<int>();

    /// <summary>第 08-79 章：本週交戰的雙方兵力與優勢加減（戰報提示用；null＝獨立戰爭、內戰）。</summary>
    public DemoBattleOdds? Odds { get; init; }

    /// <summary>第 08-103a 章：打贏的話隨戰爭目標一併割讓的聚落（政治地圖畫淡斜紋；小地圖是空的）。</summary>
    public IReadOnlyList<int> Region { get; init; } = Array.Empty<int>();
}

/// <summary>
/// 第 08-18m 章（試玩回饋 2026-11-11 之 8：勢力間的戰鬥表現參考十字軍之王與 Fantasy Map Simulator）：戰爭期間一直看得到——
/// ① 戰爭目標的勢力範圍罩上攻方顏色的斜線（十字軍之王的佔領斜紋）；② 從出兵地到目標的行軍路線（虛線往前流動、箭頭指向目標，FMS）；
/// ③ 雙方的軍旗棋子（旗子染勢力色、下方寫兵力，十字軍之王的軍隊棋）；④ 目標上方的交戰圖示與戰爭比分條（攻方色佔的比例＝守方死亡的比例）。
/// 軍旗與比分條是固定像素大小（任何縮放都看得清楚）。只改畫面。
/// </summary>
public partial class DemoHexMap
{
    /// <summary>進行中的戰線（由觀察者介面每次刷新時給）。第 08-28 章：新的戰線記下第一次看到的時間，攻方棋子照真實時間行軍。</summary>
    public IReadOnlyList<WarFront> WarFronts
    {
        get => _warFronts;
        set
        {
            if (!ReferenceEquals(_frontWorld, World))
            {
                _frontWorld = World;
                _frontSeenMs.Clear();
                _armyMoves.Clear();
                _frontsPrimed = false;
            }
            _warFronts = value;
            var now = AnimMs; // 第 08-73 章：暫停時停住
            foreach (var front in value)
                if (!_frontSeenMs.ContainsKey(front.Key))
                    _frontSeenMs[front.Key] = _frontsPrimed ? now : 0UL; // 讀檔或換世界時已經在打的不重播
            _frontsPrimed = true;
        }
    }

    private IReadOnlyList<WarFront> _warFronts = Array.Empty<WarFront>();
    private readonly Dictionary<int, ulong> _frontSeenMs = new();
    private object? _frontWorld;
    private bool _frontsPrimed;

    /// <summary>某條戰線的攻方行軍到了幾成（0～1；舊的戰線＝1）。</summary>
    private float MarchProgress(int key)
        => _frontSeenMs.TryGetValue(key, out var seen) && seen > 0UL ? Math.Min(1f, (AnimMs - seen) / (float)TempMarchMs) : 1f;

    /// <summary>【TEMP】軍旗大小（像素）、比分條寬度、斜線間距（格半徑的倍數）。</summary>
    private const float TempBannerSize = 14f, TempScoreBarWidth = 52f;

    public Color FrontColor(WarFront front, bool attacker)
        => attacker
            ? (front.RebelsAttack && front.RebelColor is { } rebel ? rebel : RealmColor(front.AttackerRealm))
            : (!front.RebelsAttack && front.RebelColor is { } rebels ? rebels : RealmColor(front.DefenderRealm));

    /// <summary>【TEMP】第 08-46 章：軍隊從上週的位置走到這週的位置花幾毫秒；比分條寬度。</summary>
    private const float TempArmyMoveMs = 900f, TempWarBarWidth = 76f;

    /// <summary>第 08-46 章：每條戰線的軍隊上次與這次的位置（平滑移動）。</summary>
    private readonly Dictionary<int, (DemoCellRef From, DemoCellRef To, ulong Ms)> _armyMoves = new();

    private Vector2 ArmyScreen(WarFront front, DemoWarStatus status, Vector2 start, float radius)
    {
        var now = AnimMs; // 第 08-73 章：暫停時停住
        if (!_armyMoves.TryGetValue(front.Key, out var move) || move.To != status.ArmyAt)
        {
            var from = _armyMoves.TryGetValue(front.Key, out var old) ? old.To : status.ArmyAt;
            move = (from, status.ArmyAt, now);
            _armyMoves[front.Key] = move;
        }
        var t = Math.Min(1f, (now - move.Ms) / TempArmyMoveMs);
        if (t < 1f)
            _animatedOnScreen = true;
        return ScreenOf(start, radius, move.From).Lerp(ScreenOf(start, radius, move.To), Ease(t));
    }

    /// <summary>第 08-46 章：沿一串點畫流動的虛線（底下一層深色），末端畫箭頭。</summary>
    private void DrawMarchPath(IReadOnlyList<Vector2> points, Color color, float seconds, float alpha, bool arrow)
    {
        if (points.Count < 2)
            return;
        const float dash = 9f;
        var offset = seconds * dash * 1.5f % (dash * 2f);
        var walked = 0f;
        var shade = new Color(0f, 0f, 0f, 0.5f * alpha);
        var ink = new Color(color.Lightened(0.15f), alpha);
        for (var i = 0; i + 1 < points.Count; i++)
        {
            var (p0, p1) = (points[i], points[i + 1]);
            var len = p0.DistanceTo(p1);
            if (len < 0.5f)
                continue;
            var dir = (p1 - p0) / len;
            for (var d = -((walked - offset) % (dash * 2f)); d < len; d += dash * 2f)
            {
                var a = Math.Max(0f, d);
                var b = Math.Min(len, d + dash);
                if (b <= a)
                    continue;
                DrawLine(p0 + dir * a, p0 + dir * b, shade, 4f);
                DrawLine(p0 + dir * a, p0 + dir * b, ink, 2f);
            }
            walked += len;
        }
        if (!arrow)
            return;
        var last = points[^1] - points[^2];
        if (last.Length() < 0.5f)
            return;
        var tipDir = last.Normalized();
        var side = new Vector2(-tipDir.Y, tipDir.X) * 6f;
        DrawColoredPolygon(new[] { points[^1] + tipDir * 8f, points[^1] + side, points[^1] - side }, ink);
    }

    /// <summary>
    /// 第 08-46 章（參考 CK3）：征服戰爭的戰況——行軍中沿真的路線畫剩下的路、軍隊棋子一週一週走過去；
    /// 圍城時被圍的聚落外面一圈圍城進度環（攻方色，寫「圍城 3/6 週」）與攻城器械；佔領完畢守在目標。比分條放大、寫出分數。
    /// </summary>
    private void DrawCampaign(Font font, WarFront front, DemoWarStatus status, Vector2 start, float radius, float seconds)
    {
        var attackerColor = FrontColor(front, true);
        var defenderColor = FrontColor(front, false);
        var target = ScreenOf(start, radius, front.Target);
        var army = ArmyScreen(front, status, start, radius);
        var route = status.Campaign.Route;
        var view = new Rect2(Vector2.Zero, Size).Grow(radius * 4f + 80f);
        if (!view.HasPoint(army) && !view.HasPoint(target))
            return;
        _animatedOnScreen = true;
        if (status.Stage == DemoWarStage.Marching && route.Count >= 2)
        {
            // 剩下的路：從軍隊所在處到目標前一點。
            var here = Math.Max(0, route.ToList().IndexOf(status.ArmyAt));
            var points = new List<Vector2> { army };
            points.AddRange(route.Skip(here + 1).Select(c => ScreenOf(start, radius, c)));
            if (points.Count >= 2)
            {
                var end = points[^1];
                var back = (points[^2] - end).Normalized();
                points[^1] = end + back * Math.Min(radius * 0.6f, end.DistanceTo(points[^2]) * 0.5f);
            }
            DrawMarchPath(points, attackerColor, seconds, 1f, true);
            DrawArmyToken(font, army, attackerColor, front.AttackerArmy, TokenKind.Army);
            AddWarHit(army, TempTokenHeight, front.Key);
            DrawArmyToken(font, target + new Vector2(24f, 6f), defenderColor, front.DefenderArmy, TokenKind.Army, 0.85f);
            DrawTag(font, army + new Vector2(0f, -TempTokenHeight - 8f), $"行軍・還要 {status.MarchLeft} 週", attackerColor);
        }
        else
        {
            // 補給線（淡）：首都到目標。
            if (route.Count >= 2)
                DrawMarchPath(route.Select(c => ScreenOf(start, radius, c)).ToList(), attackerColor, seconds, 0.35f, false);
            var place = status.Stage == DemoWarStage.Besieging ? ScreenOf(start, radius, status.ArmyAt) : target;
            var ring = Math.Max(16f, radius * 0.95f);
            if (status.Stage == DemoWarStage.Besieging && status.SiegeNeed > 0)
            {
                DrawArc(place, ring, 0f, Mathf.Tau, 40, new Color(0.08f, 0.05f, 0.03f, 0.8f), 6f, true);
                var done = Math.Min(1f, status.SiegeDone / (float)status.SiegeNeed);
                if (done > 0f)
                    DrawArc(place, ring, -Mathf.Pi / 2f, -Mathf.Pi / 2f + Mathf.Tau * done, Math.Max(8, (int)(40 * done)), attackerColor.Lightened(0.2f), 4f, true);
                DrawArmyToken(font, place + new Vector2(-ring - 6f, 6f), attackerColor, 0, TokenKind.Siege);
            }
            DrawArmyToken(font, place + new Vector2(-ring * 0.55f, ring * 0.35f), attackerColor, front.AttackerArmy, TokenKind.Army);
            AddWarHit(place + new Vector2(-ring * 0.55f, ring * 0.35f), TempTokenHeight, front.Key);
            if (status.Stage == DemoWarStage.Besieging)
                AddWarHit(place + new Vector2(-ring - 6f, 6f), TempTokenHeight * 0.75f, front.Key);
            DrawArmyToken(font, place + new Vector2(ring * 0.75f, 6f), defenderColor, front.DefenderArmy, TokenKind.Army, 0.85f);
        }
        DrawBattleBadge(font, front, status, target, attackerColor, defenderColor); // 第 08-79 章
        // 第 08-80 章：出兵的首都插一面攻方色小旗（看得出是誰宣戰）。
        if (World!.Contains(front.From.Column, front.From.Row))
            DrawOriginFlag(ScreenOf(start, radius, front.From), attackerColor);
    }

    /// <summary>【TEMP】第 08-79 章：戰鬥徽章的半徑（像素）。</summary>
    private const float TempBattleBadgeRadius = 13f;

    /// <summary>
    /// 第 08-79 章（使用者 2026-11-29：交戰符號希望像 CK3 那樣看到更細節）：戰爭目標上方只留一個戰鬥徽章（原本的週交戰 ⚔ 與比分條合併）——
    /// 圓章左右塗雙方勢力色、中間交叉雙劍；下方優劣條（中間＝0，攻方色往右＝攻方佔上風）；兩側寫「兵力（本週死傷）」；
    /// 最下一行寫戰爭分數與階段。本週有交戰時外圈閃（照地圖動畫時鐘，暫停就停）。點下去看戰況（同 08-52）。
    /// </summary>
    private void DrawBattleBadge(Font font, WarFront front, DemoWarStatus status, Vector2 target, Color attackerColor, Color defenderColor)
    {
        var score = front.Score ?? 0;
        var r = TempBattleBadgeRadius;
        var center = target - new Vector2(0f, TempBannerSize * 3.6f);
        var (attackLoss, defendLoss) = RecentLosses(front, status);
        if (attackLoss + defendLoss > 0)
        {
            var beat = 0.5f + 0.5f * Mathf.Sin(AnimMs / 220f);
            DrawArc(center, r + 3.5f + beat * 2f, 0f, Mathf.Tau, 32, new Color(1f, 0.55f, 0.25f, 0.45f + 0.4f * beat), 2f, true);
        }
        DrawCircle(center + new Vector2(0f, 1.5f), r + 2.5f, new Color(0f, 0f, 0f, 0.4f));
        DrawCircle(center, r + 1.5f, TempPlateGold);
        DrawHalfDisc(center, r, attackerColor.Darkened(0.35f), true);
        DrawHalfDisc(center, r, defenderColor.Darkened(0.35f), false);
        if (!DrawSymbol("b11_sym_battle", center, r * 1.75f, Colors.White))
            DrawGlyphCentered(font, center, "⚔", 16, Colors.White, new Color(0f, 0f, 0f, 0.8f), 3);
        var bar = center + new Vector2(-TempWarBarWidth / 2f, r + 6f);
        var share = Mathf.Clamp(0.5f + score / 200f, 0f, 1f);
        DrawRect(new Rect2(bar - new Vector2(2f, 2f), new Vector2(TempWarBarWidth + 4f, 10f)), new Color(0.08f, 0.05f, 0.03f, 0.9f));
        DrawRect(new Rect2(bar, new Vector2(TempWarBarWidth * share, 6f)), attackerColor);
        DrawRect(new Rect2(bar + new Vector2(TempWarBarWidth * share, 0f), new Vector2(TempWarBarWidth * (1f - share), 6f)), defenderColor);
        DrawLine(bar + new Vector2(TempWarBarWidth / 2f, -2f), bar + new Vector2(TempWarBarWidth / 2f, 8f), new Color(1f, 1f, 1f, 0.8f), 1f);
        DrawSideCount(font, bar + new Vector2(-7f, 3f), front.AttackerArmy, attackLoss, attackerColor, true);
        DrawSideCount(font, bar + new Vector2(TempWarBarWidth + 7f, 3f), front.DefenderArmy, defendLoss, defenderColor, false);
        DrawTag(font, bar + new Vector2(TempWarBarWidth / 2f, 17f), $"{(score > 0 ? "+" : "")}{score}｜{Stage(front)}", new Color(0.95f, 0.85f, 0.55f));
        _warHits.Add((new Rect2(center - new Vector2(TempWarBarWidth / 2f + 44f, r + 4f), new Vector2(TempWarBarWidth + 88f, r * 2f + 40f)), front.Key)); // 第 08-52 章
    }

    /// <summary>第 08-79 章：半個圓（左半或右半）。</summary>
    private void DrawHalfDisc(Vector2 c, float r, Color color, bool left)
    {
        var points = new Vector2[18];
        for (var i = 0; i < points.Length; i++)
        {
            var a = Mathf.Pi / 2f + (left ? 1f : -1f) * Mathf.Pi * i / (points.Length - 1);
            points[i] = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
        }
        DrawColoredPolygon(points, color);
    }

    /// <summary>第 08-79 章：優劣條旁的「兵力（本週死傷）」；<paramref name="alignRight"/>＝字靠右對齊 <paramref name="at"/>。</summary>
    private void DrawSideCount(Font font, Vector2 at, long army, long loss, Color color, bool alignRight)
    {
        const int size = 13;
        var count = TokenCount(army);
        var lossText = loss > 0 ? $" −{loss}" : "";
        var width = font.GetStringSize(count + lossText, HorizontalAlignment.Left, -1, size).X;
        var x = alignRight ? at.X - width : at.X;
        var baseline = new Vector2(x, at.Y + size * 0.35f);
        var shadow = new Color(0.06f, 0.04f, 0.03f, 0.9f);
        DrawStringOutline(font, baseline, count, HorizontalAlignment.Left, -1, size, 4, shadow);
        DrawString(font, baseline, count, HorizontalAlignment.Left, -1, size, color.Lightened(0.45f));
        if (lossText.Length == 0)
            return;
        var tail = baseline + new Vector2(font.GetStringSize(count, HorizontalAlignment.Left, -1, size).X, 0f);
        DrawStringOutline(font, tail, lossText, HorizontalAlignment.Left, -1, size, 4, shadow);
        DrawString(font, tail, lossText, HorizontalAlignment.Left, -1, size, new Color(1f, 0.42f, 0.32f));
    }

    /// <summary>第 08-79 章：這場戰爭最近一週的交戰死傷（攻方、守方；野戰另畫）。</summary>
    private (long Attack, long Defend) RecentLosses(WarFront front, DemoWarStatus status)
    {
        var recent = _battleMarks.Where(m => m.Kind == DemoSettlementEventKind.ConquestBattle && m.Week >= CurrentWeek - 1 && m.Label != "野戰").ToList();
        var attack = recent.Where(m => m.From is { } src && src == front.From && m.Place == front.Target).Sum(m => m.Deaths);
        var defend = recent.Where(m => m.From is null && (m.Place == front.Target || m.Place == status.ArmyAt)).Sum(m => m.Deaths);
        return (attack, defend);
    }

    /// <summary>第 08-79 章：征服戰爭的交戰地點（目標、正在圍的聚落）——週交戰的 ⚔ 不另外畫，併進戰鬥徽章。</summary>
    private HashSet<DemoCellRef> WarBattlePlaces()
        => WarFronts.Where(f => f.Status is not null).SelectMany(f => new[] { f.Target, f.Status!.ArmyAt }).ToHashSet();

    /// <summary>
    /// 第 08-79 章：戰報提示（CK3 戰鬥提示的優勢、文明 VI 的戰力預覽）：戰名與階段、雙方兵力與死傷、雙方的優勢加減、戰爭分數。
    /// 加在提示圖示列的最前面；沒有戰爭的格不加。
    /// </summary>
    private void AddWarRows(DemoCellRef at)
    {
        var front = WarFronts.FirstOrDefault(f => f.Status is { } st && (f.Target == at || st.Stage != DemoWarStage.Marching && st.ArmyAt == at));
        if (front?.Status is not { } status)
            return;
        string Plain(int id) => Sites?.Settlements.FirstOrDefault(s => s.Id == id)?.Name ?? $"#{id}";
        string Signed(int percent) => percent >= 100 ? $"+{percent - 100}%" : $"−{100 - percent}%";
        string Factors(IReadOnlyList<DemoBattleFactor> list) => list.Count == 0 ? "無加減" : string.Join("、", list.Select(f => $"{f.Label} {Signed(f.Percent)}"));
        var (attackLoss, defendLoss) = RecentLosses(front, status);
        var odds = front.Odds;
        var place = odds is null ? front.TargetSettlement : odds.Besieged;
        var kind = status.Stage == DemoWarStage.Marching ? "行軍中" : status.Stage == DemoWarStage.Holding ? "佔領中" : "圍城戰";
        var rows = new List<(string, string)>
        {
            ("ic_stat_22", $"⚔ {Plain(place)}之戰：{kind}｜開戰第 {front.Weeks} 週"),
            ("ic_stat_13", $"攻方 {Plain(front.AttackerRealm)}：兵力 {TokenCount(front.AttackerArmy)}｜本週死 {attackLoss}、累計死 {front.AttackerLosses}"),
            ("ic_stat_13", $"守方 {Plain(front.DefenderRealm)}：兵力 {TokenCount(front.DefenderArmy)}｜本週死 {defendLoss}、累計死 {front.DefenderLosses}")
        };
        if (odds is not null)
        {
            rows.Add(("ic_stat_36", $"攻方傷害 ×{odds.AttackPercent}%：{Factors(odds.Attack)}"));
            rows.Add(("ic_stat_36", $"守方傷害 ×{odds.DefendPercent}%：{Factors(odds.Defend)}"));
        }
        var score = front.Score ?? 0;
        var lead = score > 0 ? "攻方佔上風" : score < 0 ? "守方佔上風" : "勢均力敵";
        rows.Add(("ic_stat_35", $"戰爭分數 {(score > 0 ? "+" : "")}{score}：{lead}｜{Stage(front)}"));
        _tipRows.InsertRange(0, rows);
    }

    /// <summary>第 08-46 章：小字標籤（置中、深色描邊）。</summary>
    private void DrawTag(Font font, Vector2 center, string text, Color color)
    {
        const int size = 12;
        var width = font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X;
        var at = center + new Vector2(-width / 2f, size * 0.35f);
        DrawStringOutline(font, at, text, HorizontalAlignment.Left, -1, size, 4, new Color(0.06f, 0.04f, 0.03f, 0.9f));
        DrawString(font, at, text, HorizontalAlignment.Left, -1, size, color.Lightened(0.35f));
    }

    /// <summary>第 08-52 章：點到軍隊、圍城或比分條時通知觀察者介面（戰線的鍵：征服戰爭＝攻方聚落，獨立戰爭＝負的叛離聚落）。</summary>
    public event Action<int>? WarSelected;

    /// <summary>第 08-52 章：這一次重畫時戰線上可以點的地方（畫面座標、戰線的鍵）。</summary>
    private readonly List<(Rect2 Rect, int Key)> _warHits = new();

    /// <summary>第 08-52 章：滑鼠位置點到的戰線（後畫的在上面，先算）；沒有＝null。</summary>
    private int? WarHit(Vector2 position)
    {
        for (var i = _warHits.Count - 1; i >= 0; i--)
            if (_warHits[i].Rect.HasPoint(position))
                return _warHits[i].Key;
        return null;
    }

    private void AddWarHit(Vector2 foot, float height, int key)
        => _warHits.Add((new Rect2(foot - new Vector2(height * 0.5f, height), new Vector2(height, height + 16f)), key));

    private void DrawWars(Vector2 start, float radius)
    {
        _warHits.Clear();
        if (World is null || WarFronts.Count == 0)
            return;
        var font = ThemeDB.FallbackFont;
        var seconds = AnimMs / 1000f; // 第 08-73 章：暫停時停住
        foreach (var front in WarFronts)
        {
            if (front.Status is { } status && World.Contains(front.Target.Column, front.Target.Row))
            {
                DrawCampaign(font, front, status, start, radius, seconds); // 第 08-46 章
                continue;
            }
            if (!World.Contains(front.Target.Column, front.Target.Row) || !World.Contains(front.From.Column, front.From.Row))
                continue;
            var attackerColor = FrontColor(front, true);
            var defenderColor = FrontColor(front, false);
            var target = ScreenOf(start, radius, front.Target);
            var from = ScreenOf(start, radius, front.From);
            // 第 09-1e 章：行軍虛線在流動、軍旗在飄——戰線經過畫面時才持續重畫。
            var span = new Rect2(Mathf.Min(target.X, from.X), Mathf.Min(target.Y, from.Y), Mathf.Abs(target.X - from.X), Mathf.Abs(target.Y - from.Y));
            if (span.Grow(radius * 4f + 64f).Intersects(new Rect2(Vector2.Zero, Size)))
                _animatedOnScreen = true;
            // ① 佔領斜紋由政治地圖的著色器把整個省份畫成斜紋（第 08-21 章）。
            // ② 行軍路線：虛線往目標流動，末端箭頭。
            var line = target - from;
            var length = line.Length();
            if (length > radius)
            {
                var dir = line / length;
                var dash = Math.Max(6f, radius * 0.5f);
                var offset = seconds * dash * 1.5f % (dash * 2f);
                var end = length - radius * 0.6f;
                for (var d = offset - dash * 2f; d < end; d += dash * 2f)
                {
                    var a = Math.Max(0f, d);
                    var b = Math.Min(end, d + dash);
                    if (b > a)
                    {
                        DrawLine(from + dir * a, from + dir * b, new Color(0f, 0f, 0f, 0.55f), 4f);
                        DrawLine(from + dir * a, from + dir * b, attackerColor.Lightened(0.15f), 2f);
                    }
                }
                var tip = from + dir * end;
                var side = new Vector2(-dir.Y, dir.X) * 6f;
                DrawColoredPolygon(new[] { tip + dir * 8f, tip + side, tip - side }, attackerColor.Lightened(0.15f));
            }
            // ③ 軍隊棋子（第 08-28 章，仿 CK3）：攻方在路線上靠近目標處圍攻（剛開戰時從出兵地行軍過去），守方守在目標。
            var siege = length > radius ? target - line / length * Math.Min(length * 0.5f, Math.Max(radius * 0.9f, 22f)) : target + new Vector2(-24f, 0f);
            var march = MarchProgress(front.Key);
            if (march < 1f)
                _animatedOnScreen = true;
            // 第 08-30 章：征服戰爭的攻方到了就架起攻城器械（圍城棋子）。
            if (march >= 1f && front.Score is not null)
                DrawArmyToken(font, siege + new Vector2(18f, 3f), attackerColor, 0, TokenKind.Siege);
            DrawArmyToken(font, march < 1f && length > radius ? from.Lerp(siege, Ease(march)) : siege, attackerColor, front.AttackerArmy, TokenKind.Army);
            AddWarHit(march < 1f && length > radius ? from.Lerp(siege, Ease(march)) : siege, TempTokenHeight, front.Key);
            DrawArmyToken(font, target + new Vector2(length > radius ? 24f : 30f, 6f), defenderColor, front.DefenderArmy, TokenKind.Army, 0.85f);
            // ④ 交戰圖示與比分條（攻方色＝守方死亡的比例）。
            var bar = target - new Vector2(TempScoreBarWidth / 2f, TempBannerSize * 2.6f);
            DrawCircle(bar + new Vector2(TempScoreBarWidth / 2f, -9f), 9f, new Color(0.08f, 0.05f, 0.03f, 0.85f));
            var swords = font.GetStringSize("⚔", HorizontalAlignment.Left, -1, 14).X;
            DrawString(font, bar + new Vector2(TempScoreBarWidth / 2f - swords / 2f, -4f), "⚔", HorizontalAlignment.Left, -1, 14,
                new Color(1f, 0.9f, 0.6f, 0.75f + 0.25f * Mathf.Sin(seconds * 4f)));
            var total = front.AttackerLosses + front.DefenderLosses;
            // 第 08-22a 章：征服戰爭的比分條是戰爭分數（中間＝0，攻方色往右＝攻方佔上風）。
            var share = front.Score is { } warScore ? 0.5f + warScore / 200f : total <= 0 ? 0.5f : front.DefenderLosses / (float)total;
            DrawRect(new Rect2(bar - new Vector2(1f, 1f), new Vector2(TempScoreBarWidth + 2f, 7f)), new Color(0.08f, 0.05f, 0.03f, 0.9f));
            _warHits.Add((new Rect2(bar - new Vector2(4f, 20f), new Vector2(TempScoreBarWidth + 8f, 30f)), front.Key));
            DrawRect(new Rect2(bar, new Vector2(TempScoreBarWidth * share, 5f)), attackerColor);
            DrawRect(new Rect2(bar + new Vector2(TempScoreBarWidth * share, 0f), new Vector2(TempScoreBarWidth * (1f - share), 5f)), defenderColor);
            DrawLine(bar + new Vector2(TempScoreBarWidth / 2f, -1f), bar + new Vector2(TempScoreBarWidth / 2f, 6f), new Color(1f, 1f, 1f, 0.7f), 1f);
        }
    }

    /// <summary>滑鼠所在格是戰爭目標時的說明（提示框第一行；沒有回傳空字串）。</summary>
    public string WarTip(int column, int row)
        => WarFronts.Where(f => f.Target.Column == column && f.Target.Row == row
                || f.Status is { Stage: not DemoWarStage.Marching } st && st.ArmyAt.Column == column && st.ArmyAt.Row == row) // 第 08-46 章：被圍的其他聚落
            .Select(f => $"⚔ {f.Label}｜第 {f.Weeks} 週" + (f.Score is { } score ? $"｜{Stage(f)}｜戰爭分數 {score}" : "") // 第 08-22a 章
                + $"｜兵力 {TokenCount(f.AttackerArmy)} 對 {TokenCount(f.DefenderArmy)}｜攻方死 {f.AttackerLosses}、守方死 {f.DefenderLosses}"
                + (f.Region.Count == 0 ? "" : f.RebelColor is not null
                    ? $"｜叛軍連同 {f.Region.Count} 處聚落起事（淡斜紋）" // 第 08-109 章
                    : $"｜打贏的話周圍 {f.Region.Count} 處聚落一併割讓（淡斜紋）")) // 第 08-103a 章
            .FirstOrDefault() ?? BattlefieldTip(column, row);

    /// <summary>第 08-46 章：戰況一句話。</summary>
    public static string Stage(WarFront f) => f.Status switch
    {
        { Stage: DemoWarStage.Marching } s => $"行軍中（還要 {s.MarchLeft} 週到城下）",
        { Stage: DemoWarStage.Besieging, SiegeNeed: > 0 } s => $"圍城中（{s.SiegeDone}/{s.SiegeNeed} 週）" + (f.Holdings.Count > 0 ? $"｜已再佔 {f.Holdings.Count} 座" : ""),
        { Stage: DemoWarStage.Holding } => $"已攻陷，佔領 {1 + f.Holdings.Count} 座",
        _ => f.Occupied ? "已攻陷" : "圍城中"
    };
}
