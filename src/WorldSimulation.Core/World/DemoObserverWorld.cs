using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using WorldSimulation.Core.Entity;
using WorldSimulation.Core.History;
using WorldSimulation.Core.Rng;
using WorldSimulation.Core.Scheduling;
using WorldSimulation.Core.Time;
using WorldSimulation.Core.World.Demo;

namespace WorldSimulation.Core.World;

/// <summary>
/// Explicitly NON-CANONICAL demonstration fixture: only the TEMP world seed.
/// C05（P1.0.04-a，使用者 2026-10-14 裁決）：舊 V0-01「單一虛擬村莊每日糧食」整條退役，
/// 不再有每日人數、初始糧與每日收穫上限；世界只剩多聚落每週結算。
/// </summary>
public sealed record DemoScenario(ulong Seed)
{
    public static DemoScenario Sample(ulong seed) => new(seed);
}

/// <summary>C05：推進一日的結果；有週結算時附上該週週報（摘要見 <see cref="DemoWeekReport.Summary"/>）。</summary>
public sealed record DemoDayAdvance(int Day, TimeSpan WorldTime, DemoWeekReport? SettledWeek);

/// <summary>C05：世界時鐘狀態；<see cref="DaysElapsed"/> 由世界時間換算（不再是每日帳筆數）。</summary>
public sealed record DemoWorldSnapshot(TimeSpan WorldTime, int DaysElapsed);

/// <summary>
/// Runnable, headless Observer vertical slice driven by the existing WorldClock, Scheduler and
/// deterministic RNG (C05: the daily tick only advances the clock; no daily food line),
/// with (V0-04A) a TEMP weekly L2 settlement for every demo settlement:
/// resource regeneration → labour and production → consumption, with a resource
/// ledger and a population ledger checked before anything is published, and (V0-04B)
/// hunger debt → starvation death with append-only, caused settlement events, and (V0-06A)
/// starving settlements sending migrant batches cell by cell to a known fed settlement, and (V0-06B)
/// founding batches that turn their survivors into a new settlement on an empty cell.
/// 第 03 章 a 節：每一天經 <see cref="DemoWorldCommit"/> 以固定順序提交（排程 → 亂數 → 帳本 → 生死 → 歷史 → 發布），
/// 五個故障檢查點見 <see cref="DemoCommitStage"/>；正式狀態只在發布步驟改變。
/// It does NOT implement official population rules, EntityStore, canonical History or durability.
/// </summary>
public sealed partial class DemoObserverWorld
{
    private static readonly TimeSpan OneDay = TimeSpan.FromDays(1);
    private static readonly TimeSpan OneWeek = TimeSpan.FromDays(7);
    private const string DailyWorkKey = "DEMO_DAY_TICK"; // C05：只推進時鐘，不做帳。
    private const string WeeklyWorkKey = "DEMO_WEEKLY_SETTLEMENT";

    private readonly WorldRecipe _recipe;
    private readonly DemoWeeklyTempConfig _weekly;
    private DemoCohortDemography? _demography; // 第 07-1 章 a 節：群體人口
    /// <summary>第 08 章 a 節：土地開發狀態（與地形分離）。目前沒有開墾行動，永遠是空的。</summary>
    private DemoLandDevelopmentMap _land = DemoLandDevelopmentMap.Empty;

    // 下列欄位只在 DemoWorldCommit.PublishTo（AdvanceOneDay 的發布步驟）或建立／讀檔安裝時改變。
    private WorldClock _clock = new();
    private Scheduler _scheduler;
    private RngRegistry _rng;
    private ImmutableList<DemoWeekReport> _weeks = ImmutableList<DemoWeekReport>.Empty;
    private ImmutableSortedDictionary<int, long> _reserves;
    private ImmutableSortedDictionary<int, long> _settlementFood;
    private ImmutableSortedDictionary<int, long> _population;
    private ImmutableSortedDictionary<int, long> _hungerDebt;
    private ImmutableList<DemoMigrationBatch> _migrations = ImmutableList<DemoMigrationBatch>.Empty;
    // C04（P1.0.03-a；44H SAVE_ID）：世界唯一實體 ID 分配器的已提交快照。所有實體（聚落、資源點、人口群體、
    // 遷徙隊伍、TEMP 人類個體）共用一個 ID 空間；週內在私有副本上配號，只在發布時寫回。
    private EntityIdAllocatorSnapshot _entityIds = DemoEntityIds.Fresh;
    private DemoWorldSites _sites;
    // 第 03 章 b 節：正式追加式史庫，只經 DemoWorldCommit.StageHistory→PublishTo 增加。
    private EventHistory _history = EventHistory.Empty;
    // 第 06 章 c 節：共享採集各來源的期末存量（只列＞0）。
    private ImmutableSortedDictionary<int, long> _sourceStocks = ImmutableSortedDictionary<int, long>.Empty;
    // 第 04-1 章：分層存檔。讀檔後 _weeks 只有近期週報；之前的週數、年帳與聚落事件另存。
    private int _weekBase; // _weeks[0] 之前已提交的週數（新世界為 0）
    private ImmutableList<DemoYearSummary> _frozenYears = ImmutableList<DemoYearSummary>.Empty; // _weeks 之前完整年份的年帳
    private ImmutableList<DemoSettlementEvent> _earlierEvents = ImmutableList<DemoSettlementEvent>.Empty; // _weeks 之前的聚落事件
    private ImmutableSortedDictionary<int, DemoSettlementChronicle> _chronicle = ImmutableSortedDictionary<int, DemoSettlementChronicle>.Empty;
    private ImmutableSortedDictionary<int, long> _debtSources = ImmutableSortedDictionary<int, long>.Empty; // 聚落 → 最近一筆飢餓債來源事件
    private DemoKnowledgeState _knowledge = DemoKnowledgeState.Initial; // 第 08-6 章：知識樹與時代
    private DemoCultureState _culture = DemoCultureState.Empty; // 第 08-8 章 B1：文化
    private DemoWildlifeState _wildlife = DemoWildlifeState.Empty; // 第 12-1 章 C1：野生動物
    private DemoWorldLaws _laws = DemoWorldLaws.Default; // 第 08-19c 章：世界法則
    private ImmutableSortedDictionary<long, DemoPersonRecord> _people = DemoPersonRegister.Empty; // 第 14-1 章第 7 項：人物登記表
    private DemoBuildingsState _buildings = DemoBuildingsState.Empty; // 第 08-32 章：正式建築

    /// <summary>第 14-1 章第 7 項：用實體編號查具名人物（在任或已卸任）；沒有這個人回傳 null。</summary>
    public DemoPersonRecord? PersonRecord(long id) => _people.GetValueOrDefault(id);

    /// <summary>第 08-10k 節：世襲取名要避開的名——這一脈（父母與歷代祖先）與父母其他子女用過的名。</summary>
    private IReadOnlyCollection<string> HouseGivenNames(long parentId)
    {
        var used = new HashSet<string>(StringComparer.Ordinal);
        var seen = new HashSet<long>();
        var id = parentId;
        while (id > 0 && seen.Add(id) && _people.TryGetValue(id, out var person))
        {
            used.Add(DemoNames.GivenOf(person.Name));
            id = person.ParentId;
        }
        foreach (var child in _people.Values.Where(p => p.ParentId == parentId))
            used.Add(DemoNames.GivenOf(child.Name));
        return used;
    }

    /// <summary>第 14-1 章第 7 項：全部登記過的具名人物（依編號；只增不減）。</summary>
    public IReadOnlyCollection<DemoPersonRecord> PersonRecords => _people.Values.ToList();

