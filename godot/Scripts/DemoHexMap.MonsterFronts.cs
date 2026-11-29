using Godot;
using WorldSimulation.Core.World.Demo;

namespace WorldSimulation.GodotClient;

/// <summary>
/// 第 08-51 章（使用者 2026-11-18：遊戲的兩個重點是文明發展與人類和怪物的領地爭奪）：人類與怪物爭地看得見。
/// 遠征軍的棋子沿虛線一週一週走向地下城，到了守在地下城旁，上方寫「遠征軍攻到第 2/3 層」與層數格；
/// 獸潮的怪物棋子從地下城走向被盯上的聚落（紅色虛線、「獸潮→某村・還要 2 週」）；
/// 怪物地盤變大（新佔的格閃紅）或縮小（收復的格閃金）時閃一下。只改畫面。
/// 第 08-63 章（使用者 2026-11-29：地下城的圈圈看不懂、很醜）：拿掉地盤變化的閃圈——CK3 土地易手時地圖直接換色、不另外閃；
/// 地盤本身的暗紅斜紋就看得出變大變小。
/// </summary>
public partial class DemoHexMap
{
    /// <summary>【TEMP】遠征軍與獸潮的顏色。</summary>
    private static readonly Color TempExpeditionColor = new(0.42f, 0.64f, 0.95f), TempSwarmColor = new(0.88f, 0.22f, 0.30f);

    private readonly Dictionary<(long Cell, bool Swarm), (float From, float To, ulong Ms)> _tripMoves = new();
    private object? _flashWorld;

    private DemoSettlement? SiteOf(int id) => Sites?.Settlements.FirstOrDefault(s => s.Id == id);

    /// <summary>第 08-52 章：這一次重畫時遠征軍、獸潮棋子的位置（點到就選那個地下城）。</summary>
    private readonly List<(Rect2 Rect, DemoMonsterNest Nest)> _frontHits = new();

    private DemoMonsterNest? FrontHit(Vector2 position)
    {
        for (var i = _frontHits.Count - 1; i >= 0; i--)
            if (_frontHits[i].Rect.HasPoint(position))
                return _frontHits[i].Nest;
        return null;
    }

    private void AddFrontHit(Vector2 foot, float height, DemoMonsterNest nest)
        => _frontHits.Add((new Rect2(foot - new Vector2(height * 0.5f, height), new Vector2(height, height + 16f)), nest));

    /// <summary>行動走到幾成（上一週的位置慢慢走到這一週，同 08-46 的軍隊棋子）。</summary>
    private float TripProgress((long, bool) key, float progress)
    {
        var now = AnimMs; // 第 08-73 章：暫停時停住
        if (!_tripMoves.TryGetValue(key, out var move) || Math.Abs(move.To - progress) > 0.0001f)
        {
            var from = _tripMoves.TryGetValue(key, out var old) && old.To <= progress ? old.To : progress; // 新的一趟從起點開始
            move = (from, progress, now);
            _tripMoves[key] = move;
        }
        var t = Math.Min(1f, (now - move.Ms) / TempArmyMoveMs);
        if (t < 1f)
            _animatedOnScreen = true;
        return Mathf.Lerp(move.From, move.To, Ease(t));
    }

    /// <summary>換了世界時清掉棋子的移動動畫（第 08-63 章起不再比對地盤閃格）。</summary>
    private void NoteTerritoryChanges()
    {
        if (ReferenceEquals(_flashWorld, World))
            return;
        _flashWorld = World;
        _tripMoves.Clear();
    }

    /// <summary>第 08-67 章：行軍路線的畫面座標（陸路沿路線格、切圓兩次；隔海是坐船的直線）。</summary>
    private (List<Vector2> Points, bool BySea) MarchScreen(Vector2 start, float radius, DemoCellRef from, DemoCellRef to)
    {
        var (route, bySea) = DemoMonsters.MarchRoute(World!, from, to);
        var points = route.Select(c => ScreenOf(start, radius, c)).ToList();
        if (points.Count < 2)
            points = new List<Vector2> { ScreenOf(start, radius, from), ScreenOf(start, radius, to) };
        for (var pass = 0; pass < 2 && points.Count > 2; pass++)
        {
            var smooth = new List<Vector2> { points[0] };
            for (var i = 0; i + 1 < points.Count; i++)
            {
                smooth.Add(points[i].Lerp(points[i + 1], 0.25f));
                smooth.Add(points[i].Lerp(points[i + 1], 0.75f));
            }
            smooth.Add(points[^1]);
            points = smooth;
        }
        return (points, bySea);
    }

