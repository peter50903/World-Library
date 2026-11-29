using WorldSimulation.Core.World;
using WorldSimulation.Core.World.Demo;
using Xunit;

namespace WorldSimulation.Core.Tests;

/// <summary>第 08-79 章：交戰的優勢加減（畫面戰報）與交戰結算用同一組數字。</summary>
public sealed class DemoBattleOddsTests
{
    private static DemoObserverWorld World() => new(WorldRecipe.ForSeeds(1UL, null, DemoMapSize.Medium), DemoWeeklyTempConfig.LivingForagingSample);

    [Fact]
    public void TerrainFactorsMultiplyToTheBattleTerrainPercent()
    {
        var world = World();
        var alive = world.Sites.Settlements.Where(s => !s.IsRuin).OrderBy(s => s.Id).Take(12).ToList();
        foreach (var a in alive)
            foreach (var b in alive.Where(x => x.Id != a.Id))
            {
                var (percent, note) = DemoRealms.BattleTerrain(world.Map, a, b);
                var factors = DemoRealms.TerrainFactors(world.Map, a, b);
                Assert.Equal(percent, factors.Aggregate(100, (v, f) => v * f.Percent / 100));
                Assert.Equal(factors.Count == 0, note.Length == 0);
                Assert.All(factors, f => Assert.Contains(f.Label, note, StringComparison.Ordinal));
            }
    }

    [Fact]
    public void OddsListTheHomeBonusAndBothArmies()
    {
        var world = World();
        var alive = world.Sites.Settlements.Where(s => !s.IsRuin).OrderBy(s => s.Id).ToList();
        var war = new DemoWar(alive[0].Id, alive[1].Id, alive[1].Id, 0);
        var odds = world.BattleOdds(war);
        Assert.Equal(alive[1].Id, odds.Besieged);
        Assert.Contains(odds.Defend, f => f.Label == "守方在本土" && f.Percent == DemoRealms.TempHomePercent);
        Assert.True(odds.DefendPercent > 0 && odds.AttackPercent > 0);
        Assert.True(odds.AttackArmy >= 0 && odds.DefendArmy >= 0);
        Assert.All(odds.Attack.Concat(odds.Defend), f => Assert.InRange(f.Percent, 1, 300));
    }
}
