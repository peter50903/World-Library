using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Nodes;
using WorldSimulation.Core.Entity;
using WorldSimulation.Core.History;
using WorldSimulation.Core.Rng;
using WorldSimulation.Core.World.Demo;

namespace WorldSimulation.Core.World;

/// <summary>
/// 第 04-1 章：分層存檔的讀檔（存檔第 21 版起）。使用者 2026-10-22：存檔只要能回到存檔當下的狀態，
/// 過程不需要逐週保存；總綱第 4 節第 10 條：只需偵測損毀、版本不符、內部不一致，不以防竄改為需求。
/// ① 由種子決定、成本很低的部分（時鐘、排程、十條亂數流、地圖、開局聚落）重算，不讀檔案；
/// ② 目前狀態（聚落、存量、人口、途中隊伍、實體 ID、群體人口、正式史庫、聚落小史）與近期週報直接安裝，
///    安裝前做內部一致性檢查：近期週報每帳平衡（<see cref="DemoWeeklySettlement.Verify"/>）、週次連續、事件與聚落相符、
///    亂數計數器逐週銜接、途中隊伍與最後一週帳一致、群體人口＝帳上人口，以及全部世界不變量（<see cref="DemoInvariants"/>）；
/// ③ 安裝後重新匯出必須與檔案完全相同。
/// 不再從第 1 週重播整條帳鏈（第 04 章舊做法，存檔隨年數無限變大）。
/// </summary>
public sealed partial class DemoObserverWorld
{
    private static DemoObserverWorld ImportDirectSnapshot(
        string json, JsonElement root, WorldRecipe recipe, DemoWeeklyTempConfig weekly, int days)
    {
        var state = root.GetProperty("State");

        // ① 種子決定的部分：重算，不讀檔案。
        var candidate = new DemoObserverWorld(recipe, weekly);
        // 第 08-6c 章：指定時代的紀錄先裝上（下面的來源帳要用每週的時代核對）。
        candidate.InstallAgeChanges(ReadAgeChanges(state, days / 7));
        var map = candidate.Map;
        var initialSites = candidate._sites;
        for (var i = 0; i < days; i++)
            candidate.AdvanceOneDayCore(settleWeekly: false);

        // ② 近期週報與較早的年帳、事件。
        var weekCount = days / 7;
        var weekBase = state.GetProperty("WeekBase").GetInt32();
        if (weekBase < 0 || weekBase > weekCount
            || (weekBase > 0 && FirstWeekOfYear(YearsBeforeWeek(weekBase + 1) + 1) != weekBase + 1))
            Reject("近期週報的起點不合法（必須是某一年的第一次週結算）");
        var reports = ReadWeekReports(state.GetProperty("WeekReports"));
        if (reports.Count != weekCount - weekBase)
            Reject("週報數量與世界日期不符");
        for (var i = 0; i < reports.Count; i++)
        {
            var report = reports[i];
            if (report.Week != weekBase + i + 1 || report.WorldTime != TimeSpan.FromDays(7L * report.Week))
                Reject($"第 {weekBase + i + 1} 份週報的週次或世界時間不符");
            DemoWeeklySettlement.Verify(report);
        }
        var earlierYears = ReadArray<DemoYearSummary>(state, "EarlierYears");
        var expectedYears = weekBase == 0 ? 0 : YearsBeforeWeek(weekBase + 1);
        if (earlierYears.Count != expectedYears || earlierYears.Where((y, i) => y.Year != i + 1).Any())
            Reject("較早年份的年帳缺漏或年份不連續");
        var earlierEvents = ReadArray<DemoSettlementEvent>(state, "EarlierEvents");
        if (earlierEvents.Any(e => e.Week < 1 || e.Week > weekBase))
            Reject("較早的聚落事件週次不在近期週報之前");
        var chronicle = state.GetProperty("Chronicle").Deserialize<Dictionary<int, DemoSettlementChronicle>>()
            ?? throw new InvalidDataException("TEMP 存檔缺少聚落小史。");

        // 聚落：開局聚落＝種子產生的結果；之後的新聚落依序套用建立（ID 遞增、空格、非水域）。
        var settlements = ReadArray<DemoSettlement>(state, "Settlements");
        var points = ReadArray<DemoResourcePoint>(state, "ResourcePoints");
        var groups = ReadArray<DemoPopGroup>(state, "PopulationGroups");
        var sites = RebuildSites(map, initialSites, settlements, weekCount);
        if (!points.SequenceEqual(sites.ResourcePoints) || !groups.SequenceEqual(sites.PopGroups))
            Reject("資源點或人口群體與聚落紀錄不一致");
        if (chronicle.Keys.Any(id => sites.Settlements.All(s => s.Id != id)))
            Reject("聚落小史指向不存在的聚落");
        foreach (var report in reports)
            CheckEvents(report, sites);
        // 第 04 章 c 節：近期週報的來源帳對照地圖重算（來源清單、再生、份額只給可及聚落、需求與勞力上限、取水與腐敗）。
        // 存量從保留的第一週期初起逐週銜接。
        var stocks = reports.Count == 0 ? new Dictionary<int, long>()
            : reports[0].Sources.Where(x => x.StockOpening > 0).ToDictionary(x => x.SourceId, x => x.StockOpening);
        // 第 08-6 章 c 節：開墾完成的格（每格只能開墾完成一次）。
        // 第 08-11 章：農田荒廢後可再開墾——同一格的開墾完成與荒廢事件必須交替（先開墾）。
        var landEvents = earlierEvents.Concat(reports.SelectMany(r => r.Events))
            .Where(e => e.Kind is DemoSettlementEventKind.FarmlandCleared or DemoSettlementEventKind.FarmlandAbandoned)
            .OrderBy(e => e.EventId).ToList();
        if (landEvents.Any(e => e.Count < 1 || e.Count > (long)map.Columns * map.Rows)
            || landEvents.GroupBy(e => e.Count).Any(g => g.Select((e, i) => (e.Kind == DemoSettlementEventKind.FarmlandCleared) != (i % 2 == 0)).Any(bad => bad)))
            Reject("開墾完成或農田荒廢事件的格編號不合法或順序錯誤");
        IReadOnlyCollection<DemoCellRef> FarmlandBefore(int week)
            => landEvents.Where(e => e.Week < week).GroupBy(e => e.Count)
                .Where(g => g.Last().Kind == DemoSettlementEventKind.FarmlandCleared)
                .Select(g => DemoLandClearing.CellOf(map, g.Key)).ToArray();
        var waterKnowledge = state.GetProperty("Knowledge").Deserialize<DemoKnowledgeState>() ?? DemoKnowledgeState.Initial;
        bool WellsAt(int settlementId, int week) => waterKnowledge.Records is not null && DemoKnowledge.Wells(waterKnowledge, sites.Settlements, settlementId, week);
        // 第 08-8 章 B2：生計文化加成依主要文化變化紀錄（其餘文化欄位在下方驗證）。
        var cultureHistory = state.GetProperty("Culture").Deserialize<DemoCultureState>() ?? DemoCultureState.Empty;
        // 第 12-1 章 C1：狩獵加成依年度名單（野生動物其餘欄位在下方驗證）。
        var wildlife = state.TryGetProperty("Wildlife", out var wl) ? wl.Deserialize<DemoWildlifeState>() ?? DemoWildlifeState.Empty : DemoWildlifeState.Empty;
        // 第 08-23 章：貿易只是移轉（全部賣的＝全部買的）；週帳記的「上週收入」＝上週收的糧稅＋買進的糧。
        DemoWeekReport? previousReport = null;
        foreach (var report in reports)
        {
            if (report.Settlements.Sum(l => l.FoodTradeOut) != report.Settlements.Sum(l => l.FoodTradeIn))
                Reject($"第 {report.Week} 週的糧食貿易買賣不相等");
            var before = previousReport is not null && previousReport.Week == report.Week - 1
                ? previousReport.Settlements.ToDictionary(l => l.SettlementId, l => checked(l.FoodTaxReceived + l.FoodTradeIn))
                : null;
            foreach (var ledger in report.Settlements)
                if (before is not null && ledger.FoodIncome != before.GetValueOrDefault(ledger.SettlementId))
                    Reject($"第 {report.Week} 週聚落 #{ledger.SettlementId} 記的上週收入與上週帳不符");
            previousReport = report;
        }
        foreach (var report in reports)
            CheckSourceLedgers(report, map, sites, weekly, stocks, FarmlandBefore, WellsAt,
                (s, week) => (waterKnowledge.Records is null ? 0
                    : DemoKnowledge.SourcePercent(waterKnowledge, sites, map, s, week, cultureHistory.MainHistory is null ? null : cultureHistory.TraitsAt,
                        wildlife.Hunting is null ? null : wildlife.HuntingAt, wildlife.Spells))
                    + DemoAges.SourcePercent(candidate.AgeAtWeek(week), s.Kind)); // 第 08-6c 章：霜雪時代減產；第 08-101 章：烈日時代農田減產
        // C04：近期週報的配號區間逐週銜接，且每週恰好被本週新實體填滿。
        long? entityNext = reports.Count == 0 ? null : reports[0].EntityIdNextOpening;
        foreach (var report in reports)
            entityNext = CheckEntityIdRange(report, sites, entityNext!.Value);

        // 亂數計數器在近期週報內逐週銜接，最後一週提交後＝世界亂數狀態（C05）。
        var rngCounters = reports.Count == 0
            ? candidate._rng.Capture().Streams.ToDictionary(x => x.StreamId, x => x.DrawCounter)
            : reports[0].RngCounters.ToDictionary(c => c.StreamId, c => c.Before);
        foreach (var report in reports)
            CheckRngCounters(report, rngCounters);
        if (candidate._rng.Capture().Streams.Any(x => rngCounters[x.StreamId] != x.DrawCounter))
            Reject("最後一週亂數流計數器與世界亂數狀態不一致");

        // 目前存量。
        var reserves = ReadBalances(state, "Reserves");
        var food = ReadBalances(state, "SettlementFood");
        var population = ReadBalances(state, "Population");
        var debt = ReadBalances(state, "HungerDebt");
        var sourceStocks = ReadBalances(state, "SourceStocks");
        if (!sites.ResourcePoints.Select(p => p.Id).ToHashSet().SetEquals(reserves.Keys)
            || new[] { food, population, debt }.Any(d => !sites.Settlements.Select(s => s.Id).ToHashSet().SetEquals(d.Keys))
            || new[] { reserves, food, population, debt, sourceStocks }.Any(d => d.Values.Any(v => v < 0))
            || sourceStocks.Values.Any(v => v == 0))
            Reject("目前存量與聚落不對應或出現負值");
        var entityIds = state.GetProperty("EntityIds").Deserialize<EntityIdAllocatorSnapshot>()
            ?? throw new InvalidDataException("TEMP 存檔缺少實體 ID 分配器狀態。");
        if (entityIds.Version != EntityIdAllocatorSnapshot.CurrentVersion || entityIds.Exhausted)
            Reject("實體 ID 分配器狀態不合法");

        // 途中隊伍＝最後一週仍在路上的帳（出發週一定在近期週報內，見 SaveWindowStart）。
        var batches = ReadArray<DemoMigrationBatch>(state, "MigrationBatches");
        var transit = new SortedDictionary<int, DemoMigrationWeekLedger>();
        var departedWeek = new Dictionary<int, int>();
        foreach (var report in reports)
            foreach (var m in report.Migrations.Where(m => m.Departed))
                departedWeek[m.BatchId] = report.Week;
        if (reports.Count > 0)
            foreach (var m in reports[^1].Migrations.Where(m => !m.Arrived && m.PopulationClosing > 0))
                transit[m.BatchId] = m;
        if (batches.Any(b => !departedWeek.ContainsKey(b.Id)))
            Reject("途中隊伍的出發週不在近期週報內");
        CheckBatchesInTransit(batches, transit, departedWeek, sites, map, weekCount);

        // 安裝到尚未交給呼叫端的候選世界。
        // 第 08-19c 章：世界法則（加入前的存檔沒有這一欄＝全開）。
        candidate._laws = state.TryGetProperty("Laws", out var laws) && laws.ValueKind == JsonValueKind.Object
            ? laws.Deserialize<DemoWorldLaws>() ?? DemoWorldLaws.Default : DemoWorldLaws.Default;
        candidate._lawChanges = ReadLawChanges(state, candidate._laws, weekCount);
        candidate._weekBase = weekBase;
        candidate._weeks = reports.ToImmutableList();
        candidate._frozenYears = earlierYears.ToImmutableList();
        candidate._earlierEvents = earlierEvents.ToImmutableList();
        candidate._chronicle = chronicle.ToImmutableSortedDictionary();
        var debtSources = ReadBalances(state, "DebtSources");
        if (debtSources.Keys.Any(id => sites.Settlements.All(s => s.Id != id)) || debtSources.Values.Any(v => v < 1))
            Reject("飢餓債來源指向不存在的聚落或事件");
        candidate._debtSources = debtSources.ToImmutableSortedDictionary();
        // 第 08-6 章：知識樹與時代（結構檢查：聚落存在、進度在範圍內、習得週不晚於現在、時代與習得一致）。
        var knowledge = state.GetProperty("Knowledge").Deserialize<DemoKnowledgeState>()
            ?? throw new InvalidDataException("TEMP 存檔缺少知識樹。");
        if (knowledge.Records is null || !Enum.IsDefined(knowledge.Era)
            || knowledge.Records.Any(r => r is null || sites.Settlements.All(s => s.Id != r.SettlementId) || DemoKnowledge.IsOpening(r.Technology)
                || r.Progress < 0 || r.Progress > DemoKnowledge.ThresholdOf(r.Technology) || r.LearnedWeek < 0 || r.LearnedWeek > weekCount
                || (r.LearnedWeek > 0) != (r.Progress == DemoKnowledge.ThresholdOf(r.Technology)))
            || knowledge.Records.GroupBy(r => (r.SettlementId, r.Technology)).Any(g => g.Count() > 1)
            || (knowledge.Era == DemoEra.Hope) != knowledge.Records.All(r => !r.Learned)
            || (knowledge.Era != DemoEra.Hope && (knowledge.EraWeek < 1 || knowledge.EraWeek > weekCount)))
            Reject("知識樹或時代不合法");
        candidate._knowledge = knowledge with { Records = knowledge.Records.ToImmutableList() };
        // 第 08-8 章 B1：文化（文化編號唯一、比例合計千分之一千且指向存在的文化與聚落）。
        var culture = state.GetProperty("Culture").Deserialize<DemoCultureState>()
            ?? throw new InvalidDataException("TEMP 存檔缺少文化。");
        if (culture.Cultures is null || culture.Settlements is null || culture.Batches is null || culture.Representatives is null || culture.Contacts is null)
            Reject("文化狀態不完整");
        var cultureIds = culture.Cultures.Select(c => c.Id).ToHashSet();
        bool BadShares(IReadOnlyList<DemoCultureShare>? shares)
            => shares is null || shares.Count == 0 || shares.Sum(x => x.Permille) != 1000
               || shares.Any(x => x.Permille <= 0 || !cultureIds.Contains(x.CultureId))
               || shares.Select(x => x.CultureId).Distinct().Count() != shares.Count;
        if (cultureIds.Count != culture.Cultures.Count || culture.Cultures.Any(c => c.Id < 1 || c.Traits is null || string.IsNullOrWhiteSpace(c.Name))
            || culture.Settlements.Any(x => sites.Settlements.All(s => s.Id != x.SettlementId) || BadShares(x.Shares))
            || culture.Settlements.Select(x => x.SettlementId).Distinct().Count() != culture.Settlements.Count
            || culture.Batches.Any(x => BadShares(x.Shares))
            || culture.Representatives.Any(r => !cultureIds.Contains(r.CultureId))
            // 第 08-8 章 B4：子文化指向較早的上層文化；往來計時不晚於目前週次、每聚落一筆。
            || culture.Cultures.Any(c => c.ParentId != 0 && (c.ParentId >= c.Id || !cultureIds.Contains(c.ParentId)))
            || culture.Contacts.Any(x => x.LastContactWeek < 0 || x.LastContactWeek > days / 7 || sites.Settlements.All(s => s.Id != x.SettlementId))
            || culture.Contacts.Select(x => x.SettlementId).Distinct().Count() != culture.Contacts.Count
            // 第 08-8 章 B2：主要文化紀錄指向存在的聚落與文化、每聚落週次遞增，最後一筆＝目前的主要文化。
            || culture.MainHistory is null
            || culture.MainHistory.Any(h => !cultureIds.Contains(h.CultureId) || h.Week < 0 || h.Week > days / 7 || sites.Settlements.All(s => s.Id != h.SettlementId))
            || culture.MainHistory.GroupBy(h => h.SettlementId).Any(g => g.Zip(g.Skip(1)).Any(p => p.Second.Week <= p.First.Week))
            || culture.Settlements.Any(x => culture.MainHistory.LastOrDefault(h => h.SettlementId == x.SettlementId)?.CultureId
                != x.Shares.OrderByDescending(s => s.Permille).ThenBy(s => s.CultureId).First().CultureId))
            Reject("文化狀態不合法");
        // 第 08-8 章 B3：信仰（編號唯一、比例合計千分之一千且指向存在的信仰或無信仰、代表人物信仰存在）。
        var faith = culture.Faith;
        if (faith?.Faiths is null || faith.Settlements is null || faith.Batches is null || faith.Representatives is null)
            Reject("信仰狀態不完整");
        var faithIds = faith!.Faiths.Select(f => f.Id).ToHashSet();
        bool BadFaith(IReadOnlyList<DemoCultureShare>? shares)
            => shares is null || shares.Count == 0 || shares.Sum(x => x.Permille) != 1000
               || shares.Any(x => x.Permille <= 0 || (x.CultureId != 0 && !faithIds.Contains(x.CultureId)))
               || shares.Select(x => x.CultureId).Distinct().Count() != shares.Count;
        if (faithIds.Count != faith.Faiths.Count || faith.Faiths.Any(f => f.Id < 1 || f.Tenets is null || f.Doctrines is null || string.IsNullOrWhiteSpace(f.Name)
                || sites.Settlements.All(s => s.Id != f.FounderSettlementId) || sites.Settlements.All(s => s.Id != f.HolySite))
            || faith.Settlements.Any(x => sites.Settlements.All(s => s.Id != x.SettlementId) || BadFaith(x.Shares))
            || faith.Settlements.Select(x => x.SettlementId).Distinct().Count() != faith.Settlements.Count
            || faith.Batches.Any(x => BadFaith(x.Shares))
            || faith.Representatives.Any(r => !faithIds.Contains(r.CultureId))
            || faith.Sacred is null || faith.Sacred.Any(h => h is null || !faithIds.Contains(h.Keeper) || sites.Settlements.All(s => s.Id != h.SiteId)) // 第 08-94 章
            || faith.Sacred.Select(h => h.SiteId).Distinct().Count() != faith.Sacred.Count)
            Reject("信仰狀態不合法");
        // 第 12-1 章 C1：野生動物（每格一組、不超過承載、狩獵名單指向存在的聚落且週次遞增）。
        if (weekly.HumanLifecycleEnabled)
        {
            if (wildlife.Hunting is null || wildlife.Prey.IsDefault || wildlife.Wolves.IsDefault
                || wildlife.Prey.Length != map.Cells.Count || wildlife.Wolves.Length != map.Cells.Count
                || map.Cells.Select((c, i) => (c, i)).Any(x => wildlife.Prey[x.i] < 0 || wildlife.Wolves[x.i] < 0
                    || wildlife.Prey[x.i] > DemoWildlife.Capacity(x.c).Prey || wildlife.Wolves[x.i] > DemoWildlife.Capacity(x.c).Wolves)
                || wildlife.LastYearWeek < 0 || wildlife.LastYearWeek > days / 7
                || wildlife.Hunting.Any(h => h.SettlementIds is null || h.SettlementIds.Any(id => sites.Settlements.All(s => s.Id != id)))
                || wildlife.Hunting.Zip(wildlife.Hunting.Skip(1)).Any(p => p.Second.FromWeek <= p.First.FromWeek)
                // 第 12-1 章 C3b：環境狀態指向存在的聚落、期間正確、格在地圖內。
                || wildlife.Spells is null
                || wildlife.Spells.Any(x => x.Cells is null || !DemoEnvironment.IsSpell(x.Kind) || x.FromWeek < 0 || x.FromWeek > days / 7
                    || x.ToWeek != x.FromWeek + DemoEnvironment.Duration(x.Kind)
                    || sites.Settlements.All(s => s.Id != x.SettlementId)
                    || x.Cells.Any(c => c.Column < 0 || c.Row < 0 || c.Column >= map.Columns || c.Row >= map.Rows)))
                Reject("野生動物狀態不合法");
            candidate._wildlife = wildlife with
            {
                Hunting = wildlife.Hunting.Select(h => h with { SettlementIds = h.SettlementIds.ToImmutableList() }).ToImmutableList(),
                Spells = wildlife.Spells!.Select(x => x with { Cells = x.Cells.ToImmutableList() }).ToImmutableList()
            };
        }
        candidate._culture = culture with
        {
            Cultures = culture.Cultures.ToImmutableList(),
            Settlements = culture.Settlements.ToImmutableList(),
            Batches = culture.Batches.ToImmutableList(),
            Representatives = culture.Representatives.ToImmutableList(),
            Contacts = culture.Contacts.ToImmutableList(),
            MainHistory = culture.MainHistory!.ToImmutableList(),
            Faith = faith with
            {
                Faiths = faith.Faiths.Select(f => f with { Tenets = f.Tenets.ToImmutableList(), Doctrines = f.Doctrines.ToImmutableList() }).ToImmutableList(),
                Settlements = faith.Settlements.ToImmutableList(),
                Batches = faith.Batches.ToImmutableList(),
                Representatives = faith.Representatives.ToImmutableList(),
                Sacred = faith.Sacred.ToImmutableList() // 第 08-94 章
            }
        };
        // 第 08-6 章 e 節：近期週帳的工具加成＝該週以前已習得鍛造。
        foreach (var report in reports)
            foreach (var ledger in report.Settlements)
                if (ledger.ToolYieldPercent != DemoKnowledge.ToolYieldPercent(knowledge, ledger.SettlementId, report.Week)
                    && weekly.SharedCatchmentEnabled)
                    Reject($"第 {report.Week} 週聚落 #{ledger.SettlementId} 的工具加成與知識樹不符");
        // 第 08-6 章 c 節：土地開發狀態（開墾只在開拓時代發生；開墾中是每週進度的倍數、農田一律 100%；只有草原、非聚落格）。
        var parcels = ReadArray<DemoLandParcel>(state, "Land");
        if (parcels.Count > 0 && knowledge.Era == DemoEra.Hope)
            Reject("希望時代不會有開墾的土地");
        var land = DemoLandDevelopmentMap.Empty;
        foreach (var parcel in parcels)
        {
            if (parcel is null || parcel.State == DemoLandDevelopment.Undeveloped || land.ParcelAt(parcel.Cell) is not null
                || (parcel.State == DemoLandDevelopment.Farmland && parcel.DevelopmentPercent != 100)
                || (parcel.State == DemoLandDevelopment.Clearing && parcel.DevelopmentPercent % DemoLandClearing.TempPercentPerWeek != 0))
                Reject("土地開發狀態不合法");
            try { land = land.With(map, sites, parcel!); }
            catch (Exception ex) when (ex is InvalidOperationException or ArgumentOutOfRangeException)
            {
                Reject($"土地開發狀態不合法：{ex.Message}");
            }
        }
        if (!land.FarmlandCells().ToHashSet().SetEquals(FarmlandBefore(int.MaxValue)))
            Reject("農田與開墾完成、荒廢事件不一致");
        candidate._land = land;
        // 第 08-32 章：建築——聚落存在、依編號排序、建築編號不重複且小於下一個編號、在建築表裡、耐久度與進度合法、庫存不為負。
        var buildings = state.TryGetProperty("Buildings", out var bd) && bd.ValueKind == JsonValueKind.Object
            ? bd.Deserialize<DemoBuildingsState>() ?? DemoBuildingsState.Empty : DemoBuildingsState.Empty;
        // 第 08-93 章：修正前的存檔可能有小屋扣成負數（大宅壞掉時扣錯），讀檔時把負的小屋改由大宅抵（總數照舊），其他照常檢查。
        if (buildings.Holdings is not null && buildings.Holdings.Any(h => h is not null && h.Dwellings < 0))
            buildings = buildings with
            {
                Holdings = buildings.Holdings.Select(h => h is null || h.Dwellings >= 0 ? h!
                    : h with { LargeDwellings = Math.Max(0, h.LargeDwellings + h.Dwellings), Dwellings = 0 }).ToList()
            };
        // 第 08-93 章（平衡體檢：小地圖百年後存檔讀不回來）：拒絕時寫出是哪個聚落、哪一項不合法，才查得出原因。
        string? BadBuildings()
        {
            if (buildings.Holdings is null)
                return "沒有領地表";
            DemoHolding? previous = null;
            foreach (var h in buildings.Holdings)
            {
                if (h?.Buildings is null)
                    return "領地缺建築表";
                if (previous is not null && h.SettlementId <= previous.SettlementId)
                    return $"聚落 #{h.SettlementId} 排序錯";
                if (sites.Settlements.All(s => s.Id != h.SettlementId))
                    return $"聚落 #{h.SettlementId} 不存在";
                if (h.Dwellings < 0 || h.LargeDwellings < 0 || h.RuinedDwellings < 0 || h.DwellingProgress < 0 || h.Wood < 0 || h.Stone < 0 || h.Iron < 0)
                    return $"聚落 #{h.SettlementId} 有負數（住宅 {h.Dwellings}、大宅 {h.LargeDwellings}、毀損 {h.RuinedDwellings}、進度 {h.DwellingProgress}、木 {h.Wood}、石 {h.Stone}、鐵 {h.Iron}）";
                foreach (var b in h.Buildings)
                {
                    if (b is null || b.DefId is null || !DemoBuildingCatalog.Contains(b.DefId))
                        return $"聚落 #{h.SettlementId} 有未知建築 {b?.DefId}";
                    if (b.Id <= 0 || b.Id >= buildings.NextBuildingId)
                        return $"聚落 #{h.SettlementId} 的 {b.DefId} 編號 {b.Id}（下一個 {buildings.NextBuildingId}）";
                    if (b.Durability is < 0 or > 1000 || b.Progress < 0)
                        return $"聚落 #{h.SettlementId} 的 {b.DefId} 耐久 {b.Durability}、進度 {b.Progress}";
                    if (b.SinceWeek < 0 || b.SinceWeek > weekCount)
                        return $"聚落 #{h.SettlementId} 的 {b.DefId} 起始週 {b.SinceWeek}（已結算 {weekCount} 週）";
                    if (!Enum.IsDefined(b.Status))
                        return $"聚落 #{h.SettlementId} 的 {b.DefId} 狀態 {b.Status}";
                }
                previous = h;
            }
            return buildings.Holdings.SelectMany(h => h.Buildings).GroupBy(b => b.Id).FirstOrDefault(g => g.Count() > 1) is { } dup
                ? $"建築編號 {dup.Key} 重複" : null;
        }
        if (BadBuildings() is { } why)
            Reject("建築狀態不合法：" + why);
        candidate._buildings = buildings with { Holdings = buildings.Holdings.Select(h => h with { Buildings = h.Buildings.ToArray() }).ToArray() };
        candidate._reserves = reserves.ToImmutableSortedDictionary();
        candidate._settlementFood = food.ToImmutableSortedDictionary();
        candidate._population = population.ToImmutableSortedDictionary();
        candidate._hungerDebt = debt.ToImmutableSortedDictionary();
        candidate._sourceStocks = sourceStocks.ToImmutableSortedDictionary();
        candidate._migrations = batches.ToImmutableList();
        candidate._entityIds = entityIds;
        candidate._sites = sites;

        if (weekly.HumanLifecycleEnabled)
        {
            var supplied = state.GetProperty("Demography").Deserialize<DemoCohortSnapshot>()
                ?? throw new InvalidDataException("Missing human cohort snapshot.");
            if (supplied.Groups.IsDefault || supplied.Pregnancies.IsDefault || supplied.LastWeek != weekCount)
                Reject("群體人口快照缺漏或週次不符");
            var people = DemoCohortDemography.Restore(supplied);
            if (sites.Settlements.Any(place => people.ResidentsOf(place.Id) != population[place.Id])
                // 第 07 章 b 節：途中隊伍的人數＝攜帶的人數；沒有不屬於任何現存隊伍的旅人。
                || batches.Any(b => people.MembersOf(b.Id) != b.People)
                || people.Groups.Any(g => g.BatchId > 0 && batches.All(b => b.Id != g.BatchId))
                || people.Representatives.Any(r => sites.Settlements.All(s => s.Id != r.SettlementId)))
                Reject("群體人口與聚落、隊伍人數不一致");
            candidate._demography = people;
        }
        candidate._people = ReadPeople(state, candidate._demography?.Representatives ?? (IReadOnlyList<DemoRepresentative>)Array.Empty<DemoRepresentative>(),
            sites, weekCount);

        // 第 04-2 章：正式史庫不另存——由較早事件與近期週報經提交時同一個轉換器重建，並逐筆驗證
        // （編號連續、時間不倒退、原因指向既有事件）。
        var cells = state.GetProperty("EarlierEventCells").Deserialize<Dictionary<long, int[]>>()
            ?? throw new InvalidDataException("TEMP 存檔缺少較早事件的位置。");
        if (cells.Any(kv => kv.Value is not { Length: 2 } || !map.Contains(kv.Value[0], kv.Value[1])
                || earlierEvents.All(e => e.EventId != kv.Key)))
            Reject("較早事件的位置不合法");
        try
        {
            candidate._history = RebuildHistory(earlierEvents, cells, reports, sites);
        }
        catch (InvalidOperationException ex)
        {
            throw new InvalidDataException($"TEMP 存檔被拒絕：正式史庫無法由事件重建（{ex.Message}）。", ex);
        }
        // #88／#97：近期週報的事件與週帳雙向核對、直接原因合法（較早事件只建索引）。
        var causal = candidate.BuildCausalIndex();
        if (causal.Problems.Count > 0)
            Reject($"事件因果證據不合法（{causal.Problems[0]}；共 {causal.Problems.Count} 項）");

        // 第 08 章 c 節：讀檔與長測共用同一份不變量註冊表（第 04-1 章起從近期週報第一週檢查）。
        if (DemoInvariants.Check(candidate).FirstOrDefault(r => !r.Ok) is { } broken)
            Reject($"不變量 {broken.Id}（{broken.Name}）不成立：{broken.Problems[0]}");

        // ③ 安裝後重新匯出必須與檔案完全相同（含重算的時鐘、排程、亂數與世界指紋）。
        if (!JsonNode.DeepEquals(JsonNode.Parse(json), JsonNode.Parse(candidate.ExportTempSave())))
            Reject("存檔內容與種子重算或驗證後的狀態不一致");
        return candidate;
    }

