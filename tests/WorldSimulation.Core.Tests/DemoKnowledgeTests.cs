using WorldSimulation.Core.World;
using WorldSimulation.Core.World.Demo;
using Xunit;

namespace WorldSimulation.Core.Tests;

/// <summary>第 08-6 章 a 節、第 08-7a 章 A1：知識樹（正式設定 10B～10N、10R）與時代（希望時代→開拓時代）。</summary>
public sealed class DemoKnowledgeTests
{
    /// <summary>希望時代世界跑到第一個聚落學會開局知識以外技術的那一週（最多 60 年，種子依序找）。</summary>
    private static DemoObserverWorld UntilPioneer()
    {
        foreach (var seed in new ulong[] { 1, 2, 3 })
        {
            var world = new DemoObserverWorld(DemoScenario.Sample(seed), DemoWeeklyTempConfig.LivingForagingSample);
            for (var day = 0; day < 60 * 365 && world.Era == DemoEra.Hope; day++)
                world.AdvanceOneDay();
            if (world.Era == DemoEra.Pioneer)
                return world;
        }
        throw new InvalidOperationException("三個種子 60 年內都沒有聚落學會新技術。");
    }

    [Fact]
    public void FirstLearnedTechnology_StartsThePioneerEra_WithHistory()
    {
        var world = UntilPioneer();
        var events = world.SettlementEvents();
        var era = Assert.Single(events, e => e.Kind == DemoSettlementEventKind.EraBegan);
        var learned = events.Single(e => e.EventId == era.CauseEventId);
        Assert.Equal(DemoSettlementEventKind.KnowledgeLearned, learned.Kind);
        var technology = (DemoTechnology)learned.Count;
        Assert.False(DemoKnowledge.IsOpening(technology));
        Assert.Equal(1, technology.Node.Tier);
        Assert.True(world.Knowledge.Knows(learned.SettlementId, technology));
        Assert.Equal(era.Week, world.Knowledge.EraWeek);
        Assert.Equal("TEMP_EV_ERA_BEGAN", world.EventHistory.Find(era.EventId)!.EventTypeId);
        Assert.Contains(DemoAges.Name(world.Age), DemoWorldOverview.Of(world, 365).Lines()[0], StringComparison.Ordinal); // 第 08-97 章：只寫世界時代
        Assert.Contains(DemoSettlementHistory.Lines(world, learned.SettlementId), l => l.Contains($"學會{technology.Node.Name}", StringComparison.Ordinal));
        Assert.Contains(world.QueryCell(world.Sites.Settlements.Single(s => s.Id == learned.SettlementId).Column,
            world.Sites.Settlements.Single(s => s.Id == learned.SettlementId).Row).Lines, l => l.StartsWith($"知識：{technology.Node.Name}（第", StringComparison.Ordinal));

        for (var day = 0; day < 7; day++)
            world.AdvanceOneDay();
        Assert.Empty(world.BuildCausalIndex().Problems);

        // 存讀檔後知識樹與時代相同，續跑一致。
        var loaded = DemoObserverWorld.ImportTempSave(world.ExportTempSave());
        Assert.Equal(world.Knowledge, loaded.Knowledge);
        for (var day = 0; day < 60; day++)
        {
            world.AdvanceOneDay();
            loaded.AdvanceOneDay();
        }
        Assert.Equal(world.ExportTempSave(), loaded.ExportTempSave());
    }

