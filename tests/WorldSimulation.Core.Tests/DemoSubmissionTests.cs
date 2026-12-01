using WorldSimulation.Core.World;
using WorldSimulation.Core.World.Demo;
using Xunit;

namespace WorldSimulation.Core.Tests;

/// <summary>第 08-104 章：大地圖的小國主動臣服強大的王國。</summary>
public sealed class DemoSubmissionTests
{
    [Fact]
    public void SubmitChanceGrowsOnlyOnBiggerMaps()
    {
        Assert.Equal(0, DemoRealms.SubmitChance(100));
        Assert.Equal(5, DemoRealms.SubmitChance(150));
        Assert.Equal(11, DemoRealms.SubmitChance(210));
        Assert.Equal(17, DemoRealms.SubmitChance(271));
    }

    [Fact]
    public void ASmallStateSubmitsOnlyToAMuchStrongerNearbyKingdom()
    {
        var world = new DemoObserverWorld(WorldRecipe.ForSeeds(1UL, null, DemoMapSize.Medium), DemoWeeklyTempConfig.LivingForagingSample);
        var sites = world.Sites;
        var alive = sites.Settlements.Where(s => !s.IsRuin).OrderBy(s => s.Id).ToList();
        int Distance(DemoSettlement a, DemoSettlement b) => DemoHexWorld.Distance(new DemoCellRef(a.Column, a.Row), new DemoCellRef(b.Column, b.Row));
        var (king, small) = alive.SelectMany(x => alive.Where(y => y.Id != x.Id).Select(y => (x, y))).First(p => Distance(p.x, p.y) is >= 3 and <= 6);
        var living = alive.Select(s => s.Id).ToList();
        var lieges = new Dictionary<int, int>();
        var fold = new DemoRealms.Fold();
        DemoRealmContext Ctx(DemoSettlementTier kingTier)
            => new(sites, id => id == king.Id ? 1000 : id == small.Id ? 10 : 0, _ => 1, _ => null,
                id => id == king.Id ? kingTier : DemoSettlementTier.Village, _ => false);
        IReadOnlyDictionary<int, long> Armies(long kingArmy) => living.ToDictionary(id => id, id => id == king.Id ? kingArmy : id == small.Id ? 10L : 0L);

        Assert.Equal(king.Id, DemoRealms.SubmitTo(small.Id, 100, fold, Ctx(DemoSettlementTier.City), lieges, living, Armies(100), 10));
        Assert.Null(DemoRealms.SubmitTo(small.Id, 100, fold, Ctx(DemoSettlementTier.City), lieges, living, Armies(30), 10)); // 兵力不到五倍
        Assert.Null(DemoRealms.SubmitTo(small.Id, 100, fold, Ctx(DemoSettlementTier.Town), lieges, living, Armies(100), 10)); // 不是王國（城市以上）
        Assert.Null(DemoRealms.SubmitTo(small.Id, 100, fold, Ctx(DemoSettlementTier.City), lieges, living, Armies(100), 2)); // 太遠
    }
}