    /// <summary>
    /// 第 04 章 c 節：來源帳（內部守恆已由 <see cref="DemoWeeklySettlement.Verify"/> 檢查）再對照地圖：
    /// 來源清單＝依地圖與聚落重算（預算＞0）；份額只給可及範圍內的聚落；每聚落合計 ≤ 需求且 ≤ 勞力上限。
    /// 第 07 章 c 節起共享採集情境也會建村與成為遺跡：來源清單依當週開始時的人造佔格重算。
    /// </summary>
    private static void CheckSourceLedgers(DemoWeekReport report, DemoHexWorld map, DemoWorldSites sites, DemoWeeklyTempConfig weekly,
        Dictionary<int, long> stocks, Func<int, IReadOnlyCollection<DemoCellRef>> farmlandBefore, Func<int, int, bool> wellsAt,
        Func<DemoCatchmentFoodSource, int, long> sourcePercent)
    {
        var w = report.Week;
        if (!weekly.SharedCatchmentEnabled)
        {
            if (report.Sources.Count != 0 || report.Settlements.Any(l => l.SourceSlack != 0))
                Reject($"第 {w} 週來源帳：非共享採集情境不應有來源帳或來源餘量");
            return;
        }
        // 第 08-1 章：聚落帳上的來源餘量＝依地圖與本週來源帳重算（生育與擁擠外移都依它）。
        var slack = DemoCrowding.SlackInReach(map,
            sites.Settlements.Where(s => s.FoundedWeek < w && !(s.IsRuin && s.RuinedWeek < w)), report.Sources);
        foreach (var ledger in report.Settlements)
        {
            if (ledger.SourceSlack != slack.GetValueOrDefault(ledger.SettlementId))
                Reject($"第 {w} 週聚落 #{ledger.SettlementId} 的來源餘量與地圖重算不符");
        }
        // 第 06 章 c 節：期初存量＝上週期末、再生＝min(每週供應, 上限－期初)，由帳鏈重算後逐項比對。
        // 第 08-6 章 c 節：本週的農田＝更早週次開墾完成的格（由事件重建）。
        var expected = DemoSourceWeekLedger.Plan(
            DemoForagingWorld.WithPercent(DemoForagingWorld.Sources(map, sites.OccupiedCellsAtWeek(w), farmlandBefore(w)),
                s => sourcePercent(s, w)), // 第 08-12 章：技術加成
            stocks, DemoForagingWorld.Settings.SourceStockCapWeeks);
        if (report.Sources.Count != expected.Count)
            Reject($"第 {w} 週來源帳筆數 {report.Sources.Count} 與地圖重算 {expected.Count} 不符");
        for (var i = 0; i < expected.Count; i++)
        {
            var source = report.Sources[i];
            var (truth, opening, regenerated, supply) = expected[i];
            if (source.SourceId != truth.Id || source.Kind != truth.Kind || source.Column != truth.Column
                || source.Row != truth.Row || source.FoodAvailable != truth.FoodAvailable
                || source.StockOpening != opening || source.Regenerated != regenerated || source.WeeklySupply != supply)
                Reject($"第 {w} 週來源 #{source.SourceId} 的種類、位置、存量或再生與地圖及上週帳重算不符");
            var origin = map.GetCell(source.Column, source.Row);
            var includeOrigin = DemoCatchmentSourceKinds.IncludesOrigin(source.Kind);
            foreach (var share in source.Shares)
            {
                var place = sites.Settlements.FirstOrDefault(s => s.Id == share.SettlementId);
                if (place is null || !DemoHexFoodCatchment.IsInReach(origin, map.GetCell(place.Column, place.Row), includeOrigin))
                    Reject($"第 {w} 週來源 #{source.SourceId} 分給了範圍外的聚落 #{share.SettlementId}");
            }
        }
        foreach (var ledger in report.Settlements)
        {
            var total = report.Sources.SelectMany(x => x.Shares).Where(x => x.SettlementId == ledger.SettlementId).Sum(x => x.Food);
            var need = DemoCrowding.Claim(weekly.HumanLifecycleEnabled, checked(ledger.FoodConsumed + ledger.FoodShortage), ledger.FoodOpening);
            var workers = (ledger.AdultWorkersOpening < 0 ? ledger.PopulationOpening : ledger.AdultWorkersOpening) - ledger.WaterCarriers;
            var labour = ledger.LabourCap(workers, weekly); // 第 08-6 章 e 節：工具加成另依知識樹驗證
            if (total > need || total > labour)
                Reject($"第 {w} 週聚落 #{ledger.SettlementId} 的採集合計 {total} 超過需求 {need} 或勞力上限 {labour}");
        }
        // 第 06 章 d 節：取水者、缺水債、腐敗與需求依規則重算比對。
        var survival = DemoSurvivalTempSettings.Current;
        foreach (var ledger in report.Settlements)
        {
            var place = sites.Settlements.Single(s => s.Id == ledger.SettlementId);
            var people = ledger.PopulationOpening;
            var adults = Math.Min(people, ledger.AdultWorkersOpening < 0 ? people : ledger.AdultWorkersOpening);
            var (carriers, served) = DemoMigrationRoutes.WaterPlan(map, new DemoCellRef(place.Column, place.Row),
                wellsAt(place.Id, report.Week), people, adults); // 第 08-11 章
            if (ledger.WaterCarriers != carriers
                || ledger.WaterShortage != DemoSurvivalTempSettings.DehydrationDebt(people - served, weekly.FoodPerPersonPerWeek)
                || !SpoilageMatches(ledger.FoodSpoiled, ledger.FoodOpening) // 第 08-37 章：糧倉
                || ledger.FoodConsumed + ledger.FoodShortage != survival.Demand(adults, people - adults, weekly.FoodPerPersonPerWeek))
                Reject($"第 {w} 週聚落 #{ledger.SettlementId} 的取水、缺水、腐敗或需求與規則重算不符");
        }
        // 第 08-19g 章：糧稅只是移轉（全部繳的＝全部收的）。
        if (report.Settlements.Sum(l => l.FoodTaxPaid) != report.Settlements.Sum(l => l.FoodTaxReceived))
            Reject($"第 {w} 週的糧稅繳收不相等");

        stocks.Clear();
        foreach (var source in report.Sources.Where(x => x.StockClosing > 0))
            stocks[source.SourceId] = source.StockClosing;
    }

