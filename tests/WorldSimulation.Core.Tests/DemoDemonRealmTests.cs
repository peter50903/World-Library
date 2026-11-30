using WorldSimulation.Core.Rng;
using WorldSimulation.Core.World;
using WorldSimulation.Core.World.Demo;
using Xunit;

namespace WorldSimulation.Core.Tests;

/// <summary>第 08-96 章：魔王國的興起、佔領與覆滅（由事件推得）。</summary>
public sealed class DemoDemonRealmTests
{
    [Fact]
    public void DemonRealmRisesOncePerMonsterAgeOccupiesAndFallsWhenTheThroneIsClearedOrTheAgeEnds()
    {
        var world = new DemoObserverWorld(DemoScenario.Sample(3), DemoWeeklyTempConfig.LivingForagingSample);
        var home = world.Sites.Settlements.First(s => !s.IsRuin);
        var land = world.Map.Cells.Where(c => c.Terrain != DemoTerrain.Water && world.Sites.SettlementAt(c.Column, c.Row) is null)
            .OrderBy(c => DemoHexWorld.Distance(new DemoCellRef(c.Column, c.Row), new DemoCellRef(home.Column, home.Row))).ThenBy(c => c.Row).ThenBy(c => c.Column)
            .Take(2).ToList();
        DemoMonsterNest Nest(DemoHexCell at, int layers, int monsters, int appeared)
        {
            var dungeon = new DemoDungeon(new DemoCellRef(at.Column, at.Row), $"洞窟{layers}", layers, appeared, 99, home.Id);
            return new DemoMonsterNest(dungeon, monsters, false, 0) { CellId = DemoLandClearing.CellId(world.Map, dungeon.Cell) };
        }
        var small = Nest(land[0], 1, 8, 0);
        var big = Nest(land[1], 3, 10, 5);
        var nests = new[] { small, big };
        // 最深的地下城稱王；淺的不能稱王。
        Assert.Same(big, DemoDemonRealms.PickThrone(nests));
        Assert.Null(DemoDemonRealms.PickThrone(new[] { small }));
        var name = DemoDemonRealms.NameOf(big.CellId);
        Assert.EndsWith(DemoDemonRealms.Suffix, name);
        Assert.Equal(name, DemoDemonRealms.NameOf(big.CellId));

        // 不是魔物時代、或這一段已經興起過：不會興起。
        var empty = DemoMonsters.Plan.Empty;
        Assert.Empty(DemoDemonRealms.Advance(100, TimeSpan.FromDays(700), DemoAge.Dark, 50, null, int.MinValue, nests, empty, world.Sites, world.Map, 1));
        Assert.Empty(DemoDemonRealms.Advance(100, TimeSpan.FromDays(700), DemoAge.Monster, 50, null, 60, nests, empty, world.Sites, world.Map, 1));
        var rose = Assert.Single(DemoDemonRealms.Advance(100, TimeSpan.FromDays(700), DemoAge.Monster, 50, null, int.MinValue, nests, empty, world.Sites, world.Map, 1));
        Assert.Equal((DemoSettlementEventKind.DemonRealmRose, big.CellId), (rose.Kind, rose.Count));
        Assert.Contains(name, rose.Cause);

        // 由事件推得：興起、佔領（只記這個王座的）、覆滅。
        var fold = new DemoMonsters.Fold();
        DemoDungeon? At(long c) => nests.FirstOrDefault(n => n.CellId == c)?.Dungeon;
        fold.Apply(rose, At);
        Assert.Equal((big.CellId, 100, name), (fold.Demon!.ThroneCellId, fold.Demon.RoseWeek, fold.Demon.Name));
        fold.Apply(new DemoSettlementEvent(101, TimeSpan.FromDays(707), home.Id, home.Name, DemoSettlementEventKind.DemonOccupied, big.CellId, "攻佔"), At);
        fold.Apply(new DemoSettlementEvent(101, TimeSpan.FromDays(707), home.Id + 1, "別處", DemoSettlementEventKind.DemonOccupied, small.CellId, "不算"), At);
        Assert.Equal(new[] { home.Id }, fold.Demon!.Occupied.ToArray());
        var members = DemoDemonRealms.Members(big.CellId, nests, world.Map);
        Assert.Equal(big.CellId, members[0]);
        // 國土：巢穴附近不屬於人類的陸地；全是人類的地時只剩巢穴。
        var lands = DemoDemonRealms.Lands(members, nests, world.Map, _ => false);
        Assert.Contains(big.Dungeon.Cell, lands);
        Assert.True(lands.Count > members.Count);
        Assert.All(lands, c => Assert.NotEqual(DemoTerrain.Water, world.Map.GetCell(c.Column, c.Row).Terrain));
        Assert.Equal(members.Count, DemoDemonRealms.Lands(members, nests, world.Map, _ => true).Count);

        // 王座的怪物被殺光：覆滅（記在殺光它的聚落）；時代結束：瓦解。
        var cleared = new DemoMonsters.Plan(new Dictionary<int, DemoDisasterStrike>(), new[] { (home.Id, big.CellId, 10, "討伐") },
            new[] { big }, Array.Empty<DemoMonsterNest>());
        var fell = Assert.Single(DemoDemonRealms.Advance(102, TimeSpan.FromDays(714), DemoAge.Monster, 50, fold.Demon, 100, nests, cleared, world.Sites, world.Map, 1));
        Assert.Equal((DemoSettlementEventKind.DemonRealmFell, home.Id), (fell.Kind, fell.SettlementId));
        var ended = Assert.Single(DemoDemonRealms.Advance(102, TimeSpan.FromDays(714), DemoAge.Hope, 102, fold.Demon, 100, nests, empty, world.Sites, world.Map, 1));
        Assert.Equal(DemoSettlementEventKind.DemonRealmFell, ended.Kind);
        Assert.Contains("魔物時代結束", ended.Cause);
        Assert.Empty(DemoDemonRealms.Advance(102, TimeSpan.FromDays(714), DemoAge.Monster, 50, fold.Demon, 100, nests, empty, world.Sites, world.Map, 1));
        fold.Apply(fell, At);
        Assert.Null(fold.Demon);
        Assert.Equal(100, fold.DemonRoseWeek);
    }

