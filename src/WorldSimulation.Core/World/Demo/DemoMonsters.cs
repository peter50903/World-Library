using WorldSimulation.Core.Entity;
using WorldSimulation.Core.Rng;

namespace WorldSimulation.Core.World.Demo;

/// <summary>
/// 第 12-2 章：一個地下城的怪物（由事件推得，不另存）。<see cref="Cells"/>＝怪物實際佔據、巡遊的格（第 12-2a 節：從地下城往外一格一格佔，
/// 不進人類的勢力範圍與水；沒算時是空的）。<see cref="Radius"/>＝範圍離地下城最遠幾格（沉寂時 0）。
/// </summary>
public sealed record DemoMonsterNest(DemoDungeon Dungeon, int Monsters, bool Dormant, int DormantSinceWeek)
{
    public long CellId { get; init; }

    public IReadOnlyList<DemoCellRef> Cells { get; init; } = Array.Empty<DemoCellRef>();

    /// <summary>第 08-42 章：海上地下城（在外海或小島上）——怪物在海上擴張、移動，只能靠海戰討伐。</summary>
    public bool AtSea { get; init; }

    /// <summary>第 08-50 章：正在路上或正在逐層攻打這個地下城的遠征軍（沒有＝null）。</summary>
    public DemoMonsterTrip? Expedition { get; init; }

    /// <summary>第 08-50 章：從這個地下城出巢、還在路上的獸潮（沒有＝null）。</summary>
    public DemoMonsterTrip? Swarm { get; init; }

    public int Radius => Monsters <= 0 ? 0
        : Cells.Count > 0 ? Cells.Max(c => DemoHexWorld.Distance(c, Dungeon.Cell)) : DemoMonsters.Radius(Monsters);

    /// <summary>怪物的範圍：已算好的佔據格；沒算時以舊規則的方形近似。</summary>
    public IEnumerable<DemoCellRef> Area()
    {
        if (Cells.Count > 0 || Monsters <= 0)
            return Cells;
        var r = Radius;
        var c = Dungeon.Cell;
        return Enumerable.Range(-r, 2 * r + 1).SelectMany(dr => Enumerable.Range(-r, 2 * r + 1).Select(dc => new DemoCellRef(c.Column + dc, c.Row + dr)));
    }
}

/// <summary>
/// 第 08-50 章：一趟要走好幾週的行動——遠征軍（<see cref="SettlementId"/>＝出兵的聚落，從聚落走到地下城）或獸潮
/// （<see cref="SettlementId"/>＝被盯上的聚落，從地下城走到聚落）。<see cref="ArriveWeek"/>＝抵達、開打的那一週。
/// </summary>
public sealed record DemoMonsterTrip(int SettlementId, int DepartWeek, int ArriveWeek)
{
    /// <summary>第 <paramref name="week"/> 週結束時走了幾成（0～1）。</summary>
    public float Progress(int week) => ArriveWeek <= DepartWeek ? 1f : Math.Clamp((week - DepartWeek) / (float)(ArriveWeek - DepartWeek), 0f, 1f);
}

/// <summary>
/// 第 12-2 章【TEMP 規則】地下城的怪物（使用者 2026-11-07：怪物出來後要有自己的勢力範圍，會殺人，也會被人殺；殺光後地下城沉寂，之後再生）。
/// <list type="number">
/// <item>地下城出現時有 層數×<see cref="TempInitialPerLayer"/> 隻怪物；每 <see cref="TempSpawnWeeks"/> 週多生 1 隻，最多 層數×<see cref="TempCapPerLayer"/> 隻。</item>
/// <item>勢力範圍：以地下城為中心 2＋怪物數÷4 格（最多 4 格）。</item>
/// <item>每週（開拓時代起）每個有怪物的地下城：
///   <b>襲擊</b>——範圍內最近的有人聚落以 怪物數×3%（最多 25%）被襲，死 1＋怪物數÷5 人（結算時至少留一人），居民擊殺 1＋居民÷30 隻；
///   <b>討伐</b>——範圍外再兩格以內、居民至少 <see cref="TempHuntMinResidents"/> 人的聚落（居民最多的先）以 10% 出兵，殺 1＋居民÷25 隻，陣亡 0～怪物數÷4 人。
///   同一個聚落同一週只承受一件（天災優先，其次襲擊、討伐）。</item>
/// <item>怪物被殺光：記「地下城沉寂」，勢力範圍消失；<see cref="TempDormantWeeks"/> 週後「怪物再生」，回到初始數量。</item>
/// </list>
/// 事件：襲擊與討伐是聚落承受的事件（人數欄＝死亡人數，與天災同一欄週帳）；「擊殺怪物」人數欄＝格編號×1000＋擊殺數；沉寂、再生人數欄＝格編號。全部是根因。
/// 怪物數由事件依時間推得：存讀檔結果相同。亂數用事件流的實體局部亂數（索引＝週次），不推進計數器。
/// </summary>
public static class DemoMonsters
{
    /// <summary>【TEMP】每層的初始與上限怪物數。</summary>
    public const int TempInitialPerLayer = 3, TempCapPerLayer = 8;

    /// <summary>【TEMP】每幾週多生一隻（第 12-2e 節：原 8 週，一年多 6.5 隻，士兵殺不贏）。</summary>
    public const int TempSpawnWeeks = 13;

    /// <summary>【TEMP】殺光後沉寂幾週（三年）才再生。</summary>
    public const int TempDormantWeeks = 156;

    /// <summary>
    /// 第 12-2j 章【TEMP】黑暗時代怪物猖獗（12-2h 的原則：人類與怪物輪流佔上風，時代輪替時強弱跟著變）：
    /// 黑暗時代每一週算兩週的繁衍（每 6.5 週多一隻）；沉寂的地下城只要 <see cref="TempDarkDormantWeeks"/> 週就甦醒。
    /// </summary>
    public const int TempDarkDormantWeeks = 52;

    /// <summary>第 12-2j 章【TEMP】：幾層以上的地下城才會爆發獸潮（一層的淺洞窟只有零星的襲擊）。</summary>
    public const int TempSwarmMinLayers = 2;

    /// <summary>第 12-2j 章：這個時代沉寂的地下城要幾週才甦醒。</summary>
    public static int DormantWeeks(DemoAge? age) => age is DemoAge.Dark or DemoAge.Monster ? TempDarkDormantWeeks : TempDormantWeeks; // 第 08-95 章：魔物時代也提早甦醒