    /// <summary>第 04-2 章：較早事件（依週次分批）＋近期週報 → 正式史庫（與提交時同一個轉換器）。</summary>
    private static EventHistory RebuildHistory(IReadOnlyList<DemoSettlementEvent> earlier, IReadOnlyDictionary<long, int[]> cells,
        IReadOnlyList<DemoWeekReport> reports, DemoWorldSites sites)
    {
        var batches = new List<IReadOnlyList<WorldEvent>>();
        foreach (var week in earlier.GroupBy(e => e.Week).OrderBy(g => g.Key))
        {
            var first = week.First();
            var pseudo = new DemoWeekReport(week.Key, first.WorldTime, Array.Empty<DemoSettlementWeekLedger>(), week.ToArray());
            batches.Add(DemoEventProjection.ToWorldEvents(pseudo, sites, null)
                .Select(e => cells.TryGetValue(e.EventId, out var at) ? e with { LocationColumn = at[0], LocationRow = at[1] } : e)
                .ToArray());
        }
        foreach (var report in reports)
            batches.Add(DemoEventProjection.ToWorldEvents(report, sites, null));
        return EventHistory.Rebuild(batches);
    }

    /// <summary>第 08-37 章：有糧倉的聚落腐敗少一半（週報不記那一週有沒有糧倉，兩種都接受）。</summary>
    private static bool SpoilageMatches(long spoiled, long opening)
    {
        var full = DemoSurvivalTempSettings.Spoilage(opening);
        return spoiled == full || spoiled == full - full * DemoBuildingBonus.TempGranarySpoilageCut / 100;
    }

