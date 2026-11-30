using WorldSimulation.Core.Entity;
using WorldSimulation.Core.Rng;

namespace WorldSimulation.Core.World.Demo;

/// <summary>TEMP resource-point kinds for the V0-03B fixture only; NOT official resource definitions.</summary>
public enum DemoResourceKind
{
    /// <summary>林地（TEMP）：位於森林格。</summary>
    Woodland = 1,

    /// <summary>漁場（TEMP）：位於水域格。</summary>
    Fishery = 2,
    /// <summary>TEMP 未開發草原：不自動產農糧（第 08 章 a 節起所有情境的草原都是這種；舊「農地＝0」退場）。</summary>
    Uncultivated = 3
}

/// <summary>
/// TEMP 示範聚落。Id 由世界唯一實體 ID 分配器發號（C04／P1.0.03-a；與資源點、人口群體、隊伍、個人共用一個 ID 空間）；只會遞增、永不重用。
/// V0-06B：<paramref name="FoundedWeek"/>＝0 表示開局就存在；大於 0 表示由遷徙隊伍在該週建立（存在起始週次），
/// <paramref name="FoundedFromSettlementId"/> 是出發聚落、<paramref name="FoundedByBatchId"/> 是建立它的遷徙隊伍。
/// </summary>
public sealed record DemoSettlement(
    int Id,
    string Name,
    int Column,
    int Row,
    int FoundedWeek = 0,
    int FoundedFromSettlementId = 0,
    int FoundedByBatchId = 0,
    int RuinedWeek = 0)
{
    /// <summary>V0-06B：是否為遷徙隊伍建立的新聚落。</summary>
    public bool IsFounded => FoundedWeek > 0;

    /// <summary>第 07 章 c 節：人口連續為 0 滿 TEMP 週數後成為遺跡（保留編號與歷史；不佔格、不是遷徙目的地）。</summary>
    public bool IsRuin => RuinedWeek > 0;
}

/// <summary>TEMP 示範資源點，屬於一個示範聚落，位於該聚落所在格。Id 由世界唯一實體 ID 分配器發號。</summary>
public sealed record DemoResourcePoint(int Id, int SettlementId, DemoResourceKind Kind, int Column, int Row);

/// <summary>TEMP 示範人口群體，屬於一個示範聚落。Id 由世界唯一實體 ID 分配器發號。Size 只是示範人數，不是正式人口規則。</summary>
public sealed record DemoPopGroup(int Id, int SettlementId, int Size);

/// <summary>
/// TEMP（暫定）示範設定：聚落數量範圍、人口群體人數範圍與聚落名稱。
/// 這些值沒有定案，只供 V0-03B 示範畫面使用；不得寫回正式設定檔或 Notion 規則。
/// </summary>
public sealed record DemoSitesTempConfig(
    int MinSettlements,
    int MaxSettlements,
    int MinPopGroupSize,
    int MaxPopGroupSize,
    IReadOnlyList<string> SettlementNames)
{
    /// <summary>TEMP：2～4 個聚落（03 §3 V0-03）；人口群體 3～8 人（TEMP，未定案）。</summary>
    public static DemoSitesTempConfig Sample { get; } = new(
        MinSettlements: 2,
        MaxSettlements: 4,
        MinPopGroupSize: 3,
        MaxPopGroupSize: 8,
        SettlementNames: Array.AsReadOnly(new[] { "示範聚落甲", "示範聚落乙", "示範聚落丙", "示範聚落丁" }));

    /// <summary>
    /// 第 07-1 章 c 節【TEMP】：開局聚落數依地圖格數倍率放大（小地圖不變）；名字不夠時補「示範聚落 N」
    /// （希望時代另以 <see cref="DemoNames"/> 命名）。
    /// </summary>
    public DemoSitesTempConfig ScaledFor(DemoHexWorld map)
    {
        ArgumentNullException.ThrowIfNull(map);
        var factor = map.AreaFactor;
        if (factor <= 1) return this;
        var max = MaxSettlements * factor;
        var names = SettlementNames.Concat(Enumerable.Range(SettlementNames.Count + 1, Math.Max(0, max - SettlementNames.Count))
            .Select(i => $"示範聚落{i}")).ToArray();
        return this with { MinSettlements = MinSettlements * factor, MaxSettlements = max, SettlementNames = Array.AsReadOnly(names) };
    }
}

