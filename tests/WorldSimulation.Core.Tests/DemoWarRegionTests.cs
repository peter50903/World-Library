using WorldSimulation.Core.World;
using WorldSimulation.Core.World.Demo;
using Xunit;

namespace WorldSimulation.Core.Tests;

/// <summary>第 08-103 章：大地圖一場戰爭打下一片（戰爭目標周圍守方的聚落一併割讓）。</summary>
public sealed class DemoWarRegionTests
{
    [Fact]
    public void RegionRadiusGrowsOnlyOnBiggerMaps()
    {
        Assert.Equal(0, DemoRealms.RegionRadius(100));
        Assert.Equal(3, DemoRealms.RegionRadius(150));
        Assert.Equal(6, DemoRealms.RegionRadius(210));
        Assert.Equal(10, DemoRealms.RegionRadius(271));
    }

    [Fact]
    public void RegionTakesNearbyDefenderSettlementsButNotTheCapitalTheTargetsOwnOrOtherRealms()
    {
        // 守方首都 1；戰爭目標 2；3 是 1 的下級、在目標旁邊；4 是 3 的下級（跟著 3 走，不另列）；
        // 5 是目標的下級（本來就跟著目標）；6 屬於別的勢力 9；7 是 1 的下級但太遠。
        var sites = new[]
        {
            new DemoSettlement(1, "甲", 0, 0), new DemoSettlement(2, "乙", 10, 10), new DemoSettlement(3, "丙", 11, 10),
            new DemoSettlement(4, "丁", 12, 10), new DemoSettlement(5, "戊", 10, 11), new DemoSettlement(6, "己", 11, 11),
            new DemoSettlement(7, "庚", 20, 20), new DemoSettlement(9, "辛", 30, 30)
        };
        var lieges = new Dictionary<int, int> { [2] = 1, [3] = 1, [4] = 3, [5] = 2, [6] = 9, [7] = 1 };
        Assert.Equal(new[] { 3 }, DemoRealms.Region(2, 1, 2, sites, lieges, _ => true));
        Assert.Empty(DemoRealms.Region(2, 1, 0, sites, lieges, _ => true)); // 小地圖：只拿目標
        Assert.Empty(DemoRealms.Region(1, 1, 4, sites, lieges, _ => true)); // 打的是首都＝整個勢力本來就跟著走
        Assert.Equal(new[] { 4 }, DemoRealms.Region(2, 1, 2, sites, lieges, id => id != 3)); // 3 已成廢墟：4 自己割讓
    }

    /// <summary>第 08-103a 章：小地圖打贏只拿戰爭目標，地圖上沒有一併割讓的聚落。</summary>
    [Fact]
    public void SmallMapWarsCedeOnlyTheTarget()
    {
        var world = new DemoObserverWorld(WorldRecipe.ForSeeds(1UL, null, DemoMapSize.Wide), DemoWeeklyTempConfig.LivingForagingSample);
        Assert.Empty(world.WarRegion(new DemoWar(1, 2, 3, 0)));
    }
}