    private static List<DemoWeekReport> ReadWeekReports(JsonElement array)
    {
        var reports = new List<DemoWeekReport>();
        foreach (var item in array.EnumerateArray())
        {
            var ledgers = ReadArray<DemoSettlementWeekLedger>(item, "Settlements");
            var events = ReadArray<DemoSettlementEvent>(item, "Events");
            var migrations = ReadArray<DemoMigrationWeekLedger>(item, "Migrations");
            reports.Add(new DemoWeekReport(
                item.GetProperty("Week").GetInt32(),
                item.GetProperty("WorldTime").Deserialize<TimeSpan>(),
                Array.AsReadOnly(ledgers.ToArray()),
                Array.AsReadOnly(events.ToArray()),
                Array.AsReadOnly(migrations.ToArray()))
            {
                EntityIdNextOpening = item.GetProperty("EntityIdNextOpening").GetInt64(),
                EntityIdNextClosing = item.GetProperty("EntityIdNextClosing").GetInt64(),
                RngCounters = Array.AsReadOnly(ReadArray<DemoRngCounter>(item, "RngCounters").ToArray()),
                Sources = Array.AsReadOnly(ReadArray<DemoSourceWeekLedger>(item, "Sources").ToArray()),
                // 第 07-1 章 b 節：代表人物就任與卸任。
                Appointments = Array.AsReadOnly(ReadArray<DemoRepresentative>(item, "Appointments").ToArray()),
                RepresentativeExits = Array.AsReadOnly(ReadArray<DemoRepresentativeExit>(item, "RepresentativeExits").ToArray())
            });
        }

        return reports;
    }