    /// <summary>【TEMP】襲擊機率：每隻怪物每週 1%、最多 8%（第 08-18l 章：原 3%、25%，地下城附近的村子幾乎每月被襲擊而人口流失）。</summary>
    public const int TempRaidPercentPerMonster = 1, TempMaxRaidPercent = 8;

    /// <summary>
    /// 【TEMP】第 12-2g 節：一次襲擊最多死居民的幾 %（至少 1 人）；沒有士兵的民兵出兵討伐最多陣亡居民的幾 %。
    /// （原本只受「至少留一人」限制：怪物佔上風時每隻交戰的怪物殺 1.5 人，一次襲擊幾乎滅村，百年史書裡怪物是第一大死因。）
    /// </summary>
    public const int TempRaidDeathPercent = 10, TempMilitiaDeathPercent = 5;

    /// <summary>【TEMP】討伐：出兵機率、至少幾名居民、比勢力範圍遠幾格（居民組的民兵）；第 12-2e 節：有士兵的遠征軍走多遠。</summary>
    public const int TempHuntPercent = 10, TempHuntMinResidents = 20, TempHuntReach = 3, TempSoldierHuntReach = 8;

    // 第 12-2c 節：擊殺數與傷亡改由戰鬥人員、非戰鬥人員與雙方等級決定（DemoCombat）。

    /// <summary>
    /// 【TEMP】第 12-2b 節（使用者 2026-11-08：平常只能壓制或放任怪物擴張，只有出現軍隊時才會完全壓制地下城）：
    /// 居民的抵抗與討伐最多把怪物壓到每層 <see cref="TempSuppressFloorPerLayer"/> 隻，殺不光；第 12-2c 節：有等級不低於怪物的戰鬥人員（士兵）才殺得光（地下城沉寂）。
    /// </summary>
    public const int TempSuppressFloorPerLayer = 1;

    /// <summary>沒有夠強的戰鬥人員時殺不到這個數以下。</summary>
    public static int SuppressFloor(DemoDungeon dungeon) => dungeon.Layers * TempSuppressFloorPerLayer;

    private const string Namespace = "TEMP-MONSTER-v1";

    public static int Initial(DemoDungeon dungeon) => dungeon.Layers * TempInitialPerLayer;

    public static int Cap(DemoDungeon dungeon) => dungeon.Layers * TempCapPerLayer;

    /// <summary>【TEMP】舊規則的勢力範圍：2＋怪物數÷4 格，最多 4 格；沒有怪物＝0（還沒算佔據格時的近似）。</summary>
    public static int Radius(int monsters) => monsters <= 0 ? 0 : Math.Min(4, 2 + monsters / 4);

    /// <summary>【TEMP】第 12-2a 節：每隻怪物佔幾格、離地下城最遠幾格；離範圍幾格內的聚落會被襲擊。</summary>
    public const int TempCellsPerMonster = 1, TempMaxReach = 4, TempRaidReach = 1;

    /// <summary>【TEMP】第 08-42 章：海上的怪物在海上自由移動——每隻佔 2 格、最遠到 6 格（只佔海與自己的小島，不上大陸）。</summary>
    public const int TempSeaCellsPerMonster = 2, TempSeaMaxReach = 6;

