using WorldSimulation.Core.World.Demo;
using Xunit;

namespace WorldSimulation.Core.Tests;

/// <summary>第 08-105 章：新領地交給勝方附近層級較高的城鎮管轄。</summary>
public sealed class DemoGranteeTests
{
    [Fact]
    public void NewLandGoesToTheNearestHigherTierTownOfTheWinner()
    {
        // 國王 1（城市）；2 是 1 的下級城鎮、在遠方；3、5 是新打下的村莊、城鎮，在 2 旁邊；4 是新打下的村莊，在國王旁邊；
        // 6 是別的勢力的城市，離 3 更近，不算。
        var sites = new[]
        {
            new DemoSettlement(1, "甲", 0, 0), new DemoSettlement(2, "乙", 10, 10), new DemoSettlement(3, "丙", 11, 10),
            new DemoSettlement(4, "丁", 1, 1), new DemoSettlement(5, "戊", 11, 11), new DemoSettlement(6, "己", 12, 10)
        };
        var lieges = new Dictionary<int, int> { [2] = 1 };
        DemoSettlementTier Tier(int id) => id switch
        {
            1 or 6 => DemoSettlementTier.City,
            2 or 5 => DemoSettlementTier.Town,
            _ => DemoSettlementTier.Village
        };
        Assert.Equal(2, DemoRealms.Grantee(3, 1, lieges, sites, _ => true, Tier)); // 交給附近的城鎮
        Assert.Equal(1, DemoRealms.Grantee(4, 1, lieges, sites, _ => true, Tier)); // 國王最近
        Assert.Equal(1, DemoRealms.Grantee(5, 1, lieges, sites, _ => true, Tier)); // 城鎮不歸城鎮管，交給國王
        Assert.Equal(1, DemoRealms.Grantee(3, 1, lieges, sites, id => id != 2, Tier)); // 附近的城鎮沒了
    }
}