    private static List<T> ReadArray<T>(JsonElement parent, string name) where T : class
    {
        var items = parent.GetProperty(name).Deserialize<List<T>>()
            ?? throw new InvalidDataException($"TEMP 存檔缺少 {name}。");
        if (items.Any(i => i is null))
            Reject($"{name} 含有空白項目");
        return items;
    }

    private static Dictionary<int, long> ReadBalances(JsonElement state, string name)
        => state.GetProperty(name).Deserialize<Dictionary<int, long>>()
            ?? throw new InvalidDataException($"TEMP 存檔缺少 {name}。");

    /// <summary>
    /// C04：本週配號區間 [Opening, Closing) 必須接續上週、且恰好被本週新實體填滿：
    /// 每個新聚落 2 號（聚落＋資源點）、每支出發隊伍 1 號、每位新任代表人物 1 號。
    /// </summary>
    private static long CheckEntityIdRange(DemoWeekReport report, DemoWorldSites sites, long expectedOpening)
    {
        var opening = report.EntityIdNextOpening;
        var closing = report.EntityIdNextClosing;
        if (opening != expectedOpening || closing < opening)
            Reject($"第 {report.Week} 週實體 ID 配號區間與上週不銜接");
        var founded = sites.Settlements.Where(s => s.FoundedWeek == report.Week).ToList();
        var newIds = founded.SelectMany(s => sites.ResourcePointsOf(s.Id).Select(p => (long)p.Id).Prepend(s.Id))
            .Concat(report.Migrations.Where(m => m.Departed).Select(m => (long)m.BatchId))
            .Concat(report.Appointments.Select(a => a.Id)).ToList();
        if (newIds.Any(id => id < opening || id >= closing) || newIds.Count != newIds.Distinct().Count()
            || newIds.Count != closing - opening)
            Reject($"第 {report.Week} 週新實體 ID 沒有恰好填滿配號區間");
        return closing;
    }