    [Fact]
    public void DemonArmiesReachFartherAndThroneMonstersAreStronger()
    {
        var world = new DemoObserverWorld(DemoScenario.Sample(3), DemoWeeklyTempConfig.LivingForagingSample);
        var home = world.Sites.Settlements.First(s => !s.IsRuin);
        var spot = world.Map.Cells.Where(c => c.Terrain != DemoTerrain.Water && world.Sites.SettlementAt(c.Column, c.Row) is null)
            .OrderBy(c => DemoHexWorld.Distance(new DemoCellRef(c.Column, c.Row), new DemoCellRef(home.Column, home.Row))).ThenBy(c => c.Row).ThenBy(c => c.Column)
            .First();
        var dungeon = new DemoDungeon(new DemoCellRef(spot.Column, spot.Row), "王座", 3, 0, 99, home.Id);
        var nest = new DemoMonsterNest(dungeon, DemoMonsters.Cap(dungeon), false, 0) { CellId = DemoLandClearing.CellId(world.Map, dungeon.Cell) };
        var demon = new DemoDemonRealmContext(nest.CellId, "測試魔王國", new HashSet<long> { nest.CellId });
        var rng = RngRegistry.Create(5);
        var none = new HashSet<int>();
        var marched = false;
        for (var week = 1; week <= 400 && !marched; week++)
        {
            var plan = DemoMonsters.Roll(week, DemoEra.Pioneer, world.Map, world.Sites, _ => 60, new[] { nest }, none, rng, age: DemoAge.Monster, demon: demon);
            var departure = plan.Departures.FirstOrDefault(d => d.Kind == DemoSettlementEventKind.SwarmSetOut);
            if (departure.Kind == DemoSettlementEventKind.SwarmSetOut)
            {
                var text = departure.Text;
                Assert.Contains("測試魔王國的魔王軍", text);
                // 3 層＋魔物時代 1 級＋王座 1 級。
                Assert.Contains($"{DemoCombat.MonsterLevel(dungeon) + DemoAges.TempMonsterLevels + DemoDemonRealms.TempThroneLevels} 級", text);
                marched = true;
            }
        }
        Assert.True(marched);
    }
}