    [Fact]
    public void FarmingVillagesClearGrassland_IntoFarmlandThatFeedsThem()
    {
        // 第 08-6 章 c 節：學會農耕的聚落開墾相鄰草原（每週＋2%），完成後成為農田來源、採收記為農糧。
        // 第 08-9 章 A2：開拓時代可能由其他技術開啟（例：祖靈祭祀得到實踐加速），先等第一個聚落學會基礎作物栽培。
        var world = UntilPioneer();
        for (var day = 0; day < 30 * 365 && !world.Knowledge.Records.Any(r => r.Learned && r.Technology == DemoTechnology.CropCultivation); day++)
            world.AdvanceOneDay();
        // 第一個學會的聚落不一定有相鄰草原可開墾（第 08-12 章診斷：#1 沒有草原、後來學會的聚落照常開墾），等到任一塊農田完成。
        for (var day = 0; day < 20 * 365 && !world.SettlementEvents().Any(e => e.Kind == DemoSettlementEventKind.FarmlandCleared); day++)
            world.AdvanceOneDay();
        var cleared = world.SettlementEvents().Where(e => e.Kind == DemoSettlementEventKind.FarmlandCleared).ToList();
        string Diagnose()
        {
            // 每塊開墾地的進度與相鄰聚落（人口、成年人、會不會作物栽培）。
            var parts = world.Land.Parcels.Select(p =>
            {
                var origin = world.Map.GetCell(p.Column, p.Row);
                var near = DemoRouteNetwork.Directions.Select(d => world.Map.AtAxial(origin.AxialQ + d.Dq, origin.AxialR + d.Dr))
                    .Where(c => c is not null).Select(c => world.Sites.SettlementAt(c!.Column, c.Row)).Where(x => x is not null)
                    .Select(x => $"{x!.Name}#{x.Id}{(x.IsRuin ? "遺跡" : "")} 人口{world.SettlementPopulation(x.Id)} 成年{world.PopulationStats(x.Id)?.Adults ?? 0}"
                        + $"{(world.Knowledge.Knows(x.Id, DemoTechnology.CropCultivation) ? " 會農" : "")}");
                return $"({p.Column},{p.Row}) {p.State} {p.DevelopmentPercent}%：{string.Join("、", near)}";
            });
            var learners = world.Knowledge.Records.Where(r => r.Learned && r.Technology == DemoTechnology.CropCultivation)
                .Select(r => $"#{r.SettlementId}@第{r.LearnedWeek}週");
            return $"第 {world.LatestWeek?.Week} 週；會農：{string.Join("、", learners)}；開墾地：{string.Join("｜", parts)}";
        }
        Assert.True(cleared.Count > 0, $"學會作物栽培後 20 年內沒有開墾完成的農田；{Diagnose()}");
        var cell = DemoLandClearing.CellOf(world.Map, cleared[0].Count);
        Assert.Equal(DemoLandDevelopment.Farmland, world.Land.StateOf(cell));
        Assert.Equal(DemoTerrain.Grassland, world.Map.GetCell(cell.Column, cell.Row).Terrain);
        Assert.True(world.Knowledge.Knows(cleared[0].SettlementId, DemoTechnology.CropCultivation));
        if (world.SettlementPopulation(cleared[0].SettlementId) > 0) // 學會作物栽培後補任農師
            Assert.Contains(world.RepresentativesOf(cleared[0].SettlementId), r => r.Role == DemoRepresentativeRole.Farmer);
        Assert.Contains(DemoSettlementHistory.Lines(world, cleared[0].SettlementId), l => l.Contains("開墾一塊農田", StringComparison.Ordinal));
        Assert.Contains(world.QueryCell(cell.Column, cell.Row).Lines, l => l.StartsWith("土地開發：農田", StringComparison.Ordinal));

        for (var day = 0; day < 14; day++)
            world.AdvanceOneDay();
        var source = Assert.Single(world.LatestWeek!.Sources, x => x.Column == cell.Column && x.Row == cell.Row);
        Assert.Equal(DemoCatchmentSourceKind.Farmland, source.Kind);
        Assert.All(world.LatestWeek!.Settlements, l => Assert.True(l.NoMagicFood));
        // 第 08-7c 章：開拓時代提早、人口較少時，自然來源夠吃的週不一定動用農田；五年內至少有一週採收到農糧
        // （第 08-18l 章：怪物襲擊減少後人口較多、自然來源較常夠吃，原本兩年）。
        var firstWeek = world.LatestWeek!.Week;
        for (var day = 0; day < 5 * 365 && !world.WeekReports().Any(w => w.Week >= firstWeek && w.Settlements.Sum(l => l.FoodFromFarming) > 0); day++)
            world.AdvanceOneDay();
        Assert.Contains(world.WeekReports(), w => w.Week >= firstWeek && w.Settlements.Sum(l => l.FoodFromFarming) > 0);
        Assert.Empty(world.BuildCausalIndex().Problems);

        // 存讀檔後土地相同，續跑一致；竄改農田（沒有開墾事件）會被拒讀。
        var save = world.ExportTempSave();
        var loaded = DemoObserverWorld.ImportTempSave(save);
        Assert.Equal(world.Land.Parcels, loaded.Land.Parcels);
        for (var day = 0; day < 30; day++)
        {
            world.AdvanceOneDay();
            loaded.AdvanceOneDay();
        }
        Assert.Equal(world.ExportTempSave(), loaded.ExportTempSave());
        var doc = System.Text.Json.Nodes.JsonNode.Parse(save)!;
        var parcels = doc["State"]!["Land"]!.AsArray();
        var farm = parcels.First(p => (int)p!["State"]! == (int)DemoLandDevelopment.Farmland)!;
        farm["State"] = (int)DemoLandDevelopment.Clearing;
        farm["DevelopmentPercent"] = 50;
        doc["Manifest"]!["StateChecksum"] = DemoSaveHeader.Checksum(System.Text.Encoding.UTF8.GetBytes(doc["State"]!.ToJsonString()));
        Assert.Throws<InvalidDataException>(() => DemoObserverWorld.ImportTempSave(doc.ToJsonString()));
    }