    /// <summary>
    /// C05（44J FAIL_REPLAY）：每份週報恰十筆計數器、順序同 <see cref="RngStreams.All"/>、提交後 ≥ 提交前、
    /// 提交前＝上一週提交後。
    /// </summary>
    private static void CheckRngCounters(DemoWeekReport report, Dictionary<string, ulong> counters)
    {
        var supplied = report.RngCounters;
        if (supplied.Count != RngStreams.All.Count
            || !supplied.Select(c => c.StreamId).SequenceEqual(RngStreams.All))
            Reject($"第 {report.Week} 週亂數流計數器缺漏或順序錯誤");
        foreach (var c in supplied)
        {
            if (c.Before != counters[c.StreamId] || c.After < c.Before)
                Reject($"第 {report.Week} 週亂數流 {c.StreamId} 計數器與上週不銜接");
            counters[c.StreamId] = c.After;
        }
    }

    /// <summary>開局聚落必須等於種子產生的結果；之後的新聚落依序套用建立（ID 遞增、空格、非水域、有水源）。</summary>
    private static DemoWorldSites RebuildSites(
        DemoHexWorld map, DemoWorldSites initial, IReadOnlyList<DemoSettlement> settlements, int weekCount)
    {
        var count = initial.Settlements.Count;
        // 第 07 章 c 節：成為遺跡的週次另外套用。
        if (settlements.Count < count
            || !settlements.Take(count).Select(s => s with { RuinedWeek = 0 }).SequenceEqual(initial.Settlements))
            Reject("開局聚落與世界種子產生的結果不同");

        var sites = initial;
        var lastWeek = 1;
        foreach (var founded in settlements.Skip(count).Select(s => s with { RuinedWeek = 0 }))
        {
            var from = sites.Settlements.FirstOrDefault(s => s.Id == founded.FoundedFromSettlementId);
            if (!founded.IsFounded || founded.FoundedWeek < lastWeek || founded.FoundedWeek > weekCount
                || string.IsNullOrWhiteSpace(founded.Name) || founded.FoundedByBatchId < 1
                || from is null || from.FoundedWeek >= founded.FoundedWeek
                || map.GetCell(founded.Column, founded.Row).Terrain == DemoTerrain.Water)
                Reject($"新聚落 #{founded.Id} 的建立紀錄不合法");
            // 第 12-2i 章：在遺跡上重建——同一格原本的聚落必須在這之前已成為遺跡（先套用那一筆遺跡）。
            if (sites.SettlementAt(founded.Column, founded.Row) is { } earlier)
            {
                var ruinedWeek = settlements.First(s => s.Id == earlier.Id).RuinedWeek;
                if (ruinedWeek <= earlier.FoundedWeek || ruinedWeek >= founded.FoundedWeek)
                    Reject($"新聚落 #{founded.Id} 建在還有人住的聚落上");
                if (!earlier.IsRuin)
                    sites = sites.WithRuin(earlier.Id, ruinedWeek);
            }
            // 資源點緊接聚落之後配號（DemoWeeklySettlement）；檢查 ID 大於既有全部、空格（或遺跡）、非水域。
            sites = sites.WithFoundedSettlement(founded, checked(founded.Id + 1), map);
            lastWeek = founded.FoundedWeek;
        }

        if (sites.Settlements.Select(s => s.FoundedByBatchId).Where(id => id > 0).Distinct().Count()
            != sites.Settlements.Count - count)
            Reject("同一支開拓隊建立了多個聚落");
        foreach (var ruin in settlements.Where(s => s.IsRuin))
        {
            if (ruin.RuinedWeek > weekCount || ruin.RuinedWeek <= ruin.FoundedWeek)
                Reject($"聚落 #{ruin.Id} 的遺跡週次不合法");
            if (!sites.Settlements.First(s => s.Id == ruin.Id).IsRuin) // 第 12-2i 章：重建前已套用的遺跡不再套用
                sites = sites.WithRuin(ruin.Id, ruin.RuinedWeek);
        }
        return sites;
    }