/// <summary>
/// V0-03B TEMP world skeleton: settlements, one resource point per settlement and one
/// population group per settlement, generated from the SAME world RngRegistry as the map.
/// Stream use (isolated from GEOGRAPHY terrain): ECOLOGY_INIT only (41A SEED_ECOLOGY_INIT, world seed) —
/// first settlement count and placement (unchanged order), THEN a second pass of population-group sizes.
/// C05（P1.0.04-a）：初始人口不再抽歷史流 POP（POP 只管出生／死亡／繁殖），只換歷史種子時地圖與初始人口完全相同。
/// Resource kind follows the settlement cell's terrain and consumes no RNG.
/// </summary>
public sealed class DemoWorldSites
{
    private DemoWorldSites(
        IReadOnlyList<DemoSettlement> settlements,
        IReadOnlyList<DemoResourcePoint> resourcePoints,
        IReadOnlyList<DemoPopGroup> popGroups, bool foragingOnly = false)
    {
        Settlements = settlements;
        ResourcePoints = resourcePoints;
        PopGroups = popGroups;
        ForagingOnly = foragingOnly;
    }

    public IReadOnlyList<DemoSettlement> Settlements { get; }

    public IReadOnlyList<DemoResourcePoint> ResourcePoints { get; }

    public IReadOnlyList<DemoPopGroup> PopGroups { get; }
    public bool ForagingOnly { get; }

    public static DemoWorldSites Generate(DemoHexWorld map, RngRegistry rng)
        => Generate(map, rng, DemoSitesTempConfig.Sample);

    /// <summary>【TEMP】第 08-2 章希望時代：開局聚落彼此至少相隔幾格（3＝不共用任何自然來源）。</summary>
    public const int TempOpeningSpacing = 3;

    /// <summary>【TEMP】第 08-2 章希望時代：開局聚落格可及自然來源的每週供應下限（開局最多 14 人約需 46）。</summary>
    public const long TempOpeningMinSupply = 60;

    /// <summary>
    /// 第 08-2 章：每個陸地格可及的自然來源每週供應合計（不含聚落自己所在格的來源；開局選址用，不看其他聚落）。
    /// </summary>
    public static Dictionary<DemoCellRef, long> OpeningReachSupply(DemoHexWorld map)
    {
        ArgumentNullException.ThrowIfNull(map);
        var supply = new Dictionary<DemoCellRef, long>();
        foreach (var source in DemoForagingWorld.Sources(map, Array.Empty<DemoCellRef>()))
            foreach (var c in DemoHexFoodCatchment.EligibleCells(map, source))
            {
                if (c.Column == source.Column && c.Row == source.Row) continue;
                var key = new DemoCellRef(c.Column, c.Row);
                supply[key] = checked(supply.GetValueOrDefault(key) + source.FoodAvailable);
            }
        return supply;
    }

    /// <summary>兩格的距離（第 08-18a 章：轉呼叫 <see cref="DemoHexWorld.Distance(DemoHexCell, DemoHexCell)"/>）。</summary>
    public static int HexDistance(DemoHexCell a, DemoHexCell b) => DemoHexWorld.Distance(a, b);