    [Fact]
    public void WoodworkingBringsACarpenter_WhoCountsAsALumberCamp()
    {
        // 第 08-6 章 d 節：可及森林的聚落研究木工，學會後補任木匠；第 08-11 章木匠＝木工坊（營地級設施之一）。
        DemoObserverWorld? world = null;
        DemoSettlementEvent? learned = null;
        foreach (var seed in new ulong[] { 1, 2, 3 })
        {
            world = new DemoObserverWorld(DemoScenario.Sample(seed), DemoWeeklyTempConfig.LivingForagingSample);
            for (var day = 0; day < 80 * 365 && !world.Knowledge.Records.Any(r => r.Technology == DemoTechnology.BasicCarpentry && r.Learned); day++)
                world.AdvanceOneDay();
            learned = world.LatestWeek?.Events.FirstOrDefault(e => e.Kind == DemoSettlementEventKind.KnowledgeLearned
                && (DemoTechnology)e.Count == DemoTechnology.BasicCarpentry);
            if (learned is not null) break;
        }
        Assert.NotNull(learned);
        var place = world!.Sites.Settlements.Single(s => s.Id == learned!.SettlementId);
        Assert.True(DemoKnowledge.NearForest(world.Map, place));
        for (var day = 0; day < 7; day++)
            world.AdvanceOneDay();
        var carpenter = world.RepresentativesOf(place.Id).Any(r => r.Role == DemoRepresentativeRole.Carpenter);
        var population = world.SettlementPopulation(place.Id);
        Assert.True(carpenter || population == 0, "學會木工的聚落應補任木匠");
        if (world.ChronicleOf(place.Id).Tier >= DemoSettlementTier.Village)
            Assert.Contains(DemoSettlementHistory.Lines(world, place.Id), l => l.Contains("發展為村莊", StringComparison.Ordinal));
        Assert.Empty(world.BuildCausalIndex().Problems);
        var loaded = DemoObserverWorld.ImportTempSave(world.ExportTempSave());
        Assert.Equal(world.ChronicleOf(place.Id), loaded.ChronicleOf(place.Id));
    }