    private static void CheckEvents(DemoWeekReport report, DemoWorldSites sites)
    {
        foreach (var e in report.Events)
        {
            var settlement = sites.Settlements.FirstOrDefault(s => s.Id == e.SettlementId);
            if (e.Week != report.Week || e.WorldTime != report.WorldTime || settlement is null
                || settlement.FoundedWeek > report.Week || e.SettlementName != settlement.Name
                || !Enum.IsDefined(e.Kind) || e.Count < 0 || e.MigrationBatchId < 0
                || string.IsNullOrWhiteSpace(e.Cause))
                Reject($"第 {report.Week} 週有不合法的聚落事件");

            if (e.Kind == DemoSettlementEventKind.SettlementFounded
                && (settlement.FoundedWeek != report.Week || settlement.FoundedByBatchId != e.MigrationBatchId))
                Reject($"第 {report.Week} 週建立聚落事件與聚落紀錄不符");
            if (e.Kind == DemoSettlementEventKind.SettlementRuined && settlement.RuinedWeek != report.Week)
                Reject($"第 {report.Week} 週成為遺跡事件與聚落紀錄不符");
        }

        foreach (var ruin in sites.Settlements.Where(s => s.RuinedWeek == report.Week))
        {
            if (report.Events.Count(e => e.Kind == DemoSettlementEventKind.SettlementRuined && e.SettlementId == ruin.Id) != 1)
                Reject($"遺跡 {ruin.Name} 沒有對應的成為遺跡事件");
        }

        foreach (var founded in sites.Settlements.Where(s => s.FoundedWeek == report.Week))
        {
            var arrival = report.Migrations.SingleOrDefault(m => m.BatchId == founded.FoundedByBatchId);
            if (arrival is null || !arrival.Founding || !arrival.Arrived || arrival.ToSettlementId != founded.Id
                || arrival.FromSettlementId != founded.FoundedFromSettlementId
                || arrival.CellAfter != new DemoCellRef(founded.Column, founded.Row))
                Reject($"新聚落 {founded.Name} 沒有對應的開拓隊抵達紀錄");
        }
    }