    /// <summary>第 08-67 章：沿折線走到 <paramref name="t"/>（0～1，依長度）的位置與所在的段。</summary>
    private static (Vector2 At, int Index) Along(IReadOnlyList<Vector2> points, float t)
    {
        var total = 0f;
        for (var i = 0; i + 1 < points.Count; i++)
            total += points[i].DistanceTo(points[i + 1]);
        var goal = Math.Clamp(t, 0f, 1f) * total;
        for (var i = 0; i + 1 < points.Count; i++)
        {
            var step = points[i].DistanceTo(points[i + 1]);
            if (goal <= step || i + 2 == points.Count)
                return (points[i].Lerp(points[i + 1], step <= 0f ? 1f : Math.Clamp(goal / step, 0f, 1f)), i);
            goal -= step;
        }
        return (points[0], 0);
    }

    /// <summary>第 08-67 章：從棋子所在處到終點前一點的剩下的路（終點留一點空，不壓到目標的徽章）。</summary>
    private static List<Vector2> Remaining(IReadOnlyList<Vector2> points, Vector2 at, int index, float radius)
    {
        var rest = new List<Vector2> { at };
        rest.AddRange(points.Skip(index + 1));
        if (rest.Count >= 2)
        {
            var end = rest[^1];
            var back = (rest[^2] - end).Normalized();
            rest[^1] = end + back * Math.Min(radius * 0.7f, end.DistanceTo(rest[^2]) * 0.5f);
        }
        return rest;
    }

    /// <summary>層數格：攻下（打過）的層填滿遠征軍的顏色。</summary>
    private void DrawLayerPips(Vector2 center, int layers, int done)
    {
        const float size = 8f, gap = 3f;
        var width = layers * size + (layers - 1) * gap;
        var left = center.X - width / 2f;
        for (var i = 0; i < layers; i++)
        {
            var rect = new Rect2(new Vector2(left + i * (size + gap), center.Y - size / 2f), new Vector2(size, size));
            DrawRect(rect.Grow(1.5f), new Color(0.06f, 0.04f, 0.03f, 0.9f));
            DrawRect(rect, i < done ? TempExpeditionColor.Lightened(0.2f) : new Color(0.28f, 0.22f, 0.18f, 0.9f));
        }
    }