    [Fact]
    public void TiersNeedPeopleAndTwoFacilitiesOfTheCurrentTier_LikeAgeOfEmpiresAges()
    {
        // 第 08-11 章：營地→村莊要人口 10＋營地級設施兩種（木工坊、磨坊、獵屋、祭壇任兩種）；每週最多升降一級。
        static Func<DemoTierFacility, bool> Has(params string[] names) => f => names.Contains(f.Name);
        var camp = DemoSettlementTier.Camp;
        Assert.Equal(camp, DemoSettlementHistory.TierFor(50, Has("木工坊"), camp));
        Assert.Equal(camp, DemoSettlementHistory.TierFor(9, Has("木工坊", "磨坊"), camp));
        Assert.Equal(DemoSettlementTier.Village, DemoSettlementHistory.TierFor(10, Has("木工坊", "磨坊"), camp));
        Assert.Equal(DemoSettlementTier.Village, DemoSettlementHistory.TierFor(500, Has("木工坊", "磨坊"), camp)); // 一次只升一級
        // 村莊→城鎮：人口 60＋村莊級設施兩種；保留下限 8；失去撐起村莊的設施就降級。
        Assert.Equal(DemoSettlementTier.Town, DemoSettlementHistory.TierFor(60, Has("木工坊", "磨坊", "市集", "陶窯"), DemoSettlementTier.Village));
        Assert.Equal(DemoSettlementTier.Village, DemoSettlementHistory.TierFor(59, Has("木工坊", "磨坊", "市集", "陶窯"), DemoSettlementTier.Village));
        Assert.Equal(DemoSettlementTier.Village, DemoSettlementHistory.TierFor(8, Has("木工坊", "獵屋"), DemoSettlementTier.Village));
        Assert.Equal(camp, DemoSettlementHistory.TierFor(7, Has("木工坊", "獵屋"), DemoSettlementTier.Village));
        Assert.Equal(camp, DemoSettlementHistory.TierFor(50, Has("木工坊"), DemoSettlementTier.Village));
        // 首都另需王權。
        var all = Has(DemoSettlementHistory.FacilitiesOf(DemoSettlementTier.City).Select(f => f.Name)
            .Concat(DemoSettlementHistory.FacilitiesOf(DemoSettlementTier.Town).Select(f => f.Name)).ToArray());
        Assert.Equal(DemoSettlementTier.City, DemoSettlementHistory.TierFor(5000, all, DemoSettlementTier.City, _ => false));
        // 第 08-24 章：城市升首都要人口 300＋王權＋城市級設施（城堡、大神殿、圖書館、醫院）任兩種；首都保留下限 255。
        static bool King(string tech) => tech == DemoSettlementHistory.CapitalTechId;
        var town = DemoSettlementHistory.FacilitiesOf(DemoSettlementTier.Town).Select(f => f.Name).ToArray();
        var twoCity = Has(town.Concat(new[] { "城堡", "圖書館" }).ToArray());
        Assert.Equal(DemoSettlementTier.Capital, DemoSettlementHistory.TierFor(300, twoCity, DemoSettlementTier.City, King));
        Assert.Equal(DemoSettlementTier.City, DemoSettlementHistory.TierFor(299, twoCity, DemoSettlementTier.City, King));
        Assert.Equal(DemoSettlementTier.City, DemoSettlementHistory.TierFor(5000, Has(town.Concat(new[] { "城堡" }).ToArray()), DemoSettlementTier.City, King));
        Assert.Equal(DemoSettlementTier.Capital, DemoSettlementHistory.TierFor(255, twoCity, DemoSettlementTier.Capital, King));
        Assert.Equal(DemoSettlementTier.City, DemoSettlementHistory.TierFor(254, twoCity, DemoSettlementTier.Capital, King));
        Assert.Equal(DemoSettlementTier.City, DemoSettlementHistory.TierFor(5000, Has(town.Concat(new[] { "醫院" }).ToArray()), DemoSettlementTier.Capital, King));
        Assert.All(DemoSettlementHistory.FacilitiesOf(DemoSettlementTier.City), f => Assert.Equal(4, DemoTechCatalog.Get(f.TechId!).Tier));
        Assert.Equal(new[] { "營地", "村莊", "城鎮", "城市", "首都" }, Enum.GetValues<DemoSettlementTier>().Select(DemoSettlementHistory.TierName));
        // 等級閘門：第 3 階技術要城鎮。
        Assert.False(DemoKnowledge.TierAllows(DemoTechCatalog.Get("TECH_SOIL_MANAGEMENT"), DemoSettlementTier.Village));
        Assert.True(DemoKnowledge.TierAllows(DemoTechCatalog.Get("TECH_SOIL_MANAGEMENT"), DemoSettlementTier.Town));
    }

    [Fact]
    public void ToolLadderRaisesYieldFromTheWeekAfterEachStep()
    {
        // 08-7b 工具階梯：石器改良＋10% → 基礎鍛造再＋15%（合計＋25%）；習得後下一週起生效。
        var stone = DemoTechnology.Of("TECH_IMPROVED_STONE_TOOLS");
        var state = DemoKnowledgeState.Initial with
        {
            Records = System.Collections.Immutable.ImmutableList.Create(
                new DemoKnowledgeRecord(1, stone, DemoKnowledge.ThresholdOf(stone), 10),
                new DemoKnowledgeRecord(1, DemoTechnology.BasicForging, DemoKnowledge.ThresholdOf(DemoTechnology.BasicForging), 20)),
            Era = DemoEra.Pioneer, EraWeek = 5
        };
        Assert.Equal(0, DemoKnowledge.ToolYieldPercent(state, 1, 10));
        Assert.Equal(10, DemoKnowledge.ToolYieldPercent(state, 1, 11));
        Assert.Equal(25, DemoKnowledge.ToolYieldPercent(state, 1, 21));
        Assert.Equal(0, DemoKnowledge.ToolYieldPercent(state, 2, 21));
        Assert.Equal(DemoRepresentativeRole.Smith, Enum.GetValues<DemoRepresentativeRole>().Single(r => DemoRepresentative.TechnologyOf(r) == DemoTechnology.BasicForging));
        Assert.True(DemoKnowledge.ThresholdOf(DemoTechnology.BasicForging) > DemoKnowledge.ThresholdOf(DemoTechnology.BasicCarpentry));

        var config = DemoWeeklyTempConfig.LivingForagingSample;
        var ledger = new DemoSettlementWeekLedger(1, 1, "測試", 0, 0, 0, 0, 0, 0, 0, 0, 0, 5, 0, 0, 5);
        Assert.Equal(config.YieldPerWorkerPerWeek, ledger.YieldPerWorker(config));
        Assert.Equal(config.YieldPerWorkerPerWeek * 125 / 100, (ledger with { ToolYieldPercent = 25 }).YieldPerWorker(config));
    }