    private static void CheckBatchesInTransit(
        IReadOnlyList<DemoMigrationBatch> batches, SortedDictionary<int, DemoMigrationWeekLedger> transit,
        Dictionary<int, int> departedWeek, DemoWorldSites sites, DemoHexWorld map, int weekCount)
    {
        if (!batches.Select(b => b.Id).SequenceEqual(transit.Keys))
            Reject("途中隊伍與最後一週隊伍帳不一致");

        foreach (var batch in batches)
        {
            var ledger = transit[batch.Id];
            var path = batch.Path;
            var from = sites.Settlements.Single(s => s.Id == batch.FromSettlementId);
            if (path.IsDefault || path.Length < 2 || path.Any(c => !map.Contains(c.Column, c.Row))
                || path.Zip(path.Skip(1)).Any(p => !DemoSeaLanes.Passable(map, p.First, p.Second)) // 第 06 章 a 節：每步都要有陸路路線段；第 08-44 章：或渡海
                || path[0] != new DemoCellRef(from.Column, from.Row))
                Reject($"途中隊伍 #{batch.Id} 的路線不合法");

            var destination = path[path.Length - 1];
            var to = sites.Settlements.FirstOrDefault(s => s.Id == batch.ToSettlementId);
            var destinationOk = batch.Founding
                ? batch.ToSettlementId == 0 && batch.NewsWeek == 0
                    && batch.ToName == $"新聚落預定地{destination}"
                    && sites.SettlementAt(destination.Column, destination.Row) is null or { IsRuin: true } // 第 12-2i 章：前往遺跡重建
                : to is not null && to.Name == batch.ToName && destination == new DemoCellRef(to.Column, to.Row)
                    && batch.NewsWeek >= 1 && batch.NewsWeek < batch.DepartedWeek;
            if (!destinationOk || batch.FromName != from.Name
                || batch.DepartedWeek != departedWeek[batch.Id]
                || batch.StepIndex != weekCount - batch.DepartedWeek || batch.StepIndex >= path.Length - 1
                || path[batch.StepIndex] != ledger.CellAfter
                || batch.People != ledger.PopulationClosing || batch.Food != ledger.FoodClosing
                || batch.HungerDebt != ledger.HungerDebtClosing || batch.Founding != ledger.Founding
                || batch.FromSettlementId != ledger.FromSettlementId || batch.ToSettlementId != ledger.ToSettlementId)
                Reject($"途中隊伍 #{batch.Id} 與帳目不一致");
        }
    }

    [DoesNotReturn]
    /// <summary>
    /// 第 14-1 章第 7 項：讀人物登記表並檢查（編號唯一、週次合理、聚落存在、「在任」的恰好是目前的代表人物）。
    /// 沒有這一欄的存檔：只登記目前在任的人。
    /// </summary>
    internal static ImmutableSortedDictionary<long, DemoPersonRecord> ReadPeople(JsonElement state,
        IReadOnlyList<DemoRepresentative> inOffice, DemoWorldSites sites, int weekCount)
    {
        if (!state.TryGetProperty("People", out var element) || element.ValueKind != JsonValueKind.Array)
            return DemoPersonRegister.FromInOffice(inOffice);
        var records = element.Deserialize<DemoPersonRecord[]>() ?? Array.Empty<DemoPersonRecord>();
        var settlementIds = sites.Settlements.Select(s => s.Id).ToHashSet();
        if (records.Any(p => p is null || p.Id < 1 || string.IsNullOrWhiteSpace(p.Name) || p.ExitReason is null
                || !Enum.IsDefined(p.Role) || !Enum.IsDefined(p.Sex) || !settlementIds.Contains(p.SettlementId)
                || p.AppointedWeek < 0 || p.AppointedWeek > weekCount || p.ExitWeek < 0 || p.ExitWeek > weekCount
                || (p.ExitWeek > 0 && p.ExitWeek < p.AppointedWeek))
            || records.Select(p => p.Id).Distinct().Count() != records.Length)
            Reject("人物登記表不合法");
        var register = records.ToImmutableSortedDictionary(p => p.Id, p => p);
        var current = inOffice.Select(r => r.Id).ToHashSet();
        if (register.Values.Count(p => p.InOffice) != current.Count || register.Values.Any(p => p.InOffice && !current.Contains(p.Id)))
            Reject("人物登記表與在任的代表人物不一致");
        return register;
    }

    /// <summary>
    /// 第 14-1 章第 1 項：讀法則切換紀錄並檢查（週次遞增、不超過已提交週數、最後一筆＝目前的法則）。
    /// 加入這一欄之前的存檔沒有紀錄：法則不是全開時，當成「現在才切換」（那種存檔本來就無法重播驗證）。
    /// </summary>
    internal static ImmutableList<DemoLawChange> ReadLawChanges(JsonElement state, DemoWorldLaws current, int weekCount)
    {
        if (!state.TryGetProperty("LawChanges", out var element) || element.ValueKind != JsonValueKind.Array)
            return current.IsDefault ? ImmutableList<DemoLawChange>.Empty : ImmutableList.Create(new DemoLawChange(weekCount, current));
        var changes = (element.Deserialize<DemoLawChange[]>() ?? Array.Empty<DemoLawChange>()).ToImmutableList();
        var previous = -1;
        var laws = DemoWorldLaws.Default;
        foreach (var c in changes)
        {
            if (c is null || c.Laws is null || c.AfterWeek <= previous || c.AfterWeek > weekCount || c.Laws == laws)
                Reject("世界法則的切換紀錄不合法");
            previous = c!.AfterWeek;
            laws = c.Laws!;
        }
        if (laws != current)
            Reject("世界法則的切換紀錄與目前的法則不一致");
        return changes;
    }

    /// <summary>
    /// 第 08-6c 章：讀指定時代的紀錄並檢查（週次遞增、不超過已提交週數、每一筆都真的改變了設定、時代存在）。
    /// 沒有這一欄＝從沒指定過。
    /// </summary>
    internal static ImmutableList<DemoAgeChange> ReadAgeChanges(JsonElement state, int weekCount)
    {
        if (!state.TryGetProperty("AgeChanges", out var element) || element.ValueKind != JsonValueKind.Array)
            return ImmutableList<DemoAgeChange>.Empty;
        var changes = (element.Deserialize<DemoAgeChange[]>() ?? Array.Empty<DemoAgeChange>()).ToImmutableList();
        var previous = -1;
        DemoAge? setting = null;
        foreach (var c in changes)
        {
            if (c is null || c.AfterWeek <= previous || c.AfterWeek > weekCount || c.Age == setting
                || (c.Age is { } age && !Enum.IsDefined(age)))
                Reject("世界時代的指定紀錄不合法");
            previous = c!.AfterWeek;
            setting = c.Age;
        }
        return changes;
    }

    private static void Reject(string reason)
        => throw new InvalidDataException($"TEMP 存檔驗證失敗：{reason}，已拒絕載入。");

    /// <summary>
    /// 第 08-14 章第 3 節：遊戲中的歷史壓縮——安裝與讀檔相同的分層狀態（近期週報＋之前的年帳與聚落事件），
    /// 所以放在讀檔安裝這一側（週報清單只在提交與安裝處指派）。
    /// </summary>
    private void CompactIfDue()
    {
        if (!CompactHistory)
            return;
        var start = SaveWindowStart();
        var drop = start - FirstRetainedWeek;
        if (drop < TempCompactEveryWeeks)
            return;
        var years = YearSummaries().Take(YearsBeforeWeek(start)).ToImmutableList();
        var earlier = SettlementEvents().Where(e => e.Week < start).ToImmutableList();
        _frozenYears = years;
        _earlierEvents = earlier;
        _weeks = _weeks.RemoveRange(0, drop);
        _weekBase = start - 1;
    }

}