    public static DemoWorldSites Generate(DemoHexWorld map, RngRegistry rng, DemoSitesTempConfig config,
        bool foragingOnly = false, bool spaced = false)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(rng);
        ArgumentNullException.ThrowIfNull(config);
        if (config.MinSettlements < 1 || config.MaxSettlements < config.MinSettlements)
            throw new ArgumentOutOfRangeException(nameof(config), "Invalid TEMP settlement range.");
        if (config.SettlementNames is null || config.SettlementNames.Count < config.MaxSettlements)
            throw new ArgumentOutOfRangeException(nameof(config), "Not enough TEMP settlement names.");
        if (config.MinPopGroupSize < 1 || config.MaxPopGroupSize < config.MinPopGroupSize)
            throw new ArgumentOutOfRangeException(nameof(config), "Invalid TEMP population-group range.");
        if (config.MaxSettlements > map.Cells.Count)
            throw new ArgumentOutOfRangeException(nameof(config), "More settlements than map cells.");
        if (rng.GetDrawCounter(RngStreams.EcologyInit) != 0 || rng.GetDrawCounter(RngStreams.Pop) != 0)
            throw new InvalidOperationException("Demo site generation requires unused ECOLOGY_INIT and POP streams.");
        // C05：開局完全不抽 POP；地圖（GEOGRAPHY）之後只用 ECOLOGY_INIT。

        var span = (ulong)(config.MaxSettlements - config.MinSettlements + 1);
        var count = config.MinSettlements + (int)(rng.NextUInt64(RngStreams.EcologyInit) % span);

        // The player cannot live on river/water tiles; no unsafe fallback.
        var land = map.Cells.Where(c => c.Terrain != DemoTerrain.Water).ToList();
        if (land.Count < count)
            throw new InvalidOperationException("Insufficient habitable land.");

        var settlements = new List<DemoSettlement>(count);
        var resources = new List<DemoResourcePoint>(count);
        var pops = new List<DemoPopGroup>(count);

        // 第 08-1 章：自然採集世界（foragingOnly）的開局聚落只放在可取水的陸地（聚落格相鄰有水域）【TEMP 規則】，
        // 否則開局第一週就因缺水累積生存債；抽樣次數與順序不變，舊情境的位置完全不變。可取水格不夠時才退回全部陸地。
        if (foragingOnly)
        {
            // 第 08-11 章：離水 2 格內都可住（不鄰水的要挑水）。
            var habitable = land.Where(c => DemoMigrationRoutes.Habitable(map, new DemoCellRef(c.Column, c.Row))).ToList();
            if (habitable.Count >= count)
                land = habitable;
        }

        // 第 08-2 章【TEMP 規則】希望時代（spaced）：開局聚落只放在可及來源每週供應 ≥ TEMP 下限的格，
        // 並且彼此相隔 ≥ TEMP 格數（不共用任何來源）——開局不會一開始就因搶同一批來源而挨餓。
        // 抽樣次數與順序不變；符合條件的格不夠時退回上面的候選格。
        var fallback = land.ToList();
        var richPlacement = false;
        if (spaced)
        {
            var supply = OpeningReachSupply(map);
            var rich = land.Where(c => supply.GetValueOrDefault(new DemoCellRef(c.Column, c.Row)) >= TempOpeningMinSupply).ToList();
            if (rich.Count >= count)
            {
                land = rich;
                richPlacement = true;
            }
        }

        // ① Placement: same ECOLOGY_INIT draw order as before C05, so positions are unchanged for every seed.
        for (var i = 0; i < count; i++)
        {
            var pool = land;
            // 第 08-4 章【TEMP 規則】希望時代：間隔合格的宜居格用完就不再放（少放幾個聚落），
            // 不退回擠在一起的空地——大地圖開局聚落多，退回後鄰村共用來源、從第 1 年起就長期缺糧。
            if (pool.Count == 0)
            {
                count = i;
                break;
            }
            var pick = (int)(rng.NextUInt64(RngStreams.EcologyInit) % (ulong)pool.Count);
            var cell = pool[pick];
            pool.RemoveAt(pick);
            fallback.Remove(cell);
            if (spaced)
            {
                pool.RemoveAll(c => HexDistance(c, cell) < TempOpeningSpacing);
                if (pool.Count == 0 && !richPlacement)
                {
                    pool.AddRange(fallback);
                    land = pool;
                }
            }

            var id = i + 1;
            settlements.Add(new DemoSettlement(id, config.SettlementNames[i], cell.Column, cell.Row));
            resources.Add(new DemoResourcePoint(id, id, KindFor(cell.Terrain, foragingOnly), cell.Column, cell.Row));
        }