    /// <summary>第 08-19c 章：世界法則（介面隨時可改；從下一個結算週起生效；存檔記下）。</summary>
    public DemoWorldLaws Laws
    {
        get => _laws;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (value == _laws)
                return;
            // 第 14-1 章第 1 項：記下切換發生在第幾週結算之後（同一週內改幾次只留最後一次；改回原樣就當沒改）。
            var week = CommittedWeeks;
            var log = _lawChanges;
            if (!log.IsEmpty && log[^1].AfterWeek == week)
                log = log.RemoveAt(log.Count - 1);
            var before = log.IsEmpty ? DemoWorldLaws.Default : log[^1].Laws;
            _lawChanges = value == before ? log : log.Add(new DemoLawChange(week, value));
            _laws = value;
        }
    }

    private ImmutableList<DemoLawChange> _lawChanges = ImmutableList<DemoLawChange>.Empty;

    /// <summary>第 14-1 章第 1 項：世界法則的切換紀錄（只追加，舊的在前；全開且從沒改過時是空的）。</summary>
    public IReadOnlyList<DemoLawChange> LawChanges => _lawChanges;

    public DemoObserverWorld(DemoScenario scenario)
        : this(scenario, DemoWeeklyTempConfig.Sample)
    {
    }

    /// <summary>以世界種子建立（歷史種子由世界種子衍生）；等同 <see cref="WorldRecipe.ForSeeds"/>(scenario.Seed)。</summary>
    public DemoObserverWorld(DemoScenario scenario, DemoWeeklyTempConfig weekly)
        : this(WorldRecipe.ForSeeds((scenario ?? throw new ArgumentNullException(nameof(scenario))).Seed), weekly)
    {
    }

    /// <summary>
    /// 第 02 章 a 節：依世界配方建立。世界種子決定地圖、聚落與初始人口；歷史種子（輸入或衍生）
    /// 只影響之後的歷史亂數流（41A SEED_WORLD、SEED_HISTORY）。
    /// </summary>
    public DemoObserverWorld(WorldRecipe recipe, DemoWeeklyTempConfig weekly)
    {
        ArgumentNullException.ThrowIfNull(recipe);
        ArgumentNullException.ThrowIfNull(weekly);
        weekly.Validate();

        _recipe = recipe;
        _weekly = weekly;
        // V0-03B: ONE world RngRegistry. The TEMP map (GEOGRAPHY) and TEMP sites (ECOLOGY_INIT only, C05)
        // are generated once here and cached. C05: nothing draws RNG at run time (RESOURCE is never
        // drawn after the opening; POP is reserved for birth/death, 41A SEED_POP).
        _rng = RngRegistry.Create(recipe.WorldSeed, recipe.HistorySeedInput);
        Map = DemoHexWorld.Generate(_rng, recipe.MapSize);
        var openingIds = new EntityIdAllocator();
        var sitesConfig = weekly.CrowdedForaging
                ? DemoSitesTempConfig.Sample with { MinPopGroupSize = 40, MaxPopGroupSize = 48 }
                // 第 08-1 章【TEMP】：人類採集世界每個開局聚落 10～14 人（含三對育齡伴侶，見 DemoCohortDemography.OpeningPerson）。
                // 診斷：6～10 人時小世界常因性別比例的隨機波動斷代；12～18 人時開局就超過附近來源，第 1 年大饑荒。
                : weekly.HumanLifecycleEnabled
                ? DemoSitesTempConfig.Sample with { MinPopGroupSize = 10, MaxPopGroupSize = 14 }
                : DemoSitesTempConfig.Sample;
        _sites = DemoWorldSites.Generate(Map, _rng, sitesConfig.ScaledFor(Map),
            weekly.SharedCatchmentEnabled, spaced: weekly.HopeEra).WithOpeningEntityIds(openingIds);

        // V0-04A TEMP opening balances: every resource point starts with the same reserve,
        // every settlement with InitialFoodPerPerson per member of its population groups.
        // V0-06A TEST scenario: the TEMP local-famine settlement starts with nothing.
        _reserves = Sites.ResourcePoints.ToImmutableSortedDictionary(
            p => p.Id, p => weekly.IsFamineSettlement(p.SettlementId) || p.Kind == DemoResourceKind.Uncultivated
                ? 0L : weekly.InitialReservePerPoint); // 第 08 章 a 節：未開發草原沒有糧食存量
        _population = Sites.Settlements.ToImmutableSortedDictionary(
            s => s.Id, s => Sites.PopGroupsOf(s.Id).Sum(p => (long)p.Size));
        _settlementFood = _population.ToImmutableSortedDictionary(
            kv => kv.Key,
            kv => weekly.IsFamineSettlement(kv.Key) ? 0L : checked(kv.Value * weekly.InitialFoodPerPerson));
        _hungerDebt = _population.ToImmutableSortedDictionary(kv => kv.Key, _ => 0L);
        // 第 07-1 章 b 節：希望時代的開局聚落取西式奇幻音譯名（世界種子決定）。
        if (weekly.HopeEra)
        {
            var names = new DemoNames(_rng);
            var taken = new HashSet<string>();
            var chosen = new Dictionary<int, string>();
            foreach (var s in _sites.Settlements)
            {
                var name = names.Settlement(Map, s, null, taken, opening: true);
                taken.Add(name);
                chosen[s.Id] = name;
            }
            _sites = _sites.WithSettlementNames(chosen);
        }
        if (weekly.HumanLifecycleEnabled)
            _demography = DemoCohortDemography.Open(
                _population.ToDictionary(p => p.Key, p => checked((int)p.Value)), DemoHumanLifecycle.Rules,
                new DemoOpeningDraws(_rng)); // 第 07 章 a 節：混齡開局（世界種子 ECOLOGY_INIT 流，不推進計數器）；第 07-1 章：只記群體人數
        if (weekly.HumanLifecycleEnabled)
            _culture = DemoCultures.Open(Map, _sites, _rng); // 第 08-8 章 B1：開局文化（RELIGION 流實體局部亂數，不推進計數器）
        if (weekly.HumanLifecycleEnabled)
            _wildlife = DemoWildlife.Open(Map, _sites, _land); // 第 12-1 章 C1：開局野生動物（承載的一半，不抽亂數）
        _entityIds = openingIds.Capture();

        _scheduler = new Scheduler(_clock);
        _scheduler.Schedule(OneDay, DailyWorkKey);
        _scheduler.Schedule(OneWeek, WeeklyWorkKey);
    }

    /// <summary>第 02 章 a 節：本世界的配方（種子、規則版本、設定雜湊、程式版本）。</summary>
    public WorldRecipe Recipe => _recipe;

    /// <summary>本世界使用的 TEMP 生存情境（以新種子重建同情境世界時沿用）。</summary>
    public DemoWeeklyTempConfig WeeklyConfig => _weekly;

    /// <summary>The cached TEMP hex map generated from this world's registry (never regenerated).</summary>
    public DemoHexWorld Map { get; }

    /// <summary>第 08 章 a 節：土地開發狀態（未開發的格不列出）。</summary>
    public DemoLandDevelopmentMap Land => _land;

    /// <summary>
    /// The TEMP settlements / resource points / population groups. Generated once from the seed;
    /// V0-06B: settlements founded by migrant batches are appended in the weekly commit (never removed,
    /// IDs never reused). Each call returns the committed, immutable copy.
    /// </summary>
    public DemoWorldSites Sites => _sites;

    /// <summary>C04：世界唯一實體 ID 分配器的下一號（已提交狀態）；任何現存或曾存在的實體 ID 都小於它。</summary>
    public ulong EntityIdNextValue => _entityIds.NextValue;

    /// <summary>TEST ONLY: invoked at each commit checkpoint so tests can inject a mid-commit failure.</summary>
    internal Action<DemoCommitStage>? FaultInjector { get; set; }

    public DemoWorldSnapshot Snapshot() => new(_clock.Now, DaysOf(_clock.Now));

    /// <summary>C05：十條亂數流的已提交狀態（唯讀副本，依 <see cref="RngStreams.All"/> 順序；給 Godot／CLI 比對）。</summary>
    public IReadOnlyList<RngStreamState> RngState() => _rng.Capture().Streams.ToArray();

    private static int DaysOf(TimeSpan worldTime) => checked((int)(worldTime.Ticks / OneDay.Ticks));

    /// <summary>第 03 章 b 節：正式追加式史庫（唯讀、不可變；只有提交能追加）。</summary>
    public EventHistory EventHistory => _history;

    /// <summary>
    /// 保留在世界裡的已提交週報，舊的在前（獨立副本）。新世界從第 1 週起全部保留；
    /// 第 04-1 章：讀檔後的世界只有存檔時的近期週報（第 <see cref="FirstRetainedWeek"/> 週起），之前的只剩年帳與事件。
    /// </summary>
    public IReadOnlyList<DemoWeekReport> WeekReports()
        => Array.AsReadOnly(_weeks.ToArray());

    /// <summary>第 04-1 章：已提交的週結算總數（含讀檔前、不在 <see cref="WeekReports"/> 裡的週）。</summary>
    public int CommittedWeeks => checked(_weekBase + _weeks.Count);

    /// <summary>第 04-1 章：<see cref="WeekReports"/> 第一份的週次（新世界＝1）。</summary>
    public int FirstRetainedWeek => _weekBase + 1;

    /// <summary>第 04-1 章：年帳（第 1 年起到目前；讀檔前的年份由存檔提供）。一年 365 日。</summary>
    public IReadOnlyList<DemoYearSummary> YearSummaries()
        => _frozenYears.Concat(DemoYearLedger.FromWeeks(_weeks, DemoSettlementHistory.DaysPerYear, Snapshot().DaysElapsed,
            firstYear: _frozenYears.Count + 1)).ToList().AsReadOnly();

    /// <summary>第 04-1 章：全部聚落事件的因果索引（讀檔前的較早事件只建索引；近期週報照常檢查）。</summary>
    public DemoCausalIndex BuildCausalIndex() => DemoCausalIndex.Build(_earlierEvents, _weeks);

    /// <summary>第 08-6 章：知識樹（各聚落研究進度與已習得的技術）與目前時代。</summary>
    public DemoKnowledgeState Knowledge => _knowledge;

    /// <summary>第 08-8 章 B1：文化（只有人類繁衍世界有）。</summary>
    public DemoCultureState Culture => _culture;

    /// <summary>第 12-1 章 C1：野生動物（聚合）。</summary>
    public DemoWildlifeState Wildlife => _wildlife;

    /// <summary>第 08-32 章：全世界的建築（施工中、完成、毀損）與聚落的建材庫存。</summary>
    public DemoBuildingsState Buildings => _buildings;

    /// <summary>第 08-32 章：某聚落的建築（還沒有紀錄＝null）。</summary>
    public DemoHolding? HoldingOf(int settlementId) => _buildings.Of(settlementId);

    /// <summary>第 08-34 章：某聚落的城防（由目前的城牆、城門、塔樓算出；週結算時用的是上一週的建築）。</summary>
    public DemoDefense Defense(int settlementId) => DemoDefense.Of(_buildings.Of(settlementId));

    /// <summary>第 08-37 章：某聚落完好的建築帶來的加成（研究、存糧、施工、士兵、醫護）。只讀。</summary>
    public DemoBuildingBonus BuildingBonus(int settlementId) => DemoBuildingBonus.Of(_buildings.Of(settlementId));

    /// <summary>第 08-37 章：全世界的建築加成（同一次查詢內沿用；研究每個技術都會問一次）。</summary>
    private Func<int, DemoBuildingBonus> BuildingBonuses()
    {
        var cache = new Dictionary<int, DemoBuildingBonus>();
        return id => cache.TryGetValue(id, out var known) ? known : (cache[id] = BuildingBonus(id));
    }

    /// <summary>
    /// 第 08-33 章：領地面板的資料——建築、等級、附近已開墾的農田塊數、附近地形、正在蓋的住宅種類、居民數（聚落不存在＝null）。
    /// 只讀，不改世界。
    /// </summary>
    public DemoHoldingScene? HoldingScene(int settlementId)
    {
        var site = _sites.Settlements.FirstOrDefault(s => s.Id == settlementId);
        if (site is null)
            return null;
        var tier = ChronicleOf(settlementId).Tier;
        var fields = site.IsRuin ? 0 : DemoBuildings.FieldsNear(_land, _sites.Settlements.Where(s => !s.IsRuin)).GetValueOrDefault(settlementId);
        var house = DemoBuildings.HouseFor(tier, tech => DemoTechCatalog.Contains(tech) && _knowledge.Knows(settlementId, DemoTechnology.Of(tech)));
        return new DemoHoldingScene(site, tier, _buildings.Of(settlementId) ?? DemoHolding.EmptyFor(settlementId), fields,
            DemoBuildings.NearbyOf(Map, site, MeteoriteOre), house, _population.GetValueOrDefault(settlementId))
        {
            Progress = TierProgress(settlementId) // 第 08-36 章
        };
    }

    /// <summary>
    /// 第 08-36 章：升下一級還差什麼（人口、本級設施的解鎖與建築、首都另需王權）；首都、遺跡、不存在＝null。只讀。
    /// </summary>
    public DemoTierProgress? TierProgress(int settlementId)
    {
        var site = _sites.Settlements.FirstOrDefault(s => s.Id == settlementId);
        if (site is null || site.IsRuin)
            return null;
        var roles = RepresentativesOf(settlementId).Select(r => r.Role).ToHashSet();
        return DemoTierProgress.Of(ChronicleOf(settlementId).Tier, _population.GetValueOrDefault(settlementId), _buildings.Of(settlementId),
            roles.Contains, tech => DemoTechCatalog.Contains(tech) && _knowledge.Knows(settlementId, DemoTechnology.Of(tech)));
    }

    /// <summary>第 08-6 章：目前時代。</summary>
    public DemoEra Era => _knowledge.Era;

    /// <summary>第 08-6c 章：目前的世界時代（由歷史種子的輪替表推得，不另存）。</summary>
    public DemoAge Age => AgeAtWeek(CommittedWeeks);

    /// <summary>第 08-6c 章：每週的世界時代（記下來，免得每個食物來源、每個聚落都重算一次輪替表）。</summary>
    private readonly Dictionary<int, DemoAge> _ageAt = new();

    private ImmutableList<DemoAgeChange> _ageChanges = ImmutableList<DemoAgeChange>.Empty;

    /// <summary>第 08-6c 章：世界法則視窗指定時代的紀錄（只追加，舊的在前；從沒指定過時是空的）。</summary>
    public IReadOnlyList<DemoAgeChange> AgeChanges => _ageChanges;

    /// <summary>
    /// 第 08-6c 章：世界法則視窗指定的時代（null＝自動輪替）。從下一個結算週起生效，指定的時代一直持續到改回自動輪替；存檔記下。
    /// 同一週內改幾次只留最後一次，改回原樣就當沒改（同世界法則的切換）。
    /// </summary>
    public DemoAge? AgeSetting
    {
        get => _ageChanges.IsEmpty ? null : _ageChanges[^1].Age;
        set
        {
            if (value is { } age && !Enum.IsDefined(age))
                throw new ArgumentOutOfRangeException(nameof(value));
            var week = CommittedWeeks;
            var log = _ageChanges;
            if (!log.IsEmpty && log[^1].AfterWeek == week)
                log = log.RemoveAt(log.Count - 1);
            var before = log.IsEmpty ? null : log[^1].Age;
            if (value != before)
                log = log.Add(new DemoAgeChange(week, value));
            InstallAgeChanges(log);
        }
    }

    /// <summary>換掉指定時代的紀錄（每週時代的快取一併清掉）。</summary>
    private void InstallAgeChanges(ImmutableList<DemoAgeChange> changes)
    {
        lock (_ageAt)
        {
            _ageChanges = changes;
            _ageAt.Clear();
        }
    }

    /// <summary>第 08-6c 章：第 <paramref name="week"/> 週結算時的世界時代。</summary>
    public DemoAge AgeAtWeek(int week)
    {
        lock (_ageAt)
        {
            if (_ageAt.TryGetValue(week, out var known))
                return known;
            if (_ageAt.Count > 4096)
                _ageAt.Clear();
            return _ageAt[week] = DemoAges.AtWeek(_rng, _ageChanges, week);
        }
    }

    /// <summary>
    /// 第 08-6c 章：從第 1 年到目前為止經歷的世界時代（最後一段是目前的時代，結束年份是預定的；
    /// 指定而不再輪替的時代結束於 <see cref="DemoAges.Forever"/>）。
    /// </summary>
    public IReadOnlyList<DemoAgeSpan> Ages() => DemoAges.Schedule(_rng, _ageChanges, Math.Max(1, CommittedWeeks));

    /// <summary>第 04-1 章：聚落自己記得的小史（沒有紀錄＝空）。</summary>
    public DemoSettlementChronicle ChronicleOf(int settlementId)
        => _chronicle.GetValueOrDefault(settlementId) ?? DemoSettlementChronicle.Empty;

    /// <summary>The most recent weekly settlement, or null before the first one (day 7).</summary>
    public DemoWeekReport? LatestWeek => _weeks.IsEmpty ? null : _weeks[_weeks.Count - 1];

    /// <summary>Whether this playable TEMP world uses 20/5 shared forest and river food sources.</summary>
    public bool UsesSharedForaging => _weekly.SharedCatchmentEnabled;

    public IReadOnlyList<DemoCatchmentFoodSource> SharedFoodSources()
        => UsesSharedForaging ? DemoForagingWorld.Sources(Map, _sites, _land) : Array.Empty<DemoCatchmentFoodSource>();

    public bool IsMainRiverCell(int column, int row)
        => UsesSharedForaging && DemoForagingWorld.MainRiverTiles(Map).Contains(new DemoCellRef(column, row));

    /// <summary>
    /// 第 04 章 c 節：最近一週的共享採集分配，讀已提交的來源帳（不重算）。
    /// 未滿足需求＝需求（期初人口×每人消耗）－實採。
    /// </summary>
    public DemoCatchmentFoodResult? LatestSharedHarvest()
    {
        if (!UsesSharedForaging || LatestWeek is not { } week) return null;
        var harvests = week.Sources.SelectMany(x => x.Shares.Select(share => new DemoCatchmentHarvest(x.SourceId, share.SettlementId, share.Food)))
            .ToArray();
        var unmet = week.Settlements.ToDictionary(l => l.SettlementId,
            l => Math.Max(0, checked(l.FoodConsumed + l.FoodShortage) - l.Harvested));
        var unharvested = week.Sources.ToDictionary(x => x.SourceId, x => x.Unharvested);
        return new DemoCatchmentFoodResult(Array.AsReadOnly(harvests), unmet, unharvested);
    }

    /// <summary>第 04 章 c 節：依目前地圖與最近一週期初人口重算共享分配（只供冒煙與測試比對來源帳）。</summary>
    public DemoCatchmentFoodResult? RecomputeLatestSharedHarvest()
    {
        if (!UsesSharedForaging || LatestWeek is not { } week) return null;
        var opening = week.Settlements.ToDictionary(l => l.SettlementId, l => l.PopulationOpening);
        // 第 06 章 c 節：可採量用帳上的期初存量＋再生（存量本身由逐週帳鏈決定）。
        var available = week.Sources.Select(x => new DemoCatchmentFoodSource(x.SourceId, x.Column, x.Row, x.Kind, x.FoodAvailable)).ToArray();
        // 第 06 章 d 節：採集勞力＝成年人－取水者；需求＝本週需求（兒童半份）＝消耗＋缺糧。
        return DemoForagingWorld.Allocate(Map, _sites, opening, _weekly,
            week.Settlements.ToDictionary(l => l.SettlementId,
                l => (l.AdultWorkersOpening < 0 ? l.PopulationOpening : l.AdultWorkersOpening) - l.WaterCarriers), available,
            // 第 08-1 章：人類採集世界的要求量含補存糧（DemoCrowding.Claim，期初存糧＝帳上期初）。
            foodNeeded: week.Settlements.ToDictionary(l => l.SettlementId,
                l => DemoCrowding.Claim(_weekly.HumanLifecycleEnabled, l.FoodConsumed + l.FoodShortage, l.FoodOpening)),
            baseNeeds: _weekly.HumanLifecycleEnabled
                ? week.Settlements.ToDictionary(l => l.SettlementId, l => l.FoodConsumed + l.FoodShortage) : null);
    }

    /// <summary>Current TEMP food stock of a demo settlement.</summary>
    public long SettlementFood(int settlementId) => _settlementFood[settlementId];

    /// <summary>Current TEMP reserve of a demo resource point.</summary>
    public long ResourceReserve(int resourcePointId) => _reserves[resourcePointId];

    /// <summary>
    /// Current TEMP population of a demo settlement. Starts as the sum of its population
    /// groups; V0-04B starvation deaths are subtracted through the weekly population ledger.
    /// </summary>
    public long SettlementPopulation(int settlementId) => _population[settlementId];

    /// <summary>
    /// #103：各聚落「長期資源再生 vs 目前需求」的 TEMP 描述性估計（依聚落編號排序）。純讀取，不改世界、不產生糧食。
    /// </summary>
    private DemoMapCapacity? _mapCapacity;

    /// <summary>第 08-1 章：地圖理論承載上限（TEMP 估計；只由地圖與設定決定，不是世界狀態）。</summary>
    public DemoMapCapacity MapCapacity => _mapCapacity ??= DemoMapCapacity.For(Map, _weekly);

    public IReadOnlyList<DemoSettlementCapacity> SettlementCapacities()
        => DemoCarryingCapacity.Of(_sites, _weekly, SettlementPopulation, ResourceReserve, SettlementFood, SettlementHungerDebt);

    /// <summary>V0-04B: current TEMP hunger debt (unmet food demand not yet recovered).</summary>
    public long SettlementHungerDebt(int settlementId) => _hungerDebt[settlementId];

    /// <summary>
    /// V0-04B (#59): a settlement with people is starving while it carries hunger debt OR its latest
    /// committed week had unmet food demand (45C FOOD_UNMET). Starvation deaths can remove all the
    /// debt in the same week the shortage happened; that week must still read as starving.
    /// </summary>
    public bool IsStarving(int settlementId)
        => _population[settlementId] > 0
        && (_hungerDebt[settlementId] > 0 || LatestWeekShortage(settlementId) > 0);

    /// <summary>V0-04B (#59): unmet food demand of the settlement in the latest committed week (0 before day 7).</summary>
    public long LatestWeekShortage(int settlementId)
        => LatestWeek?.Settlements.FirstOrDefault(l => l.SettlementId == settlementId)?.FoodShortage ?? 0;

    /// <summary>
    /// C07（P1.0.01-b）：觀察者點格查詢。唯讀投影，每次重算；不改世界、不消耗亂數。
    /// 越界拋 <see cref="ArgumentOutOfRangeException"/>（小地圖 12×8；第 07-1 章 c 節起依地圖尺寸）。Godot 與 CLI `cell` 共用。
    /// </summary>
    public DemoCellView QueryCell(int column, int row) => DemoCellQuery.Build(this, column, row);

    /// <summary>第 08-11 章：給玩家看的分頁詳情（不含座標、路線、供應量等數值）。</summary>
    public DemoPlayerDetail PlayerDetail(int column, int row) => DemoPlayerDetail.Of(this, column, row);

    /// <summary>第 08-16 章第 15 節：文化頁、信仰頁（不存在＝null）。</summary>
    public DemoPlayerDetail? CultureDetail(int cultureId) => DemoBeliefDetail.Culture(this, cultureId);

    public DemoPlayerDetail? FaithDetail(int faithId) => DemoBeliefDetail.Faith(this, faithId);

    /// <summary>V0-06A: migrant batches currently travelling between settlements (detached copy).</summary>
    public IReadOnlyList<DemoMigrationBatch> MigrationsInTransit()
        => Array.AsReadOnly(_migrations.ToArray());

    /// <summary>V0-06A: people currently travelling (counted once: not in any settlement).</summary>
    public long PopulationInTransit => _migrations.Sum(b => b.People);

    /// <summary>
    /// #61 TEST hook: run the NEXT week's settlement on the current committed state with a chosen set of
    /// published reports (to prove MIG_PULL uses only news that has arrived). Pure: publishes nothing.
    /// </summary>
    internal DemoWeeklyOutcome SettleNextWeekForTest(IReadOnlyList<DemoWeekReport> publishedWeeks)
    {
        var week = checked(CommittedWeeks + 1);
        return DemoWeeklySettlement.Settle(
            week, TimeSpan.FromDays(7L * week), Map, _sites,
            _reserves, _settlementFood, _population, _hungerDebt,
            _migrations, _entityIds, publishedWeeks, _weekly, sourceStocks: _sourceStocks,
            firstEventId: checked(_history.LastEventId + 1), debtSourceOf: DebtSourceOf);
    }

    /// <summary>第 06 章 c 節：共享採集各來源目前存量（未採累積；沒有＝0）。</summary>
    public long SourceStock(int sourceId) => _sourceStocks.GetValueOrDefault(sourceId);

    /// <summary>#61: people living in settlements (sum of every settlement's current population).</summary>
    public long SettledPopulation => _population.Values.Sum();

    /// <summary>#61: world population = settled + in transit (each person counted once).</summary>
    public long WorldPopulation => checked(SettledPopulation + PopulationInTransit);

    /// <summary>The actual born/aged human cohort in this TEMP world; null in legacy scenarios.</summary>
    public DemoCohortSnapshot? HumanPopulationSnapshot => _demography?.Snapshot();

    /// <summary>第 07-1 章 a 節：某地人口結構（定居者 batchId＝0）；非人類繁衍世界為 null。</summary>
    public DemoCohortStats? PopulationStats(int settlementId, int batchId = 0)
        => _demography?.StatsOf(settlementId, batchId, Snapshot().DaysElapsed, DemoHumanLifecycle.Rules);

    /// <summary>第 07-1 章 b 節：某聚落在任的代表人物（村長、產業代表）；沒有則為空。</summary>
    public IReadOnlyList<DemoRepresentative> RepresentativesOf(int settlementId)
        => _demography?.Representatives.Where(r => r.SettlementId == settlementId).OrderBy(r => r.Role).ToList()
            ?? (IReadOnlyList<DemoRepresentative>)Array.Empty<DemoRepresentative>();

    /// <summary>第 07-1 章 a 節：全世界人口結構；非人類繁衍世界為 null。</summary>
    public DemoCohortStats? WorldPopulationStats
        => _demography?.WorldStats(Snapshot().DaysElapsed, DemoHumanLifecycle.Rules);

    /// <summary>V0-06A: food carried by travelling migrant batches.</summary>
    public long FoodInTransit => _migrations.Sum(b => b.Food);

    /// <summary>
    /// All committed settlement events (V0-04B hunger, starvation death, recovery; V0-06A emigration,
    /// arrival, death on the road), oldest first.
    /// </summary>
    public IReadOnlyList<DemoSettlementEvent> SettlementEvents()
        => Array.AsReadOnly(_earlierEvents.Concat(_weeks.SelectMany(w => w.Events)).ToArray()); // 第 04-1 章：含讀檔前的事件

    private HashSet<DemoCellRef> _oreCache = new();
    private int _oreCacheWeek = -1;
    private int _oreCacheEarlier = -1;

    /// <summary>
    /// 第 12-1 章：隕石留下的礦脈格（由已提交的「隕石礦脈」事件推得；地圖本身不可變）。
    /// 快取只往後掃新提交的週報；讀檔或週報視窗改變時整個重算。
    /// </summary>
    public IReadOnlySet<DemoCellRef> MeteoriteOre
    {
        get
        {
            var firstWeek = FirstRetainedWeek; // 還沒有週報時也用真實的起點（原本用 int.MaxValue，第一週查詢後快取就不再更新）
            if (_oreCacheEarlier != _earlierEvents.Count || _oreCacheWeek < firstWeek - 1)
            {
                _oreCache = DemoDisasters.OreCells(_earlierEvents, Map).ToHashSet();
                _oreCacheEarlier = _earlierEvents.Count;
                _oreCacheWeek = firstWeek - 1;
            }
            foreach (var w in _weeks.Where(w => w.Week > _oreCacheWeek))
            {
                _oreCache.UnionWith(DemoDisasters.OreCells(w.Events, Map));
                _oreCacheWeek = w.Week;
            }
            return _oreCache;
        }
    }

    private List<DemoDungeon> _dungeonCache = new();
    private int _dungeonCacheWeek = -1;
    private int _dungeonCacheEarlier = -1;

    /// <summary>
    /// 第 12-1 章 C4：世界上的地下城（由已提交的「地下城出現」事件推得，名字與層數重算；不另存）。
    /// 快取方式同 <see cref="MeteoriteOre"/>。
    /// </summary>
    public IReadOnlyList<DemoDungeon> Dungeons
    {
        get
        {
            var firstWeek = FirstRetainedWeek; // 還沒有週報時也用真實的起點（原本用 int.MaxValue，第一週查詢後快取就不再更新）
            if (_dungeonCacheEarlier != _earlierEvents.Count || _dungeonCacheWeek < firstWeek - 1)
            {
                _dungeonCache = new List<DemoDungeon>();
                DemoDungeons.Collect(_earlierEvents, Map, _rng, _dungeonCache);
                _dungeonCacheEarlier = _earlierEvents.Count;
                _dungeonCacheWeek = firstWeek - 1;
            }
            foreach (var w in _weeks.Where(w => w.Week > _dungeonCacheWeek))
            {
                DemoDungeons.Collect(w.Events, Map, _rng, _dungeonCache);
                _dungeonCacheWeek = w.Week;
            }
            return _dungeonCache;
        }
    }

    private DemoMonsters.Fold _monsterFold = new();
    private DemoTerritoryMap? _territory;
    private object? _territorySites;
    private int _territoryWeek = -1;

    /// <summary>
    /// 第 08-19 章、第 08-19a 章：目前的勢力範圍與隸屬——格的歸屬依聚落的建築、工作地與人走的路（農田與開墾地、伐木、採礦、獵場），
    /// 隸屬依層級的影響範圍。同一週、同一份聚落沿用。不存檔（由世界狀態推得）。
    /// </summary>
    public DemoTerritoryMap Territory()
    {
        if (_territory is not null && ReferenceEquals(_territorySites, _sites) && _territoryWeek == CommittedWeeks)
            return _territory;
        var hunting = DemoTechnology.Of(DemoWildlife.HuntingTech);
        _territory = DemoTerritory.Compute(Map, _sites, id => ChronicleOf(id).Tier,
            new DemoTerritoryWork(_land, _wildlife.Spells, CommittedWeeks, id => _knowledge.Knows(id, hunting)),
            _demography is null ? null : Realms().Liege); // 第 08-19b 章：隸屬由歸附、獨立事件推得
        _territorySites = _sites;
        _territoryWeek = CommittedWeeks;
        return _territory;
    }

    /// <summary>
    /// 第 12-2e 節：出兵討伐的人力——勢力的最上層聚落帶上整個勢力（直屬與間接）的士兵，等級取最高的；其他聚落只有自己的。
    /// 守村照舊只用本聚落的人力。
    /// </summary>
    private Func<int, DemoCombatForce> ExpeditionForces(Func<int, DemoCombatForce> local)
    {
        var lieges = Realms().Liege;
        var living = _sites.Settlements.Where(s => !s.IsRuin).Select(s => s.Id).ToList();
        var cache = new Dictionary<int, DemoCombatForce>();
        return id =>
        {
            if (cache.TryGetValue(id, out var known))
                return known;
            var own = local(id);
            if (lieges.ContainsKey(id))
                return cache[id] = own;
            var members = living.Where(m => m != id && DemoRealms.Top(m, lieges) == id).Select(local).Where(f => f.Soldiers > 0).ToList();
            if (members.Count == 0)
                return cache[id] = own;
            var level = Math.Max(own.Soldiers > 0 ? own.SoldierLevel : 0, members.Max(f => f.SoldierLevel));
            return cache[id] = own with { Soldiers = own.Soldiers + members.Sum(f => f.Soldiers), SoldierLevel = level };
        };
    }

    /// <summary>第 12-2c、12-2d 節：各聚落對付怪物的人力（士兵與等級、非戰鬥人員；同一次查詢內沿用）。</summary>
    private Func<int, DemoCombatForce> CombatForces(IReadOnlyList<DemoMonsterNest> nests)
    {
        var cache = new Dictionary<int, DemoCombatForce>();
        return id =>
        {
            if (cache.TryGetValue(id, out var known))
                return known;
            var site = _sites.Settlements.FirstOrDefault(s => s.Id == id);
            if (_demography is null || site is null || site.IsRuin)
                return cache[id] = DemoCombatForce.None;
            return cache[id] = DemoCombat.Force(_demography.AdultsIn(id, DemoHumanLifecycle.Rules), ChronicleOf(id).Tier,
                tech => DemoTechCatalog.All.Any(n => n.Id == tech) && _knowledge.Knows(id, DemoTechnology.Of(tech)),
                _demography.Representatives.Any(r => r.Role == DemoRepresentativeRole.Hero && r.SettlementId == id), // 第 08-10i 章：英雄在世，士兵等級 +1
                DemoAges.SoldierLevels(AgeAtWeek(checked(CommittedWeeks + 1))), // 第 08-6c 章：奇蹟時代士兵 +1
                BuildingBonus(id).SoldierPercent + DemoAges.SoldierPercent(AgeAtWeek(checked(CommittedWeeks + 1)))); // 第 08-37 章：兵營、靶場、馬廄；第 08-98 章：征服時代士兵 +50%
        };
    }

    /// <summary>第 12-2c 節：聚落詳情用的人力。</summary>
    public DemoCombatForce CombatForceOf(int settlementId) => CombatForces(MonsterNests(CommittedWeeks))(settlementId);

    /// <summary>第 12-2f 節：這個聚落出兵討伐時的人力（勢力的最上層聚落帶上整個勢力的士兵）。</summary>
    public DemoCombatForce ExpeditionForceOf(int settlementId)
        => ExpeditionForces(CombatForces(MonsterNests(CommittedWeeks)))(settlementId);

    /// <summary>第 08-19d 章：時代進度條（只讀）。</summary>
    public DemoEraProgress EraProgress() => DemoEraProgress.Of(this);

    /// <summary>第 08-19b 章：算忠誠度與兵力用的世界狀態。</summary>
    private DemoRealmContext RealmContext(DemoWorldSites sites, Func<int, long> residents, DemoCultureState culture,
        IReadOnlyList<DemoRepresentative>? representatives = null)
    {
        var leaders = Leaders(representatives);
        return new(sites, residents, culture.MainCultureOf, culture.Faith.MainFaithOf, id => ChronicleOf(id).Tier,
            id => culture.MainCultureOf(id) is { } c && culture.Culture(c)?.Traits.Contains("CT_STRONG_RULE") == true)
        {
            Leader = id => leaders.GetValueOrDefault(id), // 第 08-19f 章：國王＝王座所在聚落的村長
            Known = KnownResidents(sites, residents), // 第 14-1 章★4：別人的兵力只知道舊消息
            AgeOfWeek = AgeAtWeek, // 第 08-6c 章：混沌時代忠誠降低
            FaithHostility = (a, b) => DemoFaiths.Hostility(culture.Faith, a, b), // 第 08-22g 章：同源的信仰誤入歧途、不同源的敵對
            HolySiteOf = id => culture.Faith.Faith(id)?.HolySite, // 第 08-82 章：聖地之戰
            HolyKeeperOf = culture.Faith.KeeperOf, // 第 08-94 章：聖地的持有信仰
            HolySiteOpen = culture.Faith.HolySiteOpen, // 第 08-94 章：這個百年還沒打過
            Defense = Defense, // 第 08-34 章：圍城週數依城牆增減
            Map = Map, // 第 08-45 章：行軍
            Hegemon = Hegemon() // 第 08-98 章：征服時代的霸主
        };
    }

    /// <summary>第 08-22g 章：聚落的直屬上級（沒有＝null）。</summary>
    private static Func<int, int?> LiegeOf(DemoRealms.Fold fold) => id => fold.Liege.TryGetValue(id, out var liege) ? (int?)liege : null;

    /// <summary>第 08-24 章：世上的王國（不隸屬他人、首都、會王權、勢力裡兩個以上臣屬聚落；第 08-19d 章的條件），編號小的在前。</summary>
    public IReadOnlyList<int> KingdomHeads()
    {
        if (_demography is null)
            return Array.Empty<int>();
        var kingship = DemoTechnology.Of(DemoSettlementHistory.CapitalTechId);
        var alive = Sites.Settlements.Where(s => !s.IsRuin && SettlementPopulation(s.Id) > 0).Select(s => s.Id);
        return DemoEraProgress.Kingdoms(Realms().Liege, alive, id => ChronicleOf(id).Tier, id => Knowledge.Knows(id, kingship));
    }

    /// <summary>第 08-24 章：各聚落的直屬臣屬聚落數（已提交的隸屬；研究稅制、王權的從業條件）。</summary>
    private Func<int, int> VassalCounts()
    {
        if (_demography is null)
            return _ => 0;
        var counts = Realms().Liege.GroupBy(kv => kv.Value).ToDictionary(g => g.Key, g => g.Count());
        return id => counts.GetValueOrDefault(id);
    }

    /// <summary>第 08-22g 章：某信仰目前的狂熱度與明細（信仰頁用）。</summary>
    public (int Value, IReadOnlyList<(string Text, int Value)> Factors) FaithFervor(int faithId)
    {
        var living = _sites.Settlements.Where(s => !s.IsRuin && _population.GetValueOrDefault(s.Id) > 0).ToList();
        return DemoFaiths.Fervor(_culture.Faith.Faiths, faithId, living, _culture.Faith.MainFaithOf, _culture.Faith.KeeperOf, // 第 08-94 章
            DemoAges.HolyFervor(AgeAtWeek(checked(CommittedWeeks + 1)))); // 第 08-101 章：烈日時代朝聖
    }

    /// <summary>
    /// 第 14-1 章★4：消息依距離延遲——相距 d 格的聚落，只知道對方 d×每格延遲週數 之前那一週週報的期末人口
    /// （與缺糧遷徙的消息模型同一個延遲設定）。那一週還沒有對方的紀錄時，退回即時人口。
    /// </summary>
    private Func<int, int, long> KnownResidents(DemoWorldSites sites, Func<int, long> residents)
    {
        var weeks = _weeks;
        var delay = _weekly.NewsDelayWeeksPerCell;
        Dictionary<int, DemoSettlement>? byId = null;
        var cache = new Dictionary<int, Dictionary<int, long>>();
        return (observer, target) =>
        {
            if (observer == target || weeks.Count == 0)
                return residents(target);
            byId ??= sites.Settlements.ToDictionary(s => s.Id);
            if (!byId.TryGetValue(observer, out var a) || !byId.TryGetValue(target, out var b))
                return residents(target);
            var distance = DemoHexWorld.Distance(new DemoCellRef(a.Column, a.Row), new DemoCellRef(b.Column, b.Row));
            var index = Math.Clamp(weeks.Count - checked(distance * delay), 0, weeks.Count - 1);
            if (!cache.TryGetValue(index, out var people))
                cache[index] = people = weeks[index].Settlements.ToDictionary(l => l.SettlementId, l => l.PopulationClosing);
            return people.TryGetValue(target, out var known) ? known : residents(target);
        };
    }

    /// <summary>第 08-37 章：抄寫室、學校、高等學院、魔法學院讓研究再加幾 %（乘在領袖的倍率上）。</summary>
    private Func<int, int> WithBuildingResearch(Func<int, int> leader)
    {
        var bonuses = BuildingBonuses();
        return id => leader(id) * (100 + bonuses(id).ResearchPercent) / 100;
    }

    /// <summary>第 08-22c 章：各聚落領袖的特質讓研究變成幾 %（沒有領袖＝100）。</summary>
    private Func<int, int> LeaderResearch(IReadOnlyList<DemoRepresentative> representatives)
    {
        var leaders = Leaders(representatives);
        return id => leaders.TryGetValue(id, out var leader) ? DemoTraits.ResearchPercent(leader.Traits) : 100;
    }

    /// <summary>第 08-19f 章：各聚落的村長（預設用目前的代表人物）。</summary>
    private Dictionary<int, DemoRepresentative> Leaders(IReadOnlyList<DemoRepresentative>? representatives = null)
        => (representatives ?? _demography?.Representatives ?? (IReadOnlyList<DemoRepresentative>)Array.Empty<DemoRepresentative>())
            .Where(r => r.Role == DemoRepresentativeRole.Leader).GroupBy(r => r.SettlementId).ToDictionary(g => g.Key, g => g.First());

    /// <summary>第 08-19f 章：聚落所屬王國的國王一行（不是王國回傳 null）。</summary>
    public string? RulerLine(int settlementId)
    {
        if (_demography is null)
            return null;
        var fold = Realms();
        var leaders = Leaders();
        return DemoRealms.RulerLine(DemoRealms.Top(settlementId, fold.Liege), fold, id => leaders.GetValueOrDefault(id), _sites,
            id => ChronicleOf(id).Tier, checked(CommittedWeeks * 7));
    }

    /// <summary>第 08-19b 章：聚落詳情的忠誠度明細（沒有上級回傳空）。</summary>
    public IReadOnlyList<string> LoyaltyLines(int settlementId)
        => _demography is null ? Array.Empty<string>()
            : DemoRealms.LoyaltyLines(settlementId, CommittedWeeks, Realms(), RealmContext(_sites, id => _population.GetValueOrDefault(id), _culture));

    /// <summary>第 08-104 章：下級對直屬上級的忠誠度各項因素（沒有上級回傳空；平衡體檢統計「為什麼不忠」用）。</summary>
    public IReadOnlyList<DemoLoyaltyFactor> LoyaltyFactors(int settlementId)
    {
        if (_demography is null || !Realms().Liege.TryGetValue(settlementId, out var liege))
            return Array.Empty<DemoLoyaltyFactor>();
        return DemoRealms.Loyalty(settlementId, liege, CommittedWeeks, Realms(), RealmContext(_sites, id => _population.GetValueOrDefault(id), _culture));
    }

    private DemoRealms.Fold _realmFold = new();
    private object? _realmFoldEarlier;
    private int _realmFoldWeek = int.MinValue;

    /// <summary>
    /// 第 08-19b 章：目前的隸屬、進行中的脫離鬥爭與冷卻（由已提交的事件推得、不另存）。快取方式同 <see cref="MonsterNests"/>。
    /// </summary>
    public DemoRealms.Fold Realms()
    {
        var firstWeek = FirstRetainedWeek;
        if (!ReferenceEquals(_realmFoldEarlier, _earlierEvents) || _realmFoldWeek < firstWeek - 1 || _realmFoldWeek > CommittedWeeks)
        {
            _realmFold = new DemoRealms.Fold();
            foreach (var e in _earlierEvents)
                _realmFold.Apply(e);
            _realmFoldEarlier = _earlierEvents;
            _realmFoldWeek = firstWeek - 1;
        }
        foreach (var w in _weeks.Where(w => w.Week > _realmFoldWeek))
        {
            foreach (var e in w.Events)
                _realmFold.Apply(e);
            _realmFoldWeek = w.Week;
        }
        return _realmFold;
    }

    private object? _monsterFoldEarlier;
    private int _monsterFoldWeek = int.MinValue;

    /// <summary>
    /// 第 12-2 章：每個地下城在第 <paramref name="week"/> 週結束時的怪物（由已提交的事件推得、不另存；依地下城出現順序）。
    /// 快取方式同 <see cref="Dungeons"/>：讀檔或壓縮後從頭重算，之後只餵入新的週。
    /// </summary>
    public IReadOnlyList<DemoMonsterNest> MonsterNests(int week)
    {
        var nests = Dungeons.Select(d => (Cell: DemoLandClearing.CellId(Map, d.Cell), Dungeon: d)).ToList();
        var byCell = nests.ToDictionary(n => n.Cell, n => n.Dungeon);
        DemoDungeon? At(long cell) => byCell.GetValueOrDefault(cell);
        var firstWeek = FirstRetainedWeek;
        // 讀檔、壓縮或換了較早的週報（事件物件換了、或快取比目前提交的週還新）就從頭重算。
        if (!ReferenceEquals(_monsterFoldEarlier, _earlierEvents) || _monsterFoldWeek < firstWeek - 1 || _monsterFoldWeek > CommittedWeeks)
        {
            _monsterFold = new DemoMonsters.Fold
            {
                // 第 12-2j 章黑暗時代、第 08-95 章魔物時代：怪物繁衍加倍
                // 第 08-98 章：征服時代怪物繁衍減半（每兩週只算一週）。
                SurgeWeeks = (a, b) => DemoAges.WeeksIn(_rng, _ageChanges, DemoAge.Dark, a, b) + DemoAges.WeeksIn(_rng, _ageChanges, DemoAge.Monster, a, b)
                    - DemoAges.WeeksIn(_rng, _ageChanges, DemoAge.Conquest, a, b) / 2
            };
            foreach (var e in _earlierEvents)
                _monsterFold.Apply(e, At);
            _monsterFoldEarlier = _earlierEvents;
            _monsterFoldWeek = firstWeek - 1;
        }
        foreach (var w in _weeks.Where(w => w.Week > _monsterFoldWeek))
        {
            foreach (var e in w.Events)
                _monsterFold.Apply(e, At);
            _monsterFoldWeek = w.Week;
        }
        // 第 12-2a 節：怪物佔據的格（不進人類的勢力範圍）；人類的勢力範圍依目前的聚落與層級，同一週沿用。
        if (nests.Count == 0)
            return Array.Empty<DemoMonsterNest>();
        var human = Territory().Cells;
        return nests.Select(n =>
        {
            var nest = _monsterFold.At(n.Dungeon, n.Cell, week);
            // 第 08-42 章：海上地下城（外海或小島）的怪物佔海。
            if (!_seaDungeon.TryGetValue(n.Cell, out var sea))
                _seaDungeon[n.Cell] = sea = DemoDungeons.AtSea(Map, n.Dungeon.Cell);
            return nest with { Cells = DemoMonsters.Claim(Map, nest.Dungeon.Cell, nest.Dormant ? 0 : nest.Monsters, c => human.ContainsKey(c), sea), AtSea = sea };
        }).ToList();
    }

    /// <summary>
    /// 第 08-96 章：目前的魔王國（沒有＝null；<see cref="DemoDemonRealm.Members"/> 是本週聽命於魔王的地下城）。
    /// </summary>
    public DemoDemonRealm? DemonRealm() => DemonRealm(MonsterNests(CommittedWeeks)); // 先把怪物的事件餵進去

    /// <summary>第 08-96 章：同 <see cref="DemonRealm()"/>，用已經算好的 <see cref="MonsterNests"/>（同一週）。</summary>
    public DemoDemonRealm? DemonRealm(IReadOnlyList<DemoMonsterNest> nests)
    {
        ArgumentNullException.ThrowIfNull(nests);
        if (_monsterFold.Demon is not { } realm)
            return null;
        var members = DemoDemonRealms.Members(realm.ThroneCellId, nests, Map);
        var human = Territory().Cells;
        return realm with { Members = members, Lands = DemoDemonRealms.Lands(members, nests, Map, c => human.ContainsKey(c)) };
    }

    /// <summary>第 08-46 章：一場征服戰爭目前的戰況（行軍到哪、圍哪一座、圍了幾週）。</summary>
    public DemoWarStatus WarStatus(DemoWar war)
        => DemoRealms.Status(war, CommittedWeeks, Map, _sites, Realms().Liege,
            id => _sites.Settlements.Any(s => s.Id == id && !s.IsRuin) && _population.GetValueOrDefault(id) > 0,
            id => ChronicleOf(id).Tier, Defense);

    /// <summary>
    /// 第 08-103a 章：這場征服戰爭打贏的話，隨戰爭目標一併割讓的守方聚落（照目前的隸屬；小地圖是空的）。
    /// 跟週結算同一個函式（<see cref="DemoRealms.Region"/>），所以地圖上畫的就是打贏時真的會割讓的。
    /// </summary>
    public IReadOnlyList<int> WarRegion(DemoWar war)
    {
        ArgumentNullException.ThrowIfNull(war);
        return DemoRealms.Region(war.TargetId, war.DefenderId, DemoRealms.RegionRadius(DemoTerritory.MapScalePercent(Map)), _sites.Settlements,
            Realms().Liege, id => _sites.Settlements.Any(s => s.Id == id && !s.IsRuin) && _population.GetValueOrDefault(id) > 0);
    }

    /// <summary>第 08-79 章：一場征服戰爭本週交戰的雙方兵力與優勢加減（與週結算的交戰用同一組輸入）。</summary>
    public DemoBattleOdds BattleOdds(DemoWar war)
    {
        ArgumentNullException.ThrowIfNull(war);
        var leaders = Leaders();
        return DemoRealms.Odds(war, WarStatus(war), Realms(), _sites, id => _population.GetValueOrDefault(id),
            id => leaders.GetValueOrDefault(id)?.Traits ?? DemoTrait.None, Map,
            id => _demography?.Representatives.FirstOrDefault(r => r.Role == DemoRepresentativeRole.Hero && r.SettlementId == id)?.Name, Defense,
            Hegemon() ?? 0); // 第 08-98 章：征服時代的霸主
    }

    /// <summary>第 08-98 章：每個勢力（頂層聚落）的土地格數（有人聚落的勢力範圍；附庸算上級的）。</summary>
    public IReadOnlyDictionary<int, int> RealmLands()
    {
        var living = _sites.Settlements.Where(s => !s.IsRuin && _population.GetValueOrDefault(s.Id) > 0).Select(s => s.Id).ToHashSet();
        return DemoUnification.Lands(Territory(), Realms().Liege, living.Contains);
    }

    /// <summary>第 08-98 章：征服時代的霸主（土地最多的勢力；不是征服時代、或沒有勢力＝null）。</summary>
    public int? Hegemon()
        => _demography is null || AgeAtWeek(checked(CommittedWeeks + 1)) != DemoAge.Conquest ? null : DemoUnification.Hegemon(RealmLands());

    /// <summary>第 08-98 章：大一統的帝國（頂層聚落；沒有＝null）。</summary>
    public int? EmpireHead => Realms().EmpireHead;

    /// <summary>第 08-107 章：帝國的國運（0～100；沒有帝國＝0）。</summary>
    public int EmpireFortune => Realms().EmpireFortune;

    /// <summary>第 08-42 章：地下城在不在海上（地圖不變，算一次就記住）。</summary>
    private readonly Dictionary<long, bool> _seaDungeon = new();

    /// <summary>第 08-42 章：海運——依這些怪物算出的暢通航線，賣糧的聚落賣得到的對岸市集（沒有航線＝null）。</summary>
    private Func<int, IEnumerable<(int Market, int Distance)>>? SeaTrade(IReadOnlyList<DemoMonsterNest> nests)
    {
        var lanes = SeaLanesFor(nests);
        if (lanes.All(l => l.Blocked))
            return null;
        var ports = Ports().ToDictionary(p => p.Id, p => new DemoCellRef(p.Column, p.Row));
        var place = _sites.Settlements.Where(s => !s.IsRuin).ToDictionary(s => s.Id, s => new DemoCellRef(s.Column, s.Row));
        return id => place.TryGetValue(id, out var here) ? DemoSeaLanes.Offers(lanes, ports, here) : Enumerable.Empty<(int, int)>();
    }

    /// <summary>第 08-42 章：有完好港口的聚落。</summary>
    public bool IsPort(int settlementId)
        => _buildings.Of(settlementId)?.Buildings.Any(b => b.DefId == DemoSeaLanes.PortBuilding && b.Status == DemoBuildingStatus.Standing) == true;

    /// <summary>第 08-42 章：有人、有完好港口的聚落（依編號）。</summary>
    public IReadOnlyList<DemoSettlement> Ports()
        => _sites.Settlements.Where(s => !s.IsRuin && _population.GetValueOrDefault(s.Id) > 0 && IsPort(s.Id)).OrderBy(s => s.Id).ToList();

    /// <summary>第 08-42 章：出得了海（有港口，或靠海又會基礎造船）——海戰只有這些聚落打得了。</summary>
    public bool CanSail(int settlementId)
        => _sites.Settlements.FirstOrDefault(s => s.Id == settlementId) is { IsRuin: false } site
            && (IsPort(settlementId) || (DemoMonsters.Coastal(Map, site) && _knowledge.Knows(settlementId, DemoTechnology.Of(TempBoatTech))));

    /// <summary>【TEMP】第 08-42 章：沒有港口時，靠海的聚落會這項技術就造得出船出海作戰。</summary>
    public const string TempBoatTech = "TECH_BASIC_BOATBUILDING";

    private (int Week, long Event, IReadOnlyList<DemoSeaLane> Lanes)? _lanes;

    /// <summary>第 08-42 章：目前的航線（港口之間的海路；被海上怪物擋住的是封鎖的）。同一週沿用。</summary>
    public IReadOnlyList<DemoSeaLane> SeaLanes()
    {
        if (_lanes is { } cached && cached.Week == CommittedWeeks && cached.Event == _history.LastEventId)
            return cached.Lanes;
        var lanes = SeaLanesFor(_knowledge.Era == DemoEra.Hope ? Array.Empty<DemoMonsterNest>() : MonsterNests(CommittedWeeks));
        _lanes = (CommittedWeeks, _history.LastEventId, lanes);
        return lanes;
    }

    /// <summary>
    /// 第 08-10i 章：上一週立下事蹟的聚落（這一週各出一位英雄）。第 08-101 章：奇蹟時代，每個事蹟另外激勵
    /// <see cref="DemoAges.HeroReach"/> 格內最近、沒有英雄的一個聚落也出一位（同一勢力的優先）；一個聚落同時只能有一位英雄。
    /// </summary>
    private IReadOnlySet<int> HeroDeeds(int week)
    {
        var deeds = DemoHeroes.Deeds(LatestWeek?.Events);
        var reach = DemoAges.HeroReach(AgeAtWeek(week));
        if (reach <= 0 || deeds.Count == 0 || _demography is null)
            return deeds;
        var lieges = Realms().Liege;
        var heroes = _demography.Representatives.Where(r => r.Role == DemoRepresentativeRole.Hero).Select(r => r.SettlementId).ToHashSet();
        var living = _sites.Settlements.Where(s => !s.IsRuin && _population.GetValueOrDefault(s.Id) > 0).ToList();
        var all = new HashSet<int>(deeds);
        foreach (var d in deeds.OrderBy(x => x))
        {
            if (living.FirstOrDefault(s => s.Id == d) is not { } at)
                continue;
            var top = DemoRealms.Top(d, lieges);
            var here = new DemoCellRef(at.Column, at.Row);
            var mate = living.Where(s => !all.Contains(s.Id) && !heroes.Contains(s.Id))
                .Select(s => (Site: s, Distance: DemoHexWorld.Distance(here, new DemoCellRef(s.Column, s.Row))))
                .Where(x => x.Distance <= reach)
                .OrderBy(x => DemoRealms.Top(x.Site.Id, lieges) == top ? 0 : 1).ThenBy(x => x.Distance).ThenBy(x => x.Site.Id)
                .Select(x => (int?)x.Site.Id).FirstOrDefault();
            if (mate is { } id)
                all.Add(id);
        }
        return all;
    }

    private IReadOnlyList<DemoSeaLane> SeaLanesFor(IReadOnlyList<DemoMonsterNest> nests)
        => DemoSeaLanes.Build(Map, Ports(), nests, SeaIce()); // 第 08-101 章：霜雪時代結冰的海

    /// <summary>第 08-101 章：下一週結算時結冰的海（霜雪時代南北兩端的海；其他時代沒有）。</summary>
    public IReadOnlySet<DemoCellRef> SeaIce() => DemoAges.Ice(AgeAtWeek(checked(CommittedWeeks + 1)), Map);

    /// <summary>
    /// 推進到下一個排程日，整天是一次原子提交（第 03 章 a 節，44F Stage 4～6）：
    /// <see cref="DemoWorldCommit"/> 依固定順序暫存 ①排程與時鐘 → ②亂數 → ③帳本（週結算）→ ④生死 → ⑤歷史（週報），
    /// 最後 ⑥發布（只做欄位指派、不可失敗）。五個故障檢查點：排程後、亂數後、帳本後（生死前）、生死後、發布前；
    /// 非結算日也依序觸發。發布前任何例外都不改實體、亂數、排程、帳本與歷史。
    /// </summary>
    public DemoDayAdvance AdvanceOneDay() => AdvanceOneDayCore(settleWeekly: true);

    /// <summary>測試用：開一個新的提交暫存物件（不推進世界）。</summary>
    internal DemoWorldCommit BeginCommit(bool settleWeekly = true) => new(this, settleWeekly);

    /// <summary>
    /// V0-07B：<paramref name="settleWeekly"/>＝false 只重算一天中由種子決定的部分（時鐘、排程、亂數），
    /// 走同一個提交物件、只略過帳本／生死／歷史三步；週狀態之後由已驗證的存檔安裝。
    /// 目前不抽亂數（C05），兩條路徑得到相同的時鐘、排程與亂數狀態。
    /// </summary>
    private DemoDayAdvance AdvanceOneDayCore(bool settleWeekly)
    {
        DemoPerf.Begin(); // 第 08-13 章：效能剖析打點（預設關閉）
        var commit = BeginCommit(settleWeekly);
        commit.StageSchedule();
        Checkpoint(DemoCommitStage.AfterScheduleStaged);
        commit.StageRng();
        Checkpoint(DemoCommitStage.AfterRngStaged);

        if (commit.SettlesWeek)
        {
            // 第 12-1 章 C3：本週的天災（天災週才有；希望時代沒有）。
            var laws = _laws; // 第 08-19c 章：本週照這份法則（介面同時改也不影響本週）
            var natural = _demography is null || _knowledge.Era == DemoEra.Hope || !laws.Disasters
                ? (IReadOnlyDictionary<int, DemoDisasterStrike>)new Dictionary<int, DemoDisasterStrike>()
                : DemoDisasters.Roll(checked(CommittedWeeks + 1), _knowledge.Era, WorldPopulation, Map, _sites,
                    _sites.Settlements.Where(s => !s.IsRuin && _population.GetValueOrDefault(s.Id) > 0).Select(s => s.Id), _rng,
                    DemoAges.DisasterPercent(AgeAtWeek(checked(CommittedWeeks + 1)))); // 第 08-98 章：征服時代天災減半
            // 第 12-2 章：地下城的怪物襲擊與聚落討伐（天災優先；與天災同一欄週帳）。
            var nestsNow = _demography is null || _knowledge.Era == DemoEra.Hope || !laws.Monsters ? Array.Empty<DemoMonsterNest>() : MonsterNests(CommittedWeeks);
            // 第 08-96 章：本週開始時的魔王國（王座、成員地下城）。
            var demonNow = nestsNow.Count == 0 ? null : DemonRealm(nestsNow);
            var demonContext = DemoDemonRealms.Context(demonNow, nestsNow, Map);
            var monsters = nestsNow.Count == 0
                ? DemoMonsters.Plan.Empty
                : DemoMonsters.Roll(checked(CommittedWeeks + 1), _knowledge.Era, Map, _sites, id => _population.GetValueOrDefault(id),
                    nestsNow, natural.Keys.ToHashSet(), _rng, CombatForces(nestsNow), // 第 12-2c 節：戰鬥人員與非戰鬥人員
                    ExpeditionForces(CombatForces(nestsNow)), // 第 12-2e 節：勢力的最上層聚落帶整個勢力的士兵出征
                    id => ChronicleOf(id).Tier, AgeAtWeek(checked(CommittedWeeks + 1)), // 第 12-2h 章：獸潮
                    defense: Defense, // 第 08-34 章：城牆、塔樓；第 08-37 章：城堡
                    healPercent: id => BuildingBonus(id).HealPercent, // 第 08-37 章：診療所、醫院
                    sails: CanSail, // 第 08-42 章：海戰
                    demon: demonContext); // 第 08-96 章：魔王軍
            // 第 12-2a 節：怪物佔據的格與地下城所在格不能建村（討伐完畢、範圍消失後才可以）。
            var monsterLand = nestsNow.SelectMany(n => n.Cells.Append(n.Dungeon.Cell)).ToHashSet();
            // 第 08-96 章：魔王國的國土不能建村；魔物佔領地（被魔王軍攻破的遺跡）在魔王國存在時不能重建。
            if (demonNow is not null)
            {
                monsterLand.UnionWith(demonNow.Lands);
                foreach (var lost in _sites.Settlements.Where(s => demonNow.Occupied.Contains(s.Id)))
                    monsterLand.Add(new DemoCellRef(lost.Column, lost.Row));
            }
            var strikes = monsters.Strikes.Count == 0 ? natural
                : natural.Concat(monsters.Strikes.Where(kv => !natural.ContainsKey(kv.Key))).ToDictionary(kv => kv.Key, kv => kv.Value);
            // 第 08-19b 章：武力抗爭的交戰（天災、怪物優先；與天災同一欄週帳）。
            if (_demography is not null && _knowledge.Era != DemoEra.Hope)
            {
                // 進行中的獨立戰爭照常打完（關掉叛亂只擋新的派系與鬥爭）。
                var leadersNow = Leaders(); // 第 08-10h 章：領袖的性格影響交戰
                var battles = DemoRealms.Battles(checked(CommittedWeeks + 1), Realms(), _sites, id => _population.GetValueOrDefault(id), strikes.Keys.ToHashSet(), _rng,
                    id => leadersNow.GetValueOrDefault(id)?.Traits ?? DemoTrait.None, Map, // 第 08-22b 章：地形
                    id => _demography.Representatives.FirstOrDefault(r => r.Role == DemoRepresentativeRole.Hero && r.SettlementId == id)?.Name, // 第 08-22f 章：英雄帶兵
                    Defense, // 第 08-34 章：城牆
                    Hegemon() ?? 0); // 第 08-98 章：征服時代的霸主
                if (battles.Count > 0)
                    strikes = strikes.Concat(battles).ToDictionary(kv => kv.Key, kv => kv.Value);
            }
            DemoPerf.Mark("排程與天災");
            // 第 08-19g 章：下級繳糧稅給直屬上級（隸屬由歸附、獨立事件推得；希望時代沒有隸屬）。
            var lieges = _demography is null || _knowledge.Era == DemoEra.Hope ? null : new Dictionary<int, int>(Realms().Liege);
            var outcome = DemoWeeklySettlement.Settle(
                checked(CommittedWeeks + 1), commit.DueTime, Map, _sites,
                _reserves, _settlementFood, _population, _hungerDebt,
                _migrations, _entityIds, _weeks, _weekly,
                _demography is null ? null : _sites.Settlements.ToDictionary(s => s.Id,
                    s => _demography.AdultsIn(s.Id, DemoHumanLifecycle.Rules)),
                _sourceStocks,
                // 第 07 章 b 節：人類繁衍世界的外移人數依家庭決定（不拆散家庭）。
                _demography is null ? null : PlanFamilies(_demography, checked(CommittedWeeks + 1)),
                _land,
                _demography is null ? null : DemoHumanLifecycle.MateMarkets(_demography, _sites, checked(CommittedWeeks + 1)),
                _weekly.HopeEra ? FoundedNamer() : null,
                firstEventId: checked(_history.LastEventId + 1), // 第 04-1 章：事件編號接續正式史庫（讀檔後沒有舊週報）
                debtSourceOf: DebtSourceOf,
                hopeRules: _weekly.HopeEra && _knowledge.Era == DemoEra.Hope, // 第 08-6 章 b 節：開拓時代恢復餓死
                toolYieldPercent: id => DemoKnowledge.ToolYieldPercent(_knowledge, id, checked(CommittedWeeks + 1)), // e 節：工具
                wells: id => DemoKnowledge.Wells(_knowledge, _sites.Settlements, id, checked(CommittedWeeks + 1)), // 第 08-11 章：掘井
                sourcePercent: s => checked(CachedBoost(s, checked(CommittedWeeks + 1))
                    + DemoEnvironment.SourcePercent(_wildlife.Spells, s, checked(CommittedWeeks + 1))
                    + DemoAges.SourcePercent(AgeAtWeek(checked(CommittedWeeks + 1)), s.Kind)), // 第 08-6c 章：霜雪時代減產；第 08-101 章：烈日時代農田減產 // 第 08-12 章；第 08-8 章 B2 生計文化；第 12-1 章 C1 狩獵、C3b 熱浪野火；第 08-14 章：加成每月更新
                beastAttack: !laws.BeastAttacks ? (Func<DemoMigrationBatch, long>?)null : b => DemoWildlife.AttackDeaths(_wildlife, Map, b, checked(CommittedWeeks + 1), _rng,
                    _knowledge.Knows(b.FromSettlementId, DemoTechnology.Of(DemoWildlife.ArcheryTech))), // 第 12-1 章 C2
                disaster: id => strikes.GetValueOrDefault(id), // 第 12-1 章 C3
                hungerCause: s => DemoEnvironment.HeatwaveCause(_wildlife.Spells, s, checked(CommittedWeeks + 1)), // C3b
                cultureTraits: _demography is null ? null : id => _culture.TraitsAt(id, checked(CommittedWeeks + 1)), // 第 08-8 章 B2：遷徙之民、守土
                forbiddenSite: monsterLand.Count == 0 ? null : c => monsterLand.Contains(c), // 第 12-2a 節
                verify: _demography is null, // 第 08-14 章第 2 節：生死步驟會驗證最終週帳
                liegeOf: lieges is null || lieges.Count == 0 ? null : id => lieges.TryGetValue(id, out var liege) ? liege : null, // 第 08-19g 章：糧稅
                // 第 08-23 章：市集＝城鎮以上、會以物易物或貨幣；會以物易物的村莊把餘糧賣給附近的市集（希望時代沒有）。
                isMarket: _demography is null || _knowledge.Era == DemoEra.Hope ? null
                    : id => ChronicleOf(id).Tier >= DemoSettlementTier.Town
                        && (_knowledge.Knows(id, DemoTechnology.Of(DemoFoodTrade.BarterTech)) || _knowledge.Knows(id, DemoTechnology.Of(DemoFoodTrade.CurrencyTech))),
                barters: _demography is null ? null : id => _knowledge.Knows(id, DemoTechnology.Of(DemoFoodTrade.BarterTech)),
                seaMarkets: SeaTrade(nestsNow), // 第 08-42 章：海運（本週開始時的航線）
                sailReach: id => IsPort(id) ? DemoSeaLanes.TempPortVoyageReach : CanSail(id) ? DemoSeaLanes.TempBoatVoyageReach : 0, // 第 08-44 章：航海殖民
                seaBlocked: nestsNow.Where(n => n.AtSea && !n.Dormant && n.Monsters > 0).SelectMany(n => n.Cells).Concat(SeaIce()).ToHashSet(), // 第 08-101 章：結冰的海
                spoilageCutPercent: id => BuildingBonus(id).SpoilageCutPercent); // 第 08-37 章：糧倉
            DemoPerf.Mark("週結算");
            commit.StageLedger(outcome);
            Checkpoint(DemoCommitStage.AfterLedgerStaged);

            if (_demography is not null)
            {
                // 第 04 章 a 節：生死抽樣只走歷史種子的 POP 流（實體局部亂數，不推進全域流計數器）。
                var lifecycle = DemoHumanLifecycle.Apply(outcome, _demography, new DemoPopulationDraws(_rng), new DemoNames(_rng),
                    checked(_history.LastEventId + 1), _knowledge,
                    id => _culture.MainCultureOf(id) is { } c && _culture.Culture(c)?.Traits.Contains("CT_STRONG_RULE") == true, // 第 08-8 章 B2
                    HeroDeeds(checked(CommittedWeeks + 1)), // 第 08-10i 章：上一週立下事蹟的聚落出一位英雄；第 08-101 章：奇蹟時代鄰近的聚落也出一位
                    HouseGivenNames); // 第 08-10k 節：世襲取名避開這一脈用過的名
                DemoPerf.Mark("生死");
                // 第 08-6 章：生死之後累積知識（習得技術、時代開始的事件接在本週事件之後）。
                var report = lifecycle.Outcome.Report;
                var nextId = report.Events.Count == 0 ? checked(_history.LastEventId + 1) : checked(report.Events[^1].EventId + 1);
                var (knowledge, learned) = DemoKnowledge.Advance(_knowledge, report, lifecycle.Population, lifecycle.Outcome.Sites, nextId, Map,
                    id => ChronicleOf(id).Tier, _land, // 第 08-7a 章 A1：等級閘門、磨粉要農田
                    id => (_culture.MainCultureOf(id) is { } c && _culture.Culture(c) is { } main ? main.Traits : (IEnumerable<string>)Array.Empty<string>())
                        .Concat(_culture.Faith.MainFaithOf(id) is { } f && _culture.Faith.Faith(f) is { } faith ? faith.Tenets : Enumerable.Empty<string>())
                        .ToArray(), // 第 08-8 章 B2：文化研究效果；B3：主要信仰的信條（通靈者）
                    MeteoriteOre, // 第 12-1 章：隕石留下的礦脈
                    _weeks.Count <= DemoKnowledge.TempCycleWeeks ? _weeks : _weeks.GetRange(_weeks.Count - DemoKnowledge.TempCycleWeeks, DemoKnowledge.TempCycleWeeks), // 第 08-14 章：最近一輪的週報
                    DemoEnvironment.ExhaustedOre(_wildlife.Spells, report.Week), // 第 08-16 章第 14 節：挖空的礦脈不算
                    DemoAges.ResearchPercent(AgeAtWeek(report.Week)), // 第 08-6c 章：奇蹟時代研究加快
                    WithBuildingResearch(LeaderResearch(lifecycle.Population.Representatives)), // 第 08-22c 章：領袖的聰慧、遲鈍、賢者；第 08-37 章：學府
                    VassalCounts(), // 第 08-24 章：有臣屬的勢力才研究王權
                    DemoAges.OreRange(AgeAtWeek(report.Week))); // 第 08-98 章：征服時代找礦範圍 +1
                DemoPerf.Mark("知識");
                // 第 08-6 章 c 節：已習得農耕的聚落開墾相鄰草原（開墾完成的事件接在知識事件之後）。
                var landNextId = checked(nextId + learned.Count);
                var (cleanLand, clearedOnly) = DemoLandClearing.Advance(_land, Map, lifecycle.Outcome.Sites, lifecycle.Population, knowledge,
                    lifecycle.Outcome.Migrations.Where(b => b.Founding).Select(b => b.Destination), report.Week, report.WorldTime, landNextId,
                    _weekly.FoodPerPersonPerWeek, id => ChronicleOf(id).Tier); // 第 08-6b 章：只在田不夠吃、且沒到上限時開墾
                // 第 12-1 章 C3：洪水、龍捲風毀農田（事件接在開墾事件之後）。
                var (land, ruined) = DemoDisasters.RuinFarmland(strikes, cleanLand, Map, lifecycle.Outcome.Sites, report.Week, report.WorldTime, _rng,
                    checked(landNextId + clearedOnly.Count));
                // 第 12-1 章：隕石落點留下礦脈（事件接在毀田之後）。
                var ore = DemoDisasters.MeteoriteOre(strikes, report.Events, Map, lifecycle.Outcome.Sites, MeteoriteOre, report.Week, report.WorldTime, _rng,
                    checked(landNextId + clearedOnly.Count + ruined.Count));
                // 第 12-1 章 C4：地下城出現（事件接在隕石礦脈之後；用本週習得後的時代）。
                var dungeon = !laws.Monsters ? Array.Empty<DemoSettlementEvent>() : DemoDungeons.Roll(report.Week, report.WorldTime, knowledge.Era, Map, lifecycle.Outcome.Sites,
                    lifecycle.Outcome.Sites.Settlements.Where(s => !s.IsRuin && lifecycle.Population.ResidentsOf(s.Id) > 0).Select(s => s.Id),
                    Dungeons, _rng, checked(landNextId + clearedOnly.Count + ruined.Count + ore.Count), AgeAtWeek(report.Week));
                var cleared = clearedOnly.Concat(ruined).Concat(ore).Concat(dungeon).ToList();
                DemoPerf.Mark("土地與天災");
                // 第 08-8 章 B1：文化比例隨遷徙流動、新任代表人物抽文化；B4：分化與同化（分化事件接在土地事件之後）。
                var (culture, split) = DemoCultures.Advance(_culture, report, lifecycle.Outcome.Sites, _rng, Map,
                    checked(landNextId + cleared.Count), lifecycle.Population.Representatives);
                DemoPerf.Mark("文化");
                // 第 08-8 章 B3：信仰（習得祖靈祭祀時創立、改信、隨遷徙流動；事件接在分化之後）。
                var (faith, faithEvents) = DemoFaiths.Advance(culture.Faith, report, learned, lifecycle.Outcome.Sites, Map, _rng,
                    lifecycle.Population.Representatives,
                    id => culture.MainCultureOf(id) is { } c && culture.Culture(c) is { } main ? main.Traits : (IReadOnlyCollection<string>)Array.Empty<string>(),
                    checked(landNextId + cleared.Count + split.Count),
                    id => ChronicleOf(id).Tier, // 第 08-10l 節：創立者的稱號依聚落等級
                    LiegeOf(Realms()), // 第 08-22g 章：改宗（上級＝上週結束時的隸屬）
                    _weeks.IsEmpty ? null : _weeks[_weeks.Count - 1].Events, // 第 08-94 章：上一週的宣戰與征服（聖地之戰）
                    DemoAges.HolyFervor(AgeAtWeek(report.Week))); // 第 08-101 章：烈日時代朝聖
                culture = culture with { Faith = faith };
                DemoPerf.Mark("信仰");
                // 第 12-1 章 C1：野生動物年結算（狩獵用本週習得後的知識）；C3b：熱浪、野火的開始與結束（事件接在信仰之後）。
                var hunting = DemoTechnology.Of(DemoWildlife.HuntingTech);
                var yearly = DemoWildlife.Advance(_wildlife, report.Week, Map, lifecycle.Outcome.Sites, land,
                    id => lifecycle.Population.AdultsIn(id, DemoHumanLifecycle.Rules), id => knowledge.Knows(id, hunting));
                var (wildlife, environmentEvents) = DemoEnvironment.Advance(yearly, report.Week, report.WorldTime, knowledge.Era, Map,
                    lifecycle.Outcome.Sites, lifecycle.Outcome.Sites.Settlements.Where(s => !s.IsRuin && lifecycle.Population.ResidentsOf(s.Id) > 0).Select(s => s.Id),
                    _rng, checked(landNextId + cleared.Count + split.Count + faithEvents.Count),
                    // 第 08-16 章第 14 節：伐木（會基礎木工）、採礦（會探礦）
                    residents: id => lifecycle.Population.ResidentsOf(id),
                    logs: id => knowledge.Knows(id, DemoTechnology.Of(DemoEnvironment.LoggingTech)),
                    mines: id => knowledge.Knows(id, DemoTechnology.Of(DemoEnvironment.MiningTech)),
                    extraOre: MeteoriteOre, age: AgeAtWeek(report.Week));
                DemoPerf.Mark("野生動物與環境");
                // 第 12-2 章：擊殺怪物、地下城沉寂與再生（接在最後）。
                var monsterEvents = DemoMonsters.Events(monsters, report.Week, report.WorldTime, lifecycle.Outcome.Sites,
                    checked(landNextId + cleared.Count + split.Count + faithEvents.Count + environmentEvents.Count));
                // 第 08-96 章：魔王國的興起與覆滅（接在怪物事件之後）。
                if (laws.Monsters && (demonNow is not null || nestsNow.Count > 0))
                {
                    var ageNow = AgeAtWeek(report.Week);
                    var demonEvents = DemoDemonRealms.Advance(report.Week, report.WorldTime, ageNow,
                        DemoAges.Schedule(_rng, _ageChanges, report.Week)[^1].FromWeek, demonNow, _monsterFold.DemonRoseWeek, nestsNow, monsters,
                        lifecycle.Outcome.Sites, Map,
                        checked(landNextId + cleared.Count + split.Count + faithEvents.Count + environmentEvents.Count + monsterEvents.Count));
                    if (demonEvents.Count > 0)
                        monsterEvents = monsterEvents.Concat(demonEvents).ToList();
                }
                // 第 08-19b 章：歸附、脫離鬥爭與獨立（接在最後；希望時代沒有）。
                var realmEvents = _knowledge.Era == DemoEra.Hope ? (IReadOnlyList<DemoSettlementEvent>)Array.Empty<DemoSettlementEvent>()
                    : DemoRealms.Advance(report.Week, report.WorldTime, Realms(),
                        RealmContext(lifecycle.Outcome.Sites, id => lifecycle.Population.ResidentsOf(id), culture, lifecycle.Population.Representatives),
                        DemoTerritory.NaturalLieges(lifecycle.Outcome.Sites, id => ChronicleOf(id).Tier, DemoTerritory.MapScalePercent(Map)), _rng, laws.Rebellions, // 第 08-100 章：大地圖影響範圍放大
                        checked(landNextId + cleared.Count + split.Count + faithEvents.Count + environmentEvents.Count + monsterEvents.Count),
                        conquestEra: knowledge.Era == DemoEra.Conquest, wars: laws.Wars, cityWars: true); // 第 08-19e 章：征服時代的王國戰爭
                // 第 08-98 章：征服時代的天下歸心、一統稱帝；帝國分崩離析（接在勢力事件之後，同一串編號）。
                if (_knowledge.Era != DemoEra.Hope && (Realms().EmpireHead is not null || AgeAtWeek(report.Week) == DemoAge.Conquest))
                {
                    var livingNow = lifecycle.Outcome.Sites.Settlements.Where(x => !x.IsRuin && lifecycle.Population.ResidentsOf(x.Id) > 0).Select(x => x.Id).ToHashSet();
                    var touched = realmEvents.Select(e => e.SettlementId)
                        .Concat(realmEvents.Where(e => e.Kind is DemoSettlementEventKind.VassalJoined or DemoSettlementEventKind.Conquered or DemoSettlementEventKind.WarDeclared)
                            .Select(e => (int)e.Count))
                        .ToHashSet();
                    var emperors = RealmContext(lifecycle.Outcome.Sites, id => lifecycle.Population.ResidentsOf(id), culture, lifecycle.Population.Representatives).Leader;
                    var unify = DemoUnification.Advance(report.Week, report.WorldTime, DemoAges.Schedule(_rng, _ageChanges, report.Week)[^1], Realms(), RealmLands(),
                        lifecycle.Outcome.Sites, livingNow.Contains, touched, checked(landNextId + cleared.Count + split.Count + faithEvents.Count + environmentEvents.Count + monsterEvents.Count + realmEvents.Count),
                        head => emperors?.Invoke(Realms().Seat(head))?.Traits ?? DemoTrait.None); // 第 08-107 章：國運看皇帝
                    if (unify.Count > 0)
                        realmEvents = realmEvents.Concat(unify).ToList();
                }
                // 第 08-19d 章：第一個王國成立（文明里程碑；第 08-97 章起不叫紀元）（接在最後）。
                var eraEvents = new List<DemoSettlementEvent>();
                if (knowledge.Era == DemoEra.Pioneer)
                {
                    var kingship = DemoTechnology.Of(DemoSettlementHistory.CapitalTechId);
                    var alive = lifecycle.Outcome.Sites.Settlements.Where(s => !s.IsRuin && lifecycle.Population.ResidentsOf(s.Id) > 0).Select(s => s.Id);
                    if (DemoEraProgress.Kingdom(Realms().Liege, alive, id => ChronicleOf(id).Tier, id => knowledge.Knows(id, kingship)) is { } king)
                    {
                        var site = lifecycle.Outcome.Sites.Settlements.First(s => s.Id == king);
                        eraEvents.Add(new DemoSettlementEvent(report.Week, report.WorldTime, king, site.Name, DemoSettlementEventKind.EraBegan, (long)DemoEra.Conquest,
                            $"{site.Name}建立了世上第一個王國【TEMP】", // 第 08-97 章
                            EventId: checked(landNextId + cleared.Count + split.Count + faithEvents.Count + environmentEvents.Count + monsterEvents.Count + realmEvents.Count)));
                        knowledge = knowledge with { Era = DemoEra.Conquest, EraWeek = report.Week };
                    }
                }
                var added = learned.Concat(cleared).Concat(split).Concat(faithEvents).Concat(environmentEvents).Concat(monsterEvents).Concat(realmEvents).Concat(eraEvents).ToArray();
                var withKnowledge = added.Length == 0 ? lifecycle.Outcome
                    : lifecycle.Outcome with { Report = report with { Events = report.Events.Concat(added).ToArray() } };
                // 第 08-32 章：正式建築——本週的破壞（怪物、戰爭、天災、成為遺跡）與施工（接在最後；只讀本週結果）。
                var buildings = DemoBuildings.Advance(_buildings, BuildingWeek(withKnowledge.Report, lifecycle.Outcome.Sites, lifecycle.Population,
                    knowledge, land, CombatForces(nestsNow)));
                // 第 08-35 章：建設大事（重要建築建成、毀損）接在本週事件最後。
                var milestones = DemoBuildings.Milestones(_buildings, buildings, report.Week, report.WorldTime, lifecycle.Outcome.Sites.Settlements,
                    id => ChronicleOf(id).Tier, withKnowledge.Report.Events,
                    withKnowledge.Report.Events.Count == 0 ? nextId : checked(withKnowledge.Report.Events[^1].EventId + 1));
                if (milestones.Count > 0)
                    withKnowledge = withKnowledge with { Report = withKnowledge.Report with { Events = withKnowledge.Report.Events.Concat(milestones).ToArray() } };
                DemoPerf.Mark("建築");
                commit.StagePopulation(withKnowledge, lifecycle.Population);
                commit.StageKnowledge(knowledge, land);
                commit.StageCulture(culture, wildlife, buildings);
            }
            else
            {
                commit.StagePopulation(null, null);
            }
            DemoPerf.Mark("暫存");
            Checkpoint(DemoCommitStage.AfterPopulationStaged);
            commit.StageHistory(commit.Outcome.Report);
            DemoPerf.Mark("歷史");
        }
        else
        {
            Checkpoint(DemoCommitStage.AfterLedgerStaged);
            Checkpoint(DemoCommitStage.AfterPopulationStaged);
        }

        Checkpoint(DemoCommitStage.BeforePublish);
        commit.PublishTo(this);
        if (commit.SettlesWeek)
            CompactIfDue(); // 第 08-14 章第 3 節
        DemoPerf.Mark(commit.SettlesWeek ? "發布" : "非結算日");
        return new DemoDayAdvance(DaysOf(commit.DueTime), commit.DueTime, commit.PublishedWeek);
    }

    // 第 08-14 章第 1 節：來源加成同一個月內不變（只看本月第一週以前習得的技術），依（月、聚落配置）沿用。
    private (int BoostWeek, DemoWorldSites Sites, Dictionary<(int, DemoCatchmentSourceKind), long> Values)? _boostCache;

    private long CachedBoost(DemoCatchmentFoodSource source, int week)
    {
        var boostWeek = DemoKnowledge.BoostWeek(week);
        if (_boostCache is not { } cache || cache.BoostWeek != boostWeek || !ReferenceEquals(cache.Sites, _sites))
            _boostCache = cache = (boostWeek, _sites, new Dictionary<(int, DemoCatchmentSourceKind), long>());
        if (!cache.Values.TryGetValue((source.Id, source.Kind), out var value))
            cache.Values[(source.Id, source.Kind)] = value = DemoKnowledge.BoostPercent(_knowledge, _sites, Map, source, week, _culture.TraitsAt, _wildlife.HuntingAt);
        return value;
    }

    /// <summary>第 07-1 章 b 節：新建聚落命名（沿用母村前綴或新取，不與既有聚落重名）。</summary>
    private Func<DemoSettlement, ISet<string>, string> FoundedNamer()
    {
        var names = new DemoNames(_rng);
        var sites = _sites;
        return (founded, taken) =>
        {
            var mother = sites.Settlements.FirstOrDefault(s => s.Id == founded.FoundedFromSettlementId);
            return names.Settlement(Map, founded, mother is null ? null : DemoNames.PrefixOf(mother.Name), taken, opening: false);
        };
    }

    private static Func<int, long, long, DemoEmigrationMode, long> PlanFamilies(DemoCohortDemography demography, int week)
        => (settlementId, deaths, limit, mode) => DemoHumanLifecycle.PlanEmigrants(demography, week, settlementId, limit, mode, deaths);

    /// <summary>第 08-32 章：建築推進一週要讀的世界資訊（本週生死、知識、開墾之後的結果）。</summary>
    private DemoBuildingWeek BuildingWeek(DemoWeekReport report, DemoWorldSites sites, DemoCohortDemography population,
        DemoKnowledgeState knowledge, DemoLandDevelopmentMap land, Func<int, DemoCombatForce> forces)
    {
        var roles = population.Representatives.GroupBy(r => r.SettlementId).ToDictionary(g => g.Key, g => g.Select(r => r.Role).ToHashSet());
        var food = report.Settlements.GroupBy(l => l.SettlementId).ToDictionary(g => g.Key, g => g.Last().FoodClosing);
        var fields = DemoBuildings.FieldsNear(land, sites.Settlements.Where(s => !s.IsRuin));
        bool Knows(int id, string tech) => DemoTechCatalog.Contains(tech) && knowledge.Knows(id, DemoTechnology.Of(tech));
        return new DemoBuildingWeek(report.Week, Map, sites.Settlements,
            id => population.ResidentsOf(id),
            id => population.AdultsIn(id, DemoHumanLifecycle.Rules),
            id => ChronicleOf(id).Tier,
            Knows,
            (id, f) => f.Role is { } role ? roles.TryGetValue(id, out var held) && held.Contains(role) : f.TechId is { } tech && Knows(id, tech),
            id => forces(id).Soldiers,
            id => fields.GetValueOrDefault(id),
            id => food.GetValueOrDefault(id),
            // 第 08-23 章：市集＝城鎮以上、會以物易物或貨幣。
            id => ChronicleOf(id).Tier >= DemoSettlementTier.Town && (Knows(id, DemoFoodTrade.BarterTech) || Knows(id, DemoFoodTrade.CurrencyTech)),
            report.Events, _rng, MeteoriteOre);
    }

    /// <summary>
    /// Deterministic text fingerprint of the WHOLE mutable world state — Entity (stocks and
    /// population), RNG, Scheduler (clock and queue), History and Ledger.
    /// 第 03 章 a 節確認涵蓋：時鐘、排程、亂數與計數器、實體分配器、各帳（存量／糧食／人口／飢餓債）、
    /// 聚落、資源點、遷徙隊伍、人口身分（示範人類個體）、週報（帳、事件、遷徙、亂數計數器、ID 區間）。
    /// 人口群體只在開局由世界種子產生、建村不新增，人類名冊種子＝世界種子，皆由配方決定，不需另列
    /// （指紋寫在存檔裡，多列會讓既有存檔失效）。 Used by tests to
    /// prove that a failed commit changed nothing and that the same seed gives the same world.
    /// </summary>
    internal string StateFingerprint()
    {
        var sb = new StringBuilder();
        var inv = CultureInfo.InvariantCulture;
        sb.Append(inv, $"clock={_clock.Now.Ticks};seq={_scheduler.NextSequence};");
        foreach (var work in _scheduler.PendingInOrder())
            sb.Append(inv, $"work={work.Handle.Value}@{work.DueTime.Ticks}:{work.WorkKey};");
        var rng = _rng.Capture();
        sb.Append(inv, $"rng={rng.WorldSeed}/{rng.HistorySeed};");
        foreach (var stream in rng.Streams)
            sb.Append(inv, $"{stream.StreamId}={stream.State}#{stream.DrawCounter};");
        foreach (var kv in _reserves) sb.Append(inv, $"reserve{kv.Key}={kv.Value};");
        foreach (var kv in _settlementFood) sb.Append(inv, $"sfood{kv.Key}={kv.Value};");
        foreach (var kv in _population) sb.Append(inv, $"pop{kv.Key}={kv.Value};");
        foreach (var kv in _hungerDebt) sb.Append(inv, $"debt{kv.Key}={kv.Value};");
        foreach (var kv in _sourceStocks) sb.Append(inv, $"sstock{kv.Key}={kv.Value};"); // 第 06 章 c 節
        sb.Append(inv, $"land={_land.Fingerprint()};"); // 第 08 章 a 節
        if (_demography is not null)
        {
            sb.Append(inv, $"humanWeek={_demography.LastWeek};");
            foreach (var g in _demography.Groups)
                sb.Append(inv, $"cohort{g.SettlementId}/{g.BatchId}/{g.BirthYear}/{g.Sex}={g.Count};");
            foreach (var p in _demography.Pregnancies)
                sb.Append(inv, $"preg{p.SettlementId}/{p.BatchId}/{p.DueWeek}={p.Count};");
            foreach (var r in _demography.Representatives)
                sb.Append(inv, $"{r};");
        }
        sb.Append(inv, $"nextEntity={_entityIds.NextValue}/{_entityIds.Exhausted};");
        foreach (var site in _sites.Settlements) sb.Append(inv, $"{site};");
        foreach (var point in _sites.ResourcePoints) sb.Append(inv, $"{point};");
        foreach (var batch in _migrations) sb.Append(inv, $"{batch.Fingerprint()};");
        // 第 04-1 章：指紋＝存檔會保存的內容（近期週報＋之前的年帳與聚落事件＋聚落小史），
        // 讀檔後的世界與不中斷的世界因此得到同一個指紋。
        var windowStart = SaveWindowStart();
        foreach (var year in YearSummaries().Take(YearsBeforeWeek(windowStart))) sb.Append(inv, $"year{year};");
        foreach (var e in SettlementEvents().Where(e => e.Week < windowStart)) sb.Append(inv, $"early{e};");
        foreach (var kv in _chronicle) sb.Append(inv, $"chronicle{kv.Key}={kv.Value.Fingerprint()};");
        foreach (var kv in _debtSources) sb.Append(inv, $"debtsrc{kv.Key}={kv.Value};");
        sb.Append(inv, $"{_knowledge.Fingerprint()}"); // 第 08-6 章
        sb.Append(inv, $"{_culture.Fingerprint()}"); // 第 08-8 章 B1
        sb.Append(inv, $"{_buildings.Fingerprint()}"); // 第 08-32 章
        foreach (var p in _people.Values) sb.Append(inv, $"person{p};"); // 第 14-1 章第 7 項
        if (!_laws.IsDefault)
            sb.Append(inv, $"laws={_laws.Disasters}/{_laws.Monsters}/{_laws.Rebellions}/{_laws.BeastAttacks}/{_laws.Wars};"); // 第 08-19c 章（全開時不寫，舊存檔的指紋不變）
        foreach (var c in _lawChanges) // 第 14-1 章第 1 項（沒切換過時不寫）
            sb.Append(inv, $"lawlog{c.AfterWeek}={c.Laws.Disasters}/{c.Laws.Monsters}/{c.Laws.Rebellions}/{c.Laws.BeastAttacks}/{c.Laws.Wars};");
        foreach (var c in _ageChanges) // 第 08-6c 章：指定時代（沒指定過時不寫）
            sb.Append(inv, $"agelog{c.AfterWeek}={(c.Age is { } age ? age.ToString() : "auto")};");
        foreach (var week in _weeks.Where(w => w.Week >= windowStart))
        {
            sb.Append(inv, $"week{week.Week}@{week.WorldTime.Ticks}:ids{week.EntityIdNextOpening}-{week.EntityIdNextClosing};");
            foreach (var c in week.RngCounters) sb.Append(inv, $"rngc{c.StreamId}={c.Before}-{c.After};");
            foreach (var ledger in week.Settlements) sb.Append(inv, $"{ledger};");
            foreach (var e in week.Events) sb.Append(inv, $"{e};");
            foreach (var r in week.Appointments) sb.Append(inv, $"appoint{r};"); // 第 07-1 章 b 節
            foreach (var x in week.RepresentativeExits) sb.Append(inv, $"exit{x};");
            foreach (var m in week.Migrations) sb.Append(inv, $"{m};");
            foreach (var source in week.Sources) sb.Append(inv, $"{source};"); // 第 04 章 c 節：來源帳
        }
        foreach (var e in _history.Events) sb.Append(inv, $"{e.Fingerprint()};"); // 第 03 章 b 節：史庫

        return sb.ToString();
    }

    private void Checkpoint(DemoCommitStage stage) => FaultInjector?.Invoke(stage);

    /// <summary>
    /// 第 08-14 章第 3 節：遊戲進行中也做分層（與存檔相同：近期週報＋之前的年帳與聚落事件），記憶體不隨年數一直增加。
    /// 只有遊戲客戶端開啟；長測、驗收、測試需要全部週報，預設關閉。壓縮後的狀態與「存檔再讀檔」相同（世界指紋不變）。
    /// </summary>
    public bool CompactHistory { get; set; }

    /// <summary>【TEMP】第 08-14 章第 3 節：可丟棄的舊週報累積到這麼多週才壓縮一次（避免每週搬動）。</summary>
    internal const int TempCompactEveryWeeks = 104;

    /// <summary>【TEMP】第 04-1 章：存檔至少保留最近這麼多週的完整週報（遷徙消息、遺跡判定等只往回看幾週）。</summary>
    internal const int TempSaveWindowWeeks = 52;

    /// <summary>
    /// 第 04-1 章：存檔保留完整週報的第一週。至少最近 <see cref="TempSaveWindowWeeks"/> 週（遷徙消息、遺跡判定只往回看這麼多週），
    /// 再往前包含途中隊伍的出發週（抵達時要找出發事件），最後對齊到所在年份的第一次週結算（之前的年份只存年帳）。
    /// 飢餓債來源另存為狀態（<see cref="DebtSourceOf"/>），不需要舊週報。隨時間只會往後移。
    /// </summary>
    internal int SaveWindowStart()
    {
        var last = CommittedWeeks;
        if (last == 0)
            return 1;
        var start = last - TempSaveWindowWeeks + 1;
        foreach (var batch in _migrations)
            start = Math.Min(start, batch.DepartedWeek);
        start = Math.Max(1, start);
        return Math.Max(FirstWeekOfYear(YearsBeforeWeek(start) + 1), FirstRetainedWeek);
    }

    /// <summary>
    /// 第 04-2 章：較早事件中位置不是聚落格的（途中餓死＝當時隊伍所在格），讀檔重建正式史庫時要用。
    /// </summary>
    internal SortedDictionary<long, int[]> EarlierEventCells(int windowStart)
    {
        var result = new SortedDictionary<long, int[]>();
        foreach (var e in SettlementEvents().Where(e => e.Week < windowStart && e.Kind is DemoSettlementEventKind.MigrantStarvationDeath or DemoSettlementEventKind.BeastAttack))
        {
            var formal = _history.Find(e.EventId);
            var place = _sites.Settlements.Single(s => s.Id == e.SettlementId);
            if (formal is not null && (formal.LocationColumn != place.Column || formal.LocationRow != place.Row))
                result[e.EventId] = new[] { formal.LocationColumn, formal.LocationRow };
        }
        return result;
    }

    /// <summary>第 04-1 章：聚落最近一筆帶來飢餓債的事件（飢餓，或帶著飢餓債抵達／建立）；沒有為 0。</summary>
    internal long DebtSourceOf(int settlementId) => _debtSources.GetValueOrDefault(settlementId);

    /// <summary>第 04-1 章：依本週週報更新各聚落最近一筆飢餓債來源（與 <see cref="DemoCausalIndex.LatestDebtSourceId"/> 同一規則）。</summary>
    internal static ImmutableSortedDictionary<int, long> AdvanceDebtSources(ImmutableSortedDictionary<int, long> sources, DemoWeekReport report)
    {
        var builder = sources.ToBuilder();
        foreach (var e in report.Events)
        {
            if (e.Kind == DemoSettlementEventKind.Hunger
                || (e.Kind is DemoSettlementEventKind.Arrival or DemoSettlementEventKind.SettlementFounded
                    && report.Migrations.Any(m => m.BatchId == e.MigrationBatchId && m.Arrived && m.HungerDebtClosing > 0)))
                builder[e.SettlementId] = e.EventId;
        }
        return builder.ToImmutable();
    }

    /// <summary>第 <paramref name="week"/> 週結算日之前已完整結束的年數（365 日一年）。</summary>
    internal static int YearsBeforeWeek(int week)
        => (checked(week * 7) - 1) / DemoSettlementHistory.DaysPerYear;

    /// <summary>第 <paramref name="year"/> 年（從 1 起）的第一次週結算週次。</summary>
    internal static int FirstWeekOfYear(int year)
        => checked((year - 1) * DemoSettlementHistory.DaysPerYear) / 7 + 1;
}
