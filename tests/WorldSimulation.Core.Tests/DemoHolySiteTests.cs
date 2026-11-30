using System.Collections.Immutable;
using WorldSimulation.Core.World;
using WorldSimulation.Core.World.Demo;
using Xunit;

namespace WorldSimulation.Core.Tests;

/// <summary>第 08-82 章：稀少聖地——附近已有聖地就認那一座；狂熱度看認的那一座在不在手上。</summary>
public sealed class DemoHolySiteTests
{
    private static (DemoObserverWorld World, List<DemoSettlement> Alive) Setup()
    {
        var world = new DemoObserverWorld(WorldRecipe.ForSeeds(1UL, null, DemoMapSize.Medium), DemoWeeklyTempConfig.LivingForagingSample);
        return (world, world.Sites.Settlements.Where(s => !s.IsRuin).OrderBy(s => s.Id).ToList());
    }

    private static DemoFaith Faith(int id, int founder, int holySite = 0)
        => new(id, $"信仰{id}", founder, 0, 0, ImmutableList<string>.Empty, ImmutableList<string>.Empty, HolySiteId: holySite);

    [Fact]
    public void NewFaithsNearAnExistingHolySiteShareIt()
    {
        var (world, alive) = Setup();
        var holy = alive[0];
        var faiths = new[] { Faith(1, holy.Id) };
        Assert.Equal(holy.Id, faiths[0].HolySite);
        foreach (var place in alive.Skip(1))
        {
            var expected = DemoKnowledge.Distance(world.Map, place, holy) <= DemoFaiths.TempHolySpacing ? holy.Id : place.Id;
            Assert.Equal(expected, DemoFaiths.HolySiteFor(faiths, world.Sites, world.Map, place));
        }
    }

    [Fact]
    public void FervorLooksAtTheSharedHolySite()
    {
        var (_, alive) = Setup();
        var (a, b) = (alive[0], alive[1]);
        var faiths = new[] { Faith(1, a.Id), Faith(2, b.Id, a.Id) };
        int? MainOf(int id) => id == a.Id ? 2 : 1; // 乙信仰握著甲信仰的聖地
        Assert.Contains(DemoFaiths.Fervor(faiths, 2, alive, MainOf).Factors, f => f.Text == "聖地在手");
        Assert.Contains(DemoFaiths.Fervor(faiths, 1, alive, MainOf).Factors, f => f.Text == "失去聖地");
    }

    [Fact]
    public void EachHolySiteCanBeFoughtOverOncePerCentury()
    {
        var first = Enumerable.Range(1, 10_000).First(w => DemoFaiths.CenturyOf(w) == 1);
        Assert.Equal(0, DemoFaiths.CenturyOf(first - 1));
        var (_, alive) = Setup();
        var site = alive[0].Id;
        var state = DemoFaithState.Empty with
        {
            Faiths = ImmutableList.Create(Faith(1, site), Faith(2, alive[1].Id, site)),
            Sacred = ImmutableList.Create(new DemoHolySite(site, 1, 0))
        };
        Assert.Equal(1, state.KeeperOf(site));
        Assert.False(state.HolySiteOpen(site, first - 1)); // 這個百年打過了
        Assert.True(state.HolySiteOpen(site, first)); // 下一個百年再開放
        Assert.Equal(2, (state with { Sacred = ImmutableList<DemoHolySite>.Empty, Faiths = ImmutableList.Create(Faith(2, alive[1].Id, site)) }).KeeperOf(site));
    }
}