    /// <summary>第 08-51 章：遠征軍、獸潮與地盤的變化（畫在戰線之後、戰鬥標記之前）。</summary>
    private void DrawMonsterFronts(Vector2 start, float radius)
    {
        _frontHits.Clear();
        if (World is null)
            return;
        if (MonsterNests.Count == 0)
            return;
        var font = ThemeDB.FallbackFont;
        var seconds = AnimMs / 1000f; // 第 08-73 章：暫停時停住
        var view = new Rect2(Vector2.Zero, Size).Grow(radius * 4f + 80f);
        foreach (var nest in MonsterNests)
        {
            if (!World.Contains(nest.Dungeon.Cell.Column, nest.Dungeon.Cell.Row))
                continue;
            var lair = ScreenOf(start, radius, nest.Dungeon.Cell);
            if (nest.Expedition is { } exp && SiteOf(exp.SettlementId) is { } home && World.Contains(home.Column, home.Row))
            {
                var from = ScreenOf(start, radius, new DemoCellRef(home.Column, home.Row));
                if (view.HasPoint(from) || view.HasPoint(lair))
                {
                    _animatedOnScreen = true;
                    if (CurrentWeek < exp.ArriveWeek)
                    {
                        // 第 08-67 章：沿行軍路線走（陸路照路線格、隔海坐船）。
                        var (path, bySea) = MarchScreen(start, radius, new DemoCellRef(home.Column, home.Row), nest.Dungeon.Cell);
                        var (at, index) = Along(path, TripProgress((nest.CellId, false), exp.Progress(CurrentWeek)));
                        DrawMarchPath(Remaining(path, at, index, radius), TempExpeditionColor, seconds, 1f, true);
                        if (bySea)
                            DrawShip(at, TempExpeditionColor, path[Math.Min(index + 1, path.Count - 1)].X < at.X);
                        else
                            DrawArmyToken(font, at, TempExpeditionColor, 0, TokenKind.Army);
                        AddFrontHit(at, TempTokenHeight, nest);
                        DrawTag(font, at + new Vector2(0f, -TempTokenHeight - 8f), $"遠征{nest.Dungeon.Name}・還要 {exp.ArriveWeek - CurrentWeek} 週", TempExpeditionColor);
                    }
                    else
                    {
                        var layers = nest.Dungeon.Layers;
                        var done = Math.Clamp(CurrentWeek - exp.ArriveWeek + 1, 1, layers);
                        DrawMarchPath(MarchScreen(start, radius, new DemoCellRef(home.Column, home.Row), nest.Dungeon.Cell).Points,
                            TempExpeditionColor, seconds, 0.35f, false); // 補給線（淡）；第 08-67 章沿行軍路線
                        DrawArmyToken(font, lair + new Vector2(-Math.Max(16f, radius * 0.9f), 8f), TempExpeditionColor, 0, TokenKind.Army);
                        AddFrontHit(lair + new Vector2(-Math.Max(16f, radius * 0.9f), 8f), TempTokenHeight, nest);
                        var top = lair - new Vector2(0f, Math.Max(26f, radius * 1.3f));
                        DrawLayerPips(top, layers, done);
                        DrawTag(font, top - new Vector2(0f, 14f), $"遠征軍攻到第 {done}/{layers} 層", TempExpeditionColor);
                    }
                }
            }
            if (nest.Swarm is { } wave && SiteOf(wave.SettlementId) is { } prey && World.Contains(prey.Column, prey.Row))
            {
                var to = ScreenOf(start, radius, new DemoCellRef(prey.Column, prey.Row));
                if (!view.HasPoint(to) && !view.HasPoint(lair))
                    continue;
                _animatedOnScreen = true;
                // 第 08-67 章：陸上的獸潮沿陸路走（不穿過海）；海怪走海路（直線）。
                var (path, _) = MarchScreen(start, radius, nest.Dungeon.Cell, new DemoCellRef(prey.Column, prey.Row));
                var (at, index) = Along(path, TripProgress((nest.CellId, true), wave.Progress(CurrentWeek)));
                DrawMarchPath(Remaining(path, at, index, radius), TempSwarmColor, seconds, 1f, true);
                DrawArmyToken(font, at, TempSwarmColor, nest.Monsters, TokenKind.Swarm, 1.2f);
                AddFrontHit(at, TempTokenHeight * 1.2f, nest);
                DrawTag(font, at + new Vector2(0f, -TempTokenHeight * 1.2f - 8f), $"{(nest.AtSea ? "海怪潮" : "獸潮")}→{prey.Name}・還要 {Math.Max(1, wave.ArriveWeek - CurrentWeek)} 週", TempSwarmColor);
            }
        }
    }

    /// <summary>第 08-51 章：滑鼠在地下城或被獸潮盯上的聚落時的說明（沒有＝空字串）。</summary>
    public string MonsterFrontTip(int column, int row)
    {
        var at = new DemoCellRef(column, row);
        var lines = new List<string>();
        foreach (var nest in MonsterNests)
        {
            if (nest.Expedition is { } exp && nest.Dungeon.Cell == at)
                lines.Add(CurrentWeek < exp.ArriveWeek
                    ? $"⚔ {SiteOf(exp.SettlementId)?.Name}的遠征軍正在路上，還要 {exp.ArriveWeek - CurrentWeek} 週"
                    : $"⚔ {SiteOf(exp.SettlementId)?.Name}的遠征軍攻到第 {Math.Clamp(CurrentWeek - exp.ArriveWeek + 1, 1, nest.Dungeon.Layers)}/{nest.Dungeon.Layers} 層（怪物剩 {nest.Monsters} 隻）");
            if (nest.Swarm is { } wave && (nest.Dungeon.Cell == at || SiteOf(wave.SettlementId) is { } prey && prey.Column == column && prey.Row == row))
                lines.Add($"☠ {nest.Dungeon.Name}的{(nest.AtSea ? "海怪潮" : "獸潮")}（{nest.Monsters} 隻）正朝{SiteOf(wave.SettlementId)?.Name}湧來，還要 {Math.Max(1, wave.ArriveWeek - CurrentWeek)} 週");
        }
        return string.Join("\n", lines);
    }
}