        // ② C05：初始人口群體人數，依聚落順序另起一圈，仍抽 ECOLOGY_INIT（41A SEED_ECOLOGY_INIT）。
        var popSpan = (ulong)(config.MaxPopGroupSize - config.MinPopGroupSize + 1);
        for (var i = 0; i < count; i++)
        {
            var id = i + 1;
            var size = config.MinPopGroupSize + (int)(rng.NextUInt64(RngStreams.EcologyInit) % popSpan);
            pops.Add(new DemoPopGroup(id, id, size));
        }

        return new DemoWorldSites(
            Array.AsReadOnly(settlements.ToArray()),
            Array.AsReadOnly(resources.ToArray()),
            Array.AsReadOnly(pops.ToArray()), foragingOnly);
    }

    /// <summary>
    /// C04：開局配號。依固定順序向世界唯一分配器取號：先全部聚落（生成順序，故仍為 1～N）→各聚落資源點→人口群體。
    /// 獨立於 <see cref="Generate"/>，不改亂數抽樣次數與順序。分配器必須是全新的（下一號為 1）。
    /// </summary>
    internal DemoWorldSites WithOpeningEntityIds(EntityIdAllocator ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.NextValue != 1 || Settlements.Any(s => s.IsFounded))
            throw new InvalidOperationException("Opening entity IDs need a fresh allocator and an unfounded world.");
        var settlementIds = new Dictionary<int, int>();
        var settlements = Settlements.Select(s =>
        {
            var id = DemoEntityIds.NextInt(ids);
            settlementIds[s.Id] = id;
            return s with { Id = id };
        }).ToArray();
        var points = ResourcePoints.Select(p => p with
        {
            Id = DemoEntityIds.NextInt(ids), SettlementId = settlementIds[p.SettlementId]
        }).ToArray();
        var pops = PopGroups.Select(g => g with
        {
            Id = DemoEntityIds.NextInt(ids), SettlementId = settlementIds[g.SettlementId]
        }).ToArray();
        return new DemoWorldSites(Array.AsReadOnly(settlements), Array.AsReadOnly(points), Array.AsReadOnly(pops),
            ForagingOnly);
    }

    /// <summary>C04：本世界目前所有聚落、資源點、人口群體的實體 ID。</summary>
    internal IEnumerable<long> EntityIds()
        => Settlements.Select(s => (long)s.Id).Concat(ResourcePoints.Select(p => (long)p.Id))
            .Concat(PopGroups.Select(g => (long)g.Id));

    /// <summary>C04：遷徙隊伍建立的新聚落個數（新聚落名稱「新聚落K號」的 K 依此遞增，不再拿 ID 當名字）。</summary>
    public int FoundedSettlementCount => Settlements.Count(s => s.IsFounded);

    /// <summary>
    /// V0-06B：加上一個遷徙隊伍建立的新聚落與它所在格的資源點，回傳新的唯讀副本（不改動自己）。
    /// 新聚落沒有初始人口群體：人口全部來自遷徙隊伍，記在每週人口帳的遷入（M1_SETTLE）。
    /// C04：兩個 ID 都由世界唯一分配器發號，必須大於既有全部 ID（只遞增、不重用）。
    /// </summary>
    /// <summary>第 07-1 章 b 節：換上開局聚落名（希望時代的西式奇幻音譯名）；其他資料不變。</summary>
    internal DemoWorldSites WithSettlementNames(IReadOnlyDictionary<int, string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        var settlements = Settlements.Select(s => names.TryGetValue(s.Id, out var n) ? s with { Name = n } : s).ToArray();
        return new DemoWorldSites(Array.AsReadOnly(settlements), ResourcePoints, PopGroups, ForagingOnly);
    }

    internal DemoWorldSites WithFoundedSettlement(DemoSettlement settlement, int resourcePointId, DemoHexWorld map)
    {
        ArgumentNullException.ThrowIfNull(settlement);
        ArgumentNullException.ThrowIfNull(map);
        var maxExisting = EntityIds().DefaultIfEmpty(0).Max();
        if (!settlement.IsFounded || settlement.Id <= maxExisting || resourcePointId <= settlement.Id)
            throw new InvalidOperationException("A founded settlement needs fresh entity IDs and a founding week.");
        if (SettlementAt(settlement.Column, settlement.Row) is { IsRuin: false }) // 第 12-2i 章：遺跡上可以重建
            throw new InvalidOperationException("A settlement already stands on this cell.");
        var cell = map.GetCell(settlement.Column, settlement.Row);
        if (cell.Terrain == DemoTerrain.Water)
            throw new InvalidOperationException("TEMP: settlements cannot be founded on water cells.");

        var point = new DemoResourcePoint(resourcePointId, settlement.Id, KindFor(cell.Terrain, ForagingOnly),
            settlement.Column, settlement.Row);
        return new DemoWorldSites(
            Array.AsReadOnly(Settlements.Append(settlement).ToArray()),
            Array.AsReadOnly(ResourcePoints.Append(point).ToArray()),
            PopGroups, ForagingOnly);
    }

    /// <summary>第 07 章 c 節：聚落於第 <paramref name="week"/> 週末成為遺跡。</summary>
    internal DemoWorldSites WithRuin(int settlementId, int week)
    {
        var target = Settlements.SingleOrDefault(s => s.Id == settlementId)
            ?? throw new InvalidOperationException("Unknown settlement for ruin.");
        if (target.IsRuin || week < 1 || week <= target.FoundedWeek)
            throw new InvalidOperationException("A settlement can become a ruin only once, after it was founded.");
        return new DemoWorldSites(
            Array.AsReadOnly(Settlements.Select(s => s.Id == settlementId ? s with { RuinedWeek = week } : s).ToArray()),
            ResourcePoints, PopGroups, ForagingOnly);
    }

    /// <summary>
    /// 第 07 章 c 節：第 <paramref name="week"/> 週開始時的人造佔格（已建立、尚未成為遺跡的聚落所在格）。
    /// 聚落在第 F 週末建立，從第 F＋1 週起佔格；在第 R 週末成為遺跡，從第 R＋1 週起不再佔格。
    /// </summary>
    public IReadOnlyList<DemoCellRef> OccupiedCellsAtWeek(int week)
        => Array.AsReadOnly(Settlements.Where(s => s.FoundedWeek < week && (!s.IsRuin || s.RuinedWeek >= week))
            .Select(s => new DemoCellRef(s.Column, s.Row)).ToArray());

    /// <summary>目前的人造佔格（遺跡不佔格）。</summary>
    public IReadOnlyList<DemoCellRef> OccupiedCells()
        => Array.AsReadOnly(Settlements.Where(s => !s.IsRuin).Select(s => new DemoCellRef(s.Column, s.Row)).ToArray());

    /// <summary>Settlement at the offset cell, or null. Pure query.</summary>
    private Dictionary<(int, int), DemoSettlement>? _byCell;

    /// <summary>
    /// 某格的聚落。第 12-2i 章：遺跡上可以重建，同一格可能有好幾個聚落——取最新的（重建的聚落取代遺跡；都成了遺跡就取最後一個）。
    /// 第 08-13 章第 5 節：改用第一次查詢時建立的格索引（本物件不可變，索引不會過期）。
    /// </summary>
    public DemoSettlement? SettlementAt(int column, int row)
    {
        if (_byCell is null)
        {
            var index = new Dictionary<(int, int), DemoSettlement>(Settlements.Count);
            foreach (var s in Settlements)
                if (!index.TryGetValue((s.Column, s.Row), out var earlier) || earlier.IsRuin)
                    index[(s.Column, s.Row)] = s;
            _byCell = index;
        }
        return _byCell.GetValueOrDefault((column, row));
    }

    private Dictionary<(int, int), List<DemoSettlement>>? _allByCell;

    /// <summary>
    /// 第 08-96 章：某格在第 <paramref name="week"/> 週結算時的聚落——取法同 <see cref="SettlementAt"/>，但只看當時已建立的聚落
    /// （<c>FoundedWeek &lt; week</c>），當時已成遺跡的（<c>RuinedWeek &lt; week</c>）才算遺跡。進行中的世界結果與 <see cref="SettlementAt"/> 相同；
    /// 讀檔驗證拿最後的聚落清單重算較早的週時，遺跡上後來重建的聚落不會被算進去。
    /// </summary>
    public DemoSettlement? SettlementAtWeek(int column, int row, int week)
    {
        if (_allByCell is null)
        {
            var index = new Dictionary<(int, int), List<DemoSettlement>>(Settlements.Count);
            foreach (var s in Settlements)
            {
                if (!index.TryGetValue((s.Column, s.Row), out var list))
                    index[(s.Column, s.Row)] = list = new List<DemoSettlement>(1);
                list.Add(s);
            }
            _allByCell = index;
        }
        if (!_allByCell.TryGetValue((column, row), out var here))
            return null;
        DemoSettlement? found = null;
        foreach (var s in here)
            if (s.FoundedWeek < week && (found is null || found.IsRuin && found.RuinedWeek < week))
                found = s;
        return found;
    }

    /// <summary>第 12-2i 章：還留在地上的遺跡（上面沒有重建別的聚落）。</summary>
    public bool IsStandingRuin(DemoSettlement settlement)
    {
        ArgumentNullException.ThrowIfNull(settlement);
        return settlement.IsRuin && SettlementAt(settlement.Column, settlement.Row)?.Id == settlement.Id;
    }

    /// <summary>第 12-2i 章：這個聚落重建在哪個遺跡上（同一格、在它建立之前成為遺跡的最後一個；不是重建＝null）。</summary>
    public DemoSettlement? RebuiltOn(int settlementId)
    {
        var settlement = Settlements.FirstOrDefault(s => s.Id == settlementId);
        if (settlement is null || !settlement.IsFounded)
            return null;
        return Settlements.LastOrDefault(s => s.Id != settlement.Id && s.Column == settlement.Column && s.Row == settlement.Row
            && s.IsRuin && s.RuinedWeek < settlement.FoundedWeek);
    }

    public IReadOnlyList<DemoResourcePoint> ResourcePointsOf(int settlementId)
        => Array.AsReadOnly(ResourcePoints.Where(r => r.SettlementId == settlementId).ToArray());

    public IReadOnlyList<DemoPopGroup> PopGroupsOf(int settlementId)
        => Array.AsReadOnly(PopGroups.Where(p => p.SettlementId == settlementId).ToArray());

    private static DemoResourceKind KindFor(DemoTerrain terrain, bool foragingOnly = false) => terrain switch
    {
        DemoTerrain.Grassland => DemoResourceKind.Uncultivated, // 第 08 章 a 節：草原不再自動成為農地
        DemoTerrain.Forest => DemoResourceKind.Woodland,
        DemoTerrain.Hills => DemoResourceKind.Uncultivated, // 第 06-3 章
        DemoTerrain.Water => DemoResourceKind.Fishery,
        _ => throw new InvalidOperationException("Unknown TEMP terrain value.")
    };
}