    [Fact]
    public void ResearchGrowsWithAdults_AndIsCappedAtTheThreshold()
    {
        var world = new DemoObserverWorld(DemoScenario.Sample(1), DemoWeeklyTempConfig.LivingForagingSample);
        for (var day = 0; day < 365; day++)
            world.AdvanceOneDay();
        Assert.Equal(DemoEra.Hope, world.Era);
        Assert.All(world.Knowledge.Records, r => Assert.InRange(r.Progress, 0, DemoKnowledge.ThresholdOf(r.Technology)));
        // 一年後每個有人的聚落都有研究進度，人多的聚落進度較多（每週＋成年人數）。
        var inhabited = world.Sites.Settlements.Where(s => world.SettlementPopulation(s.Id) > 0).ToList();
        Assert.All(inhabited, s => Assert.True(world.Knowledge.Of(s.Id, DemoTechnology.CropCultivation)?.Progress > 0));
        // 非人類繁衍世界沒有知識樹。
        var plain = new DemoObserverWorld(DemoScenario.Sample(1));
        for (var day = 0; day < 70; day++)
            plain.AdvanceOneDay();
        Assert.Empty(plain.Knowledge.Records);
    }
    [Fact]
    public void HopeEraDebtStaysBelowTheLethalThreshold()
    {
        // 第 08-6 章 b 節：希望時代飢餓債不超過致死門檻－1，進入開拓時代時不會一次餓死。
        var world = new DemoObserverWorld(WorldRecipe.ForSeeds(1, null, DemoMapSize.Medium), DemoWeeklyTempConfig.LivingForagingSample);
        var limit = DemoWeeklyTempConfig.LivingForagingSample.HungerDebtPerStarvationDeath;
        for (var day = 0; day < 10 * 365; day++)
        {
            world.AdvanceOneDay();
            if (world.Era != DemoEra.Hope) break;
            if (day % 7 == 6)
                Assert.All(world.Sites.Settlements, s => Assert.True(world.SettlementHungerDebt(s.Id) < limit));
        }
    }

    /// <summary>第 08-10a 章 V4：希望時代是序章——預設種子 25 年內進入開拓時代（V0 量到原門檻要 36～53 年）。</summary>
    [Fact]
    public void HopeEraIsAPrologue_EndingWithinTwentyFiveYears()
    {
        foreach (var seed in new ulong[] { 1, 2, 3 })
        {
            var world = new DemoObserverWorld(DemoScenario.Sample(seed), DemoWeeklyTempConfig.LivingForagingSample);
            for (var day = 0; day < 25 * TestCalendar.DaysPerYear && world.Era == DemoEra.Hope; day++)
                world.AdvanceOneDay();
            Assert.True(world.Era == DemoEra.Pioneer, $"種子 {seed} 25 年內沒有進入開拓時代");
        }
        Assert.Equal(80 * DemoKnowledge.TempResearchScale, DemoKnowledge.ThresholdOf(DemoTechnology.CropCultivation));
    }

    /// <summary>第 08-10a 章 V4：鄰近傳播的距離是格距離（第 08-18a 章：切比雪夫距離）。</summary>
    [Fact]
    public void DistanceIsTheHexDistanceBetweenSettlementCells()
    {
        var map = DemoHexWorld.Generate(1);
        var a = new DemoSettlement(1, "甲", 2, 2);
        Assert.Equal(0, DemoKnowledge.Distance(map, a, a));
        Assert.Equal(1, DemoKnowledge.Distance(map, a, new DemoSettlement(2, "乙", 3, 2)));
        Assert.Equal(3, DemoKnowledge.Distance(map, a, new DemoSettlement(3, "丙", 5, 2)));
        Assert.Equal(2, DemoKnowledge.Distance(map, a, new DemoSettlement(4, "丁", 2, 4)));
    }
}