    /// <summary>
    /// 第 12-2a 節（使用者 2026-11-08：地下城的勢力範圍只限怪物出去後移動、控制的範圍；範圍內不可以有人類居住，除非被討伐完畢）：
    /// 怪物佔據的格——從地下城所在格開始，往外（八方向）一格一格佔：離地下城近的先、同距離依列、欄排序；
    /// 不進水、不進人類的勢力範圍（<paramref name="human"/>）、離地下城最多 <see cref="TempMaxReach"/> 格；
    /// 佔的格數＝怪物數×<see cref="TempCellsPerMonster"/>。被人類圍住時範圍就小。沒有怪物＝空。
    /// </summary>
    /// <remarks>第 08-42 章：<paramref name="atSea"/>＝海上地下城——改成佔海（與地下城所在的小島），每隻 <see cref="TempSeaCellsPerMonster"/> 格、
    /// 最遠 <see cref="TempSeaMaxReach"/> 格。</remarks>
    public static IReadOnlyList<DemoCellRef> Claim(DemoHexWorld map, DemoCellRef dungeon, int monsters, Func<DemoCellRef, bool> human, bool atSea = false)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(human);
        var cells = new List<DemoCellRef>();
        if (monsters <= 0 || !map.Contains(dungeon.Column, dungeon.Row))
            return cells;
        var want = monsters * (atSea ? TempSeaCellsPerMonster : TempCellsPerMonster);
        var reach = atSea ? TempSeaMaxReach : TempMaxReach;
        var island = atSea ? DemoDungeons.Island(map, dungeon, DemoDungeons.TempSeaIslandCells) : null;
        bool Open(DemoCellRef n)
        {
            var cell = map.GetCell(n.Column, n.Row);
            return island is null ? cell.Terrain != DemoTerrain.Water : (cell.Terrain == DemoTerrain.Water && cell.Sea) || island.Contains(n);
        }
        var seen = new HashSet<DemoCellRef> { dungeon };
        var frontier = new List<DemoCellRef> { dungeon };
        while (frontier.Count > 0 && cells.Count < want)
        {
            // 第 08-42 章：海上的怪物照直線距離往外佔（一片圓形的海，不是方塊）。
            var next = frontier.OrderBy(c => atSea ? (c.Column - dungeon.Column) * (c.Column - dungeon.Column) + (c.Row - dungeon.Row) * (c.Row - dungeon.Row)
                    : DemoHexWorld.Distance(c, dungeon))
                .ThenBy(c => c.Row).ThenBy(c => c.Column).First();
            frontier.Remove(next);
            cells.Add(next);
            for (var dr = -1; dr <= 1; dr++)
                for (var dc = -1; dc <= 1; dc++)
                {
                    var n = new DemoCellRef(next.Column + dc, next.Row + dr);
                    if (!map.Contains(n.Column, n.Row) || !seen.Add(n) || DemoHexWorld.Distance(n, dungeon) > reach
                        || !Open(n) || human(n))
                        continue;
                    frontier.Add(n);
                }
        }
        return cells;
    }

    public static long EncodeKills(long cellId, int kills) => checked(cellId * 1000 + kills);

    public static (long CellId, int Kills) DecodeKills(long count) => (count / 1000, (int)(count % 1000));

    /// <summary>
    /// 第 12-2h 章【TEMP】獸潮（使用者 2026-11-18：遊戲的兩個重點是文明發展與人類和怪物的領地爭奪，雙方勢均力敵、輪流佔上風；獸潮可以把村莊打成廢墟）：
    /// 怪物滿員的地下城每週以 <see cref="TempSwarmPercent"/>%（黑暗、混沌時代加倍）全軍出擊，打離範圍 <see cref="TempSwarmReach"/> 格內最近的有人聚落。
    /// 守方全村迎戰；怪物被擊殺不到一半、怪物比全村的人還多、而且目標是村莊以下（3 級地下城連城鎮也攻得破），聚落被攻破、全村覆滅（之後成為遺跡，怪物的地盤擴張過去）；
    /// 但世上只剩 <see cref="TempSwarmLastStand"/> 個以下有人的聚落時，人類死守最後的據點、攻不破（文明發展是第一個重點，獸潮不會讓人類滅絕）。
    /// 守住了也最多死 <see cref="TempSwarmDeathPercent"/>%。出擊的怪物另有一半耗損在路上（散入荒野；地下城要很久才再滿員，人類有時間恢復）。
    /// </summary>
    public const int TempSwarmPercent = 4, TempSwarmReach = 6, TempSwarmDeathPercent = 25, TempSwarmSpentDivisor = 2, TempSwarmLastStand = 3;

    /// <summary>第 12-2h 章：這個時代的獸潮機率（黑暗、混沌時代怪物猖獗，機率加倍——人類與怪物輪流佔上風）。</summary>
    public static int SwarmPercent(DemoAge? age) => age switch
    {
        DemoAge.Dark or DemoAge.Chaos => TempSwarmPercent * 2,
        DemoAge.Monster => TempSwarmPercent * 5 / 2, // 第 08-95 章：魔物時代獸潮不斷（第 08-108 章：時代拉長到一百年，×3→×2.5）
        DemoAge.Conquest => TempSwarmPercent / 2, // 第 08-98 章：征服時代獸潮減半
        _ => TempSwarmPercent
    };

    /// <summary>第 12-2h 章：獸潮攻得破的聚落層級（3 級地下城連城鎮也攻得破）。</summary>
    /// <summary>
    /// 第 08-50 章【TEMP】（使用者 2026-11-18：人類與怪物的領地爭奪要看得見）：有士兵的討伐變成遠征——遠征軍每週走
    /// <see cref="TempExpeditionCellsPerWeek"/> 格到地下城，到了每週攻一層（只打這一層的怪物：剩下的怪物÷還沒打的層數），
    /// 攻到底殺光就沉寂；某一層一隻都殺不到、或各層打完還沒殺光就撤回。獸潮每週走 <see cref="TempSwarmCellsPerWeek"/> 格，到了才開打。
    /// </summary>
    /// <remarks>
    /// 第 08-67 章（使用者 2026-11-29：軍隊的棋子走太快、沒有照地形走，直接穿過海）：遠征每週 3 → 2 格，而且照陸路的路線算格數
    /// （跟征服戰爭、遷徙同一套路線段：過河走渡口、繞過海與湖，所以比直線遠）；陸路到不了、隔著海時坐船（直線，每週
    /// <see cref="TempSailCellsPerWeek"/> 格）。參考 CK3 軍隊沿省份走、上船過海，文明帝國 6 單位照地形移動、學會造船後在岸邊登船。
    /// </remarks>
    public const int TempExpeditionCellsPerWeek = 2, TempSwarmCellsPerWeek = 2, TempSailCellsPerWeek = 4;

    /// <summary>
    /// 第 08-67 章：行軍路線——陸路走得到就沿陸路（含起點與終點）；走不到（隔海、隔河沒有渡口）就是坐船的直線（<c>BySea</c>）。
    /// </summary>
    public static (IReadOnlyList<DemoCellRef> Route, bool BySea) MarchRoute(DemoHexWorld map, DemoCellRef from, DemoCellRef to)
    {
        ArgumentNullException.ThrowIfNull(map);
        if (from == to)
            return (new[] { from }, false);
        var land = DemoMigrationRoutes.FindRoute(map, from, to);
        if (land.Length >= 2)
            return (land, false);
        return (DemoRealms.WarRoute(map, from, to), true);
    }

    /// <summary>陸路走得到（同一塊陸地、有路線段相連；查地圖快取的陸路樹，不必走出整條路）。</summary>
    public static bool LandReach(DemoHexWorld map, DemoCellRef from, DemoCellRef to)
    {
        ArgumentNullException.ThrowIfNull(map);
        return from == to || (map.Contains(from.Column, from.Row) && map.Contains(to.Column, to.Row) && map.LandTree(from).ContainsKey(to));
    }

    /// <summary>第 08-50 章：從 <paramref name="from"/> 走到 <paramref name="to"/> 要幾週（至少 1 週）；第 08-67 章照行軍路線的格數，坐船照船速。</summary>
    public static int MarchWeeks(DemoHexWorld map, DemoCellRef from, DemoCellRef to, int cellsPerWeek)
    {
        var (route, bySea) = MarchRoute(map, from, to);
        var cells = Math.Max(1, route.Count - 1);
        var speed = Math.Max(1, bySea ? TempSailCellsPerWeek : cellsPerWeek);
        return Math.Max(1, (cells + speed - 1) / speed);
    }

    public static DemoSettlementTier SwarmBreaks(DemoDungeon dungeon) => dungeon.Layers >= 3 ? DemoSettlementTier.Town : DemoSettlementTier.Village;

    public static bool IsStrike(DemoSettlementEventKind kind) => kind is DemoSettlementEventKind.MonsterRaid or DemoSettlementEventKind.MonsterHunt or DemoSettlementEventKind.MonsterSwarm;

    /// <summary>
    /// 由事件推得的怪物數（依序餵入已提交的事件；<see cref="At"/> 查某週結束時的狀態）。
    /// 每個地下城記一個「基準」：從哪一週起、當時幾隻；之後每 <see cref="TempSpawnWeeks"/> 週加一隻到上限。
    /// </summary>
    public sealed class Fold
    {
        private readonly Dictionary<long, (int Week, int Count, bool Dormant)> _base = new();
        private readonly Dictionary<long, DemoMonsterTrip> _expeditions = new(), _swarms = new(); // 第 08-50 章

        /// <summary>第 12-2j 章：第 a 週之後到第 b 週（含）有幾週是黑暗時代（繁衍加倍；沒給＝沒有，測試）。</summary>
        public Func<int, int, int>? SurgeWeeks { get; init; }
        private readonly Dictionary<int, long> _killsBy = new();

        /// <summary>第 08-96 章：目前的魔王國（沒有＝null；成員地下城另外由目前的地下城推得）與上一次興起的週。</summary>
        public DemoDemonRealm? Demon { get; private set; }

        public int DemonRoseWeek { get; private set; } = int.MinValue;

        /// <summary>第 12-2c 節：這個聚落累計殺了幾隻怪物（紀錄用；第 12-2d 節起不再影響戰力）。</summary>
        public long KillsBy(int settlementId) => _killsBy.GetValueOrDefault(settlementId);

        /// <summary>餵入一筆事件（地下城清單要已包含它所屬的地下城）。</summary>
        public void Apply(DemoSettlementEvent e, Func<long, DemoDungeon?> dungeonAt)
        {
            switch (e.Kind)
            {
                case DemoSettlementEventKind.MonsterSlain:
                {
                    var (cell, kills) = DecodeKills(e.Count);
                    if (dungeonAt(cell) is not { } d)
                        return;
                    var now = Count(d, cell, e.Week);
                    _killsBy[e.SettlementId] = _killsBy.GetValueOrDefault(e.SettlementId) + kills;
                    _base[cell] = (e.Week, Math.Max(0, now - kills), false);
                    break;
                }
                case DemoSettlementEventKind.DungeonCleared when dungeonAt(e.Count) is not null:
                    _base[e.Count] = (e.Week, 0, true);
                    _expeditions.Remove(e.Count); // 第 08-50 章：殺光了，遠征結束
                    _swarms.Remove(e.Count);
                    break;
                case DemoSettlementEventKind.ExpeditionSetOut or DemoSettlementEventKind.SwarmSetOut:
                {
                    var (cell, weeks) = DecodeKills(e.Count);
                    if (dungeonAt(cell) is null)
                        return;
                    var trip = new DemoMonsterTrip(e.SettlementId, e.Week, e.Week + weeks);
                    if (e.Kind == DemoSettlementEventKind.ExpeditionSetOut)
                        _expeditions[cell] = trip;
                    else
                        _swarms[cell] = trip;
                    break;
                }
                case DemoSettlementEventKind.ExpeditionReturned:
                    _expeditions.Remove(e.Count);
                    break;
                case DemoSettlementEventKind.DungeonAwakened when dungeonAt(e.Count) is { } awake:
                    _base[e.Count] = (e.Week, Initial(awake), false);
                    break;
                case DemoSettlementEventKind.DemonRealmRose when dungeonAt(e.Count) is { } seat: // 第 08-96 章
                    Rebase(seat, e.Count, e.Week);
                    Demon = new DemoDemonRealm(e.Count, e.Week, DemoDemonRealms.NameOf(e.Count));
                    DemonRoseWeek = e.Week;
                    break;
                case DemoSettlementEventKind.DemonRealmFell when Demon?.ThroneCellId == e.Count:
                    if (dungeonAt(e.Count) is { } fallen)
                        Rebase(fallen, e.Count, e.Week);
                    Demon = null;
                    break;
                case DemoSettlementEventKind.DemonOccupied when Demon is { } realm && realm.ThroneCellId == e.Count:
                    Demon = realm with { Occupied = realm.Occupied.Add(e.SettlementId) };
                    break;
            }
        }

        /// <summary>第 08-96 章：從這一週起重新算繁衍（沉寂中的不動）。</summary>
        private void Rebase(DemoDungeon dungeon, long cellId, int week)
        {
            if (_base.TryGetValue(cellId, out var b) && b.Dormant)
                return;
            _base[cellId] = (week, Count(dungeon, cellId, week), false);
        }

        /// <summary>某週結束時的怪物數。</summary>
        public int Count(DemoDungeon dungeon, long cellId, int week)
        {
            var (from, count, dormant) = _base.TryGetValue(cellId, out var b) ? b : (dungeon.AppearedWeek, Initial(dungeon), false);
            if (dormant)
                return 0;
            var weeks = Math.Max(0, week - from);
            var surge = weeks > 0 && SurgeWeeks is { } dark ? dark(from, week) : 0; // 第 12-2j 章：黑暗時代每週算兩週
            // 第 08-96 章：魔王的巢穴召喚得更快（興起、覆滅時重設基準，前後各照各的速度）。
            var every = Demon?.ThroneCellId == cellId ? Math.Max(1, TempSpawnWeeks / DemoDemonRealms.TempThroneSpawnFactor) : TempSpawnWeeks;
            return Math.Min(Cap(dungeon), count + (weeks + surge) / every);
        }

        public DemoMonsterNest At(DemoDungeon dungeon, long cellId, int week)
        {
            var dormant = _base.TryGetValue(cellId, out var b) && b.Dormant;
            // 第 08-50 章：遠征軍從出發到最後一層打完（抵達週＋層數−1）都算在場；獸潮到抵達週為止。
            var expedition = _expeditions.TryGetValue(cellId, out var x) && week >= x.DepartWeek && week < x.ArriveWeek + dungeon.Layers - 1 ? x : null;
            var swarm = _swarms.TryGetValue(cellId, out var y) && week >= y.DepartWeek && week < y.ArriveWeek ? y : null;
            return new DemoMonsterNest(dungeon, Count(dungeon, cellId, week), dormant, dormant ? b.Week : 0)
            {
                CellId = cellId, Expedition = dormant ? null : expedition, Swarm = dormant ? null : swarm
            };
        }
    }

    /// <summary>本週怪物的行動：打在聚落的事件（與天災同一欄週帳）、擊殺、沉寂與再生。</summary>
    public sealed record Plan(
        IReadOnlyDictionary<int, DemoDisasterStrike> Strikes,
        IReadOnlyList<(int SettlementId, long CellId, int Kills, string Text)> Kills,
        IReadOnlyList<DemoMonsterNest> Cleared,
        IReadOnlyList<DemoMonsterNest> Awakened)
    {
        /// <summary>第 08-50 章：本週出發的遠征與獸潮（事件記在出兵或被盯上的聚落；人數欄＝格編號×1000＋行軍週數）。</summary>
        public IReadOnlyList<(int SettlementId, DemoSettlementEventKind Kind, long CellId, int Weeks, string Text)> Departures { get; init; }
            = Array.Empty<(int, DemoSettlementEventKind, long, int, string)>();

        /// <summary>第 08-50 章：本週撤回的遠征軍。</summary>
        public IReadOnlyList<(int SettlementId, long CellId, string Text)> Returns { get; init; } = Array.Empty<(int, long, string)>();

        /// <summary>第 08-96 章：本週被魔王軍攻破、成為魔物佔領地的聚落（王座格編號）。</summary>
        public IReadOnlyList<(int SettlementId, long ThroneCellId, string Text)> Occupied { get; init; } = Array.Empty<(int, long, string)>();

        public static Plan Empty { get; } = new(new Dictionary<int, DemoDisasterStrike>(), Array.Empty<(int, long, int, string)>(),
            Array.Empty<DemoMonsterNest>(), Array.Empty<DemoMonsterNest>());
    }

    private static ulong Draw(RngRegistry rng, int week, int slot, int k)
    {
        // 第 14-1 章第 5 項：第 256 個以後的地下城原本會和下一週的抽樣撞號；範圍內照舊，範圍外用地下城序號當鍵。
        if (slot is >= 0 and < 256 && k is >= 0 and < 16)
            return EntityLocalRandom.Create(rng, EntityId.From(1UL), RngStreams.Event, Namespace).GetUInt64(checked((ulong)week * 4096UL + (ulong)slot * 16UL + (ulong)k));
        return EntityLocalRandom.Create(rng, EntityId.From(checked((ulong)slot + 1UL)), RngStreams.Event, Namespace + "-WIDE")
            .GetUInt64(checked((ulong)week * 4096UL + (ulong)k));
    }

    /// <summary>
    /// 本週的怪物行動。<paramref name="nests"/>＝上週結束時的狀態（依地下城出現順序）；<paramref name="taken"/>＝本週已經有天災的聚落（不再承受怪物）。
    /// 希望時代、沒有地下城＝空。
    /// </summary>
    /// <remarks>
    /// 第 12-2e 節：<paramref name="force"/>＝守村的人力（本聚落自己的）；<paramref name="expedition"/>＝出兵討伐的人力
    /// （勢力的最上層聚落帶上整個勢力的士兵；沒給＝同 <paramref name="force"/>）。有士兵的遠征軍可以討伐離範圍 <see cref="TempSoldierHuntReach"/> 格內的地下城；
    /// 只有居民的民兵照舊只到 <see cref="TempHuntReach"/> 格。
    /// 第 08-50 章：有士兵的討伐（陸上）改成遠征、獸潮改成先出巢——都要走幾週才開打（見 <see cref="TempExpeditionCellsPerWeek"/>）。
    /// </remarks>
    public static Plan Roll(int week, DemoEra era, DemoHexWorld map, DemoWorldSites sites, Func<int, long> residents,
        IReadOnlyList<DemoMonsterNest> nests, IReadOnlySet<int> taken, RngRegistry rng, Func<int, DemoCombatForce>? force = null,
        Func<int, DemoCombatForce>? expedition = null,
        Func<int, DemoSettlementTier>? tierOf = null, DemoAge? age = null, // 第 12-2h 章：獸潮（攻破看聚落層級；黑暗、混沌時代較常發生）
        int lastStand = TempSwarmLastStand, // 第 12-2h 章：世上只剩幾個有人的聚落時攻不破
        Func<int, DemoDefense>? defense = null, // 第 08-34 章：城牆、塔樓（沒給＝沒有）
        Func<int, int>? healPercent = null, // 第 08-37 章：診療所、醫院讓怪物害死的人少幾 %
        Func<int, bool>? sails = null, // 第 08-42 章：出得了海的聚落（有港口，或靠海又會造船）；沒給＝沒有人出得了海
        DemoDemonRealmContext? demon = null) // 第 08-96 章：魔王國（沒有＝null）
    {
        // 第 12-2c 節：沒給人力時，成年人都算非戰鬥人員（測試與舊呼叫）。
        force ??= id => new DemoCombatForce(0, 0, residents(id));
        expedition ??= force;
        // 第 08-37 章：診療所、醫院救回一部分人（至少還是死 1 人）。
        long Healed(long lost, int whom)
        {
            var heal = Math.Clamp(healPercent?.Invoke(whom) ?? 0, 0, 90);
            return lost <= 1 || heal == 0 ? lost : Math.Max(1L, lost - lost * heal / 100);
        }
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(sites);
        ArgumentNullException.ThrowIfNull(residents);
        ArgumentNullException.ThrowIfNull(nests);
        ArgumentNullException.ThrowIfNull(taken);
        if (era == DemoEra.Hope || nests.Count == 0)
            return Plan.Empty;
        var strikes = new Dictionary<int, DemoDisasterStrike>();
        var kills = new List<(int, long, int, string)>();
        var cleared = new List<DemoMonsterNest>();
        var awakened = new List<DemoMonsterNest>();
        var living = sites.Settlements.Where(s => !s.IsRuin && residents(s.Id) > 0).OrderBy(s => s.Id).ToList();
        var overrun = 0; // 第 12-2h 章：本週已被攻破的聚落數
        var departures = new List<(int, DemoSettlementEventKind, long, int, string)>(); // 第 08-50 章
        var returns = new List<(int, long, string)>();
        var occupied = new List<(int, long, string)>(); // 第 08-96 章
        var marching = nests.Where(n => n.Expedition is not null).Select(n => n.Expedition!.SettlementId).ToHashSet();
        for (var slot = 0; slot < nests.Count; slot++)
        {
            var nest = nests[slot];
            if (nest.Dormant)
            {
                if (week - nest.DormantSinceWeek >= DormantWeeks(age)) // 第 12-2j 章：黑暗時代提早甦醒
                    awakened.Add(nest);
                continue;
            }
            var monsters = nest.Monsters;
            if (monsters <= 0)
                continue;
            // 第 12-2a 節：距離量到怪物佔據的範圍（最近的一格）；範圍內不會有聚落（人類的勢力範圍不被佔）。
            var area = nest.Area().ToList();
            int Distance(DemoSettlement s)
            {
                var home = new DemoCellRef(s.Column, s.Row);
                return area.Count == 0 ? int.MaxValue : area.Min(c => DemoHexWorld.Distance(c, home));
            }
            var left = monsters;
            // 第 08-96 章：聽命於魔王的地下城（王座的怪物再強一級）。
            var member = demon?.Members.Contains(nest.CellId) == true;
            var throne = member && demon!.ThroneCellId == nest.CellId;
            var level = DemoCombat.MonsterLevel(nest.Dungeon) + DemoAges.MonsterLevels(age) // 第 08-95 章：魔物時代怪物更強
                + (throne ? DemoDemonRealms.TempThroneLevels : 0);
            // 第 08-42 章：海上的怪物只打得到沿岸的聚落，也只有出得了海的聚落討伐得到（海戰）。
            var sea = nest.AtSea;
            // 第 08-67 章：陸上的怪物只打得到陸路走得到的聚落（不會穿過海）。
            bool Reachable(DemoSettlement s) => sea ? Coastal(map, s) : LandReach(map, nest.Dungeon.Cell, new DemoCellRef(s.Column, s.Row));
            var beast = sea ? "海怪" : "怪物";
            // 第 12-2b、12-2c 節：沒有等級不低於怪物的戰鬥人員時，最多壓到壓制下限。
            int Room(DemoCombatForce f) => DemoCombat.CanClear(f, level) ? left : Math.Max(0, left - SuppressFloor(nest.Dungeon));
            // 第 08-50 章：獸潮在路上——到了才開打；還沒到時這個地下城的怪物都在外面，不做別的事。
            var exp = nest.Expedition;
            var wave = nest.Swarm;
            if (wave is not null && week < wave.ArriveWeek)
                continue;
            DemoSettlement? prey = null;
            if (wave is not null)
            {
                var preyId = wave.SettlementId;
                prey = living.FirstOrDefault(s => s.Id == preyId && !taken.Contains(s.Id) && !strikes.ContainsKey(s.Id));
                if (prey is null)
                    continue; // 撲空：目標已無人、或本週另有災禍，怪物散回巢穴
            }
            else if (exp is null || week < exp.ArriveWeek) // 遠征軍打到城下時怪物死守，不出巢
            {
                // 第 12-2h 章：獸潮——滿員的地下城全軍出擊；第 08-50 章起先出巢、走到了才打。
                if (monsters >= (member ? Math.Max(1, Cap(nest.Dungeon) * DemoDemonRealms.TempMusterPercent / 100) : Cap(nest.Dungeon)) // 第 08-96 章：魔王軍不必滿員
                    && (nest.Dungeon.Layers >= TempSwarmMinLayers || member) // 第 12-2j 章：淺洞窟不爆獸潮（魔王軍例外）
                    && (int)(Draw(rng, week, slot, 4) % 100UL) < SwarmPercent(age))
                {
                    var reach = member ? DemoDemonRealms.TempSwarmReach : TempSwarmReach; // 第 08-96 章：魔王軍打得更遠
                    var victim = living.Where(s => !taken.Contains(s.Id) && !strikes.ContainsKey(s.Id) && Distance(s) <= reach && Reachable(s))
                        .OrderBy(Distance).ThenBy(s => s.Id).FirstOrDefault();
                    if (victim is not null)
                    {
                        var weeks = DemoAges.MarchWeeks(age, MarchWeeks(map, nest.Dungeon.Cell, new DemoCellRef(victim.Column, victim.Row), TempSwarmCellsPerWeek)); // 第 08-101 章：霜雪時代行軍慢
                        departures.Add((victim.Id, DemoSettlementEventKind.SwarmSetOut, nest.CellId, weeks, member
                            ? $"{demon!.Name}的魔王軍從{nest.Dungeon.Name}出擊（{monsters} 隻 {level} 級{beast}），朝{victim.Name}進軍，約 {weeks} 週後到"
                            : $"{nest.Dungeon.Name}的{(sea ? "海怪潮" : "獸潮")}（{monsters} 隻 {level} 級{beast}）出巢，朝{victim.Name}湧來，約 {weeks} 週後到"));
                        continue;
                    }
                }
            }
            if (prey is not null)
            {
                var guard = force(prey.Id);
                var walls = defense?.Invoke(prey.Id) ?? DemoDefense.None;
                var (hit, fallen) = DemoCombat.Clash(monsters, level, guard, defending: true, (int)(Draw(rng, week, slot, 5) % 100UL), walls.MonsterPercent);
                var slain = Math.Min(hit, Room(guard));
                var tier = tierOf?.Invoke(prey.Id) ?? DemoSettlementTier.Camp;
                var people = residents(prey.Id);
                var breaks = member && SwarmBreaks(nest.Dungeon) < DemoSettlementTier.Town ? DemoSettlementTier.Town : SwarmBreaks(nest.Dungeon); // 第 08-96 章：魔王軍攻得破城鎮
                var broken = slain * 2 < monsters && monsters * (member ? DemoDemonRealms.TempArmyWeight : 1L) > people && tier <= breaks // 怪物比全村的人還多才攻得破（第 08-96 章：魔王軍一隻抵兩人）
                    && !walls.HoldsSwarm // 第 08-34 章：城牆耐久三成以上、城門完好時攻不破
                    && living.Count - overrun > lastStand; // 世上只剩幾個有人的聚落時人類死守
                if (broken)
                    overrun++;
                var deaths = broken ? people : Healed(Math.Min(Math.Max(1L, fallen), Math.Max(1L, people * TempSwarmDeathPercent / 100)), prey.Id);
                var spent = Math.Min(monsters - slain, monsters / TempSwarmSpentDivisor);
                left -= slain + spent;
                var swarm = member ? "魔王軍" : sea ? "海怪潮" : "獸潮";
                if (broken && member) // 第 08-96 章：被魔王軍攻破的聚落成為魔物佔領地
                    occupied.Add((prey.Id, demon!.ThroneCellId, $"{prey.Name}被{demon.Name}攻佔，成為魔物佔領地"));
                strikes[prey.Id] = new DemoDisasterStrike(prey.Id, DemoSettlementEventKind.MonsterSwarm, deaths, broken
                    ? $"{nest.Dungeon.Name}的{swarm}（{monsters} 隻 {level} 級{beast}）攻破了{prey.Name}，全村覆滅"
                    : $"{nest.Dungeon.Name}的{swarm}（{monsters} 隻 {level} 級{beast}）來襲，{Defenders(guard)}{(walls.Wall is null ? "" : "據城牆")}死守，擊殺 {slain} 隻")
                {
                    Annihilate = broken
                };
                kills.Add((prey.Id, nest.CellId, slain + spent, broken
                    ? $"{nest.Dungeon.Name}的{swarm}攻破{prey.Name}，{beast}折損 {slain + spent} 隻（剩 {left} 隻）"
                    : $"擊退{nest.Dungeon.Name}的{swarm}，殺死 {slain} 隻、另有 {spent} 隻耗損（剩 {left} 隻）"));
                if (left <= 0)
                    cleared.Add(nest);
                continue;
            }
            // 第 08-50 章：遠征軍到了地下城——每週攻一層，只打這一層的怪物（剩下的÷還沒打的層數）；這一週怪物死守、不出巢。
            if (exp is not null && week >= exp.ArriveWeek)
            {
                var layer = week - exp.ArriveWeek;
                var lastLayer = layer + 1 >= nest.Dungeon.Layers;
                var homeId = exp.SettlementId;
                var home = living.FirstOrDefault(s => s.Id == homeId);
                var party = home is null ? DemoCombatForce.None : expedition(home.Id);
                if (home is null || party.Fighters <= 0)
                {
                    returns.Add((exp.SettlementId, nest.CellId, $"遠征{nest.Dungeon.Name}的軍隊失去後援，撤回"));
                    continue;
                }
                if (taken.Contains(home.Id) || strikes.ContainsKey(home.Id))
                {
                    if (lastLayer)
                        returns.Add((home.Id, nest.CellId, $"家鄉有難，遠征{nest.Dungeon.Name}的軍隊撤回"));
                    continue; // 家鄉本週另有災禍：這一層沒打
                }
                var layersLeft = Math.Max(1, nest.Dungeon.Layers - layer);
                var (hit, fallen) = DemoCombat.Clash((left + layersLeft - 1) / layersLeft, level, party, defending: false, (int)(Draw(rng, week, slot, 2) % 100UL));
                var slain = Math.Min(hit, Room(party));
                var deaths = Math.Min(fallen, Math.Max(0L, residents(home.Id) - 1));
                left -= slain;
                var floor = $"第 {layer + 1}/{nest.Dungeon.Layers} 層";
                strikes[home.Id] = new DemoDisasterStrike(home.Id, DemoSettlementEventKind.MonsterHunt, deaths,
                    $"遠征軍（{Party(party)}）攻打{nest.Dungeon.Name}{floor}，殺死 {slain} 隻 {level} 級怪物");
                kills.Add((home.Id, nest.CellId, slain, $"遠征軍攻打{nest.Dungeon.Name}{floor}，殺死 {slain} 隻怪物（剩 {left} 隻）"));
                if (left <= 0)
                    cleared.Add(nest);
                else if (slain == 0)
                    returns.Add((home.Id, nest.CellId, $"遠征軍攻不下{nest.Dungeon.Name}{floor}，撤回"));
                else if (lastLayer)
                    returns.Add((home.Id, nest.CellId, $"遠征軍打完{nest.Dungeon.Name}的 {nest.Dungeon.Layers} 層，怪物還剩 {left} 隻，撤回"));
                continue;
            }
            // 襲擊：離範圍一格內最近的有人聚落；約一半的怪物出擊，全村（戰鬥與非戰鬥人員）守村。
            var target = living.Where(s => !taken.Contains(s.Id) && !strikes.ContainsKey(s.Id) && Distance(s) <= TempRaidReach && Reachable(s))
                .OrderBy(Distance).ThenBy(s => s.Id).FirstOrDefault();
            if (target is not null && (int)(Draw(rng, week, slot, 0) % 100UL) < Math.Min(TempMaxRaidPercent, monsters * TempRaidPercentPerMonster))
            {
                var guard = force(target.Id);
                var walls = defense?.Invoke(target.Id) ?? DemoDefense.None;
                var (hit, fallen) = DemoCombat.Clash(Math.Max(1, monsters / 2), level, guard, defending: true, (int)(Draw(rng, week, slot, 3) % 100UL), walls.MonsterPercent);
                var slain = Math.Min(hit, Room(guard));
                var deathPercent = walls.Wall is null ? TempRaidDeathPercent : TempRaidDeathPercent / 2; // 第 08-34 章：有城牆一次最多死 5%
                var deaths = Healed(Math.Min(Math.Min(Math.Max(1L, fallen), Math.Max(1L, residents(target.Id) * deathPercent / 100)),
                    Math.Max(0L, residents(target.Id) - 1)), target.Id); // 第 12-2g 節：一次襲擊最多死一成
                left -= slain;
                var seaward = sea ? "從海上" : "";
                strikes[target.Id] = new DemoDisasterStrike(target.Id, DemoSettlementEventKind.MonsterRaid, deaths,
                    slain > 0 ? $"{nest.Dungeon.Name}的 {level} 級{beast}{seaward}來襲，{Defenders(guard)}{(walls.Wall is null ? "" : "據城牆")}擊殺 {slain} 隻"
                        : $"{nest.Dungeon.Name}的 {level} 級{beast}{seaward}來襲，{Defenders(guard)}只能{(walls.Wall is null ? "守住村子" : "據城牆死守")}");
                kills.Add((target.Id, nest.CellId, slain, $"擊退{nest.Dungeon.Name}的{beast}，殺死 {slain} 隻（剩 {left} 隻）"));
            }
            // 討伐：有士兵的遠征軍（勢力的士兵）走到離範圍 TempSoldierHuntReach 格內、戰力高的先；
            // 沒有士兵時，離範圍 TempHuntReach 格內人多的聚落組民兵（第 12-2e 節）。
            // 第 08-42 章：海上的怪物只能靠海戰——出得了海的聚落派船隊。
            var hunter = left <= 0 || exp is not null ? null : living.Where(s => !taken.Contains(s.Id) && !strikes.ContainsKey(s.Id)
                    && !marching.Contains(s.Id) // 第 08-50 章：一個聚落同時只派一支遠征軍
                    && (sea ? sails?.Invoke(s.Id) == true // 第 08-67 章：陸路到不了的地下城，出得了海的聚落才坐船去
                        : LandReach(map, nest.Dungeon.Cell, new DemoCellRef(s.Column, s.Row)) || sails?.Invoke(s.Id) == true)
                    && residents(s.Id) >= TempHuntMinResidents
                    && Distance(s) <= (expedition(s.Id).Fighters > 0 ? TempSoldierHuntReach + (throne ? DemoDemonRealms.TempHuntReachBonus : 0) : TempHuntReach) // 第 08-96 章：各地的軍隊來討伐魔王
                    && (DemoCombat.CanClear(expedition(s.Id), level) || left > SuppressFloor(nest.Dungeon))) // 第 08-50 章：殺不光又已壓到下限就不白跑
                .OrderByDescending(s => expedition(s.Id).Soldiers * expedition(s.Id).SoldierLevel)
                .ThenByDescending(s => residents(s.Id)).ThenBy(s => s.Id).FirstOrDefault();
            if (hunter is not null && (int)(Draw(rng, week, slot, 1) % 100UL) < TempHuntPercent
                && !sea && expedition(hunter.Id).Fighters > 0)
            {
                // 第 08-50 章：有士兵的討伐是遠征——先走到地下城，之後每週攻一層。
                var party = expedition(hunter.Id);
                var weeks = DemoAges.MarchWeeks(age, MarchWeeks(map, new DemoCellRef(hunter.Column, hunter.Row), nest.Dungeon.Cell, TempExpeditionCellsPerWeek)); // 第 08-101 章
                marching.Add(hunter.Id);
                departures.Add((hunter.Id, DemoSettlementEventKind.ExpeditionSetOut, nest.CellId, weeks,
                    $"派{Party(party)}遠征{nest.Dungeon.Name}（{nest.Dungeon.Layers} 層、{left} 隻 {level} 級怪物），約 {weeks} 週後抵達"));
            }
            else if (hunter is not null && (int)(Draw(rng, week, slot, 1) % 100UL) < TempHuntPercent)
            {
                // 民兵（沒有士兵）與海戰照舊當週打完。
                var party = expedition(hunter.Id);
                var (hit, fallen) = DemoCombat.Clash(left, level, party, defending: false, (int)(Draw(rng, week, slot, 2) % 100UL));
                var slain = Math.Min(hit, Room(party));
                var deaths = Math.Min(party.Fighters > 0 ? fallen : Math.Min(fallen, residents(hunter.Id) * TempMilitiaDeathPercent / 100),
                    Math.Max(0L, residents(hunter.Id) - 1)); // 第 12-2g 節：民兵見勢不對就撤
                left -= slain;
                strikes[hunter.Id] = new DemoDisasterStrike(hunter.Id, DemoSettlementEventKind.MonsterHunt, deaths, sea
                    ? $"派{Party(party)}的船隊出海，與{nest.Dungeon.Name}的 {level} 級海怪海戰，擊沉 {slain} 隻"
                    : $"派{Party(party)}討伐{nest.Dungeon.Name}的 {level} 級怪物，殺死 {slain} 隻");
                kills.Add((hunter.Id, nest.CellId, slain, sea ? $"海戰：擊沉{nest.Dungeon.Name}的海怪 {slain} 隻（剩 {left} 隻）"
                    : $"討伐{nest.Dungeon.Name}，殺死 {slain} 隻怪物（剩 {left} 隻）"));
            }
            if (left <= 0)
                cleared.Add(nest); // 第 12-2c 節：只有等級不低於怪物的戰鬥人員殺得光
        }
        return new Plan(strikes, kills, cleared, awakened) { Departures = departures, Returns = returns, Occupied = occupied };
    }

    private static string Defenders(DemoCombatForce f) => f.Fighters > 0 ? $"{Party(f)}帶著村民" : "村民";

    /// <summary>第 08-42 章：聚落靠海（周圍一格內有海）。</summary>
    public static bool Coastal(DemoHexWorld map, DemoSettlement s)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(s);
        for (var dr = -1; dr <= 1; dr++)
            for (var dc = -1; dc <= 1; dc++)
                if ((dr != 0 || dc != 0) && map.Contains(s.Column + dc, s.Row + dr)
                    && map.GetCell(s.Column + dc, s.Row + dr) is { Terrain: DemoTerrain.Water, Sea: true })
                    return true;
        return false;
    }

    private static string Party(DemoCombatForce f)
    {
        var parts = new List<string>();
        if (f.Soldiers > 0)
            parts.Add($"{f.SoldierLevel} 級士兵 {f.Soldiers} 人");
        return parts.Count == 0 ? "民兵" : string.Join("與", parts);
    }

    /// <summary>本週怪物的擊殺、沉寂、再生事件（接在本週其他事件之後，編號從 <paramref name="nextEventId"/> 起）。</summary>
    public static IReadOnlyList<DemoSettlementEvent> Events(Plan plan, int week, TimeSpan worldTime, DemoWorldSites sites, long nextEventId)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(sites);
        var events = new List<DemoSettlementEvent>();
        string Name(int id) => sites.Settlements.FirstOrDefault(s => s.Id == id)?.Name ?? $"#{id}";
        void Add(int settlementId, DemoSettlementEventKind kind, long count, string cause)
            => events.Add(new DemoSettlementEvent(week, worldTime, settlementId, Name(settlementId), kind, count, cause + "【TEMP】",
                EventId: checked(nextEventId + events.Count)));
        foreach (var (settlementId, cellId, slain, text) in plan.Kills.Where(k => k.Kills > 0))
            Add(settlementId, DemoSettlementEventKind.MonsterSlain, EncodeKills(cellId, slain), text);
        foreach (var (settlementId, kind, cellId, weeks, text) in plan.Departures) // 第 08-50 章
            Add(settlementId, kind, EncodeKills(cellId, weeks), text);
        foreach (var (settlementId, cellId, text) in plan.Returns)
            Add(settlementId, DemoSettlementEventKind.ExpeditionReturned, cellId, text);
        foreach (var nest in plan.Cleared)
            Add(nest.Dungeon.NearSettlementId, DemoSettlementEventKind.DungeonCleared, nest.CellId, $"{nest.Dungeon.Name}的怪物被殺光，地下城沉寂下來");
        foreach (var nest in plan.Awakened)
            Add(nest.Dungeon.NearSettlementId, DemoSettlementEventKind.DungeonAwakened, nest.CellId, $"沉寂的{nest.Dungeon.Name}又爬出了怪物");
        foreach (var (settlementId, throne, text) in plan.Occupied) // 第 08-96 章
            Add(settlementId, DemoSettlementEventKind.DemonOccupied, throne, text);
        return events;
    }
}
