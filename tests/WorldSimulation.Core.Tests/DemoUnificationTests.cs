using WorldSimulation.Core.World;
using WorldSimulation.Core.World.Demo;
using Xunit;

namespace WorldSimulation.Core.Tests;

/// <summary>第 08-98 章：征服時代的霸主、天下歸心、一統稱帝與帝國崩潰。</summary>
public sealed class DemoUnificationTests
{
    private static (DemoObserverWorld World, int[] Heads, DemoTerritoryMap Territory) Setup(int[] cellsPerRealm)
    {
        var world = new DemoObserverWorld(DemoScenario.Sample(3), DemoWeeklyTempConfig.LivingForagingSample);
        var heads = world.Sites.Settlements.Where(s => !s.IsRuin).Take(cellsPerRealm.Length).Select(s => s.Id).ToArray();
        Assert.Equal(cellsPerRealm.Length, heads.Length);
        var cells = new Dictionary<DemoCellRef, DemoTerritoryCell>();
        var column = 0;
        for (var i = 0; i < heads.Length; i++)
            for (var k = 0; k < cellsPerRealm[i]; k++)
                cells[new DemoCellRef(column++, 0)] = new DemoTerritoryCell(heads[i], heads[i]);
        return (world, heads, new DemoTerritoryMap(cells, new Dictionary<int, int>(), heads.ToDictionary(h => h, h => h)));
    }

    [Fact]
    public void TheHegemonGathersRealmsYearByYearAndUnifiesBeforeTheAgeEnds()
    {
        var (world, heads, territory) = Setup(new[] { 5, 2, 2, 1 });
        var fold = new DemoRealms.Fold();
        var lands = DemoUnification.Lands(territory, fold.Liege, _ => true);
        Assert.Equal(heads[0], DemoUnification.Hegemon(lands));
        Assert.Equal(50, DemoUnification.SharePercent(lands, heads[0]));
        var span = new DemoAgeSpan(DemoAge.Conquest, 81, 120);
        var none = new HashSet<int>();
        // 不是征服時代：什麼都不做。
        Assert.Empty(DemoUnification.Advance(span.ToWeek, TimeSpan.Zero, new DemoAgeSpan(DemoAge.Hope, 81, 120), fold, lands, world.Sites, _ => true, none, 1));
        // 離期限還很遠、或不是每年那一週：不歸附。
        Assert.Empty(DemoUnification.Advance(span.ToWeek - 52 * 20, TimeSpan.Zero, span, fold, lands, world.Sites, _ => true, none, 1));
        Assert.Empty(DemoUnification.Advance(span.ToWeek - 52 * 3 - 1, TimeSpan.Zero, span, fold, lands, world.Sites, _ => true, none, 1));
        // 最後十年的每年那一週：最近的一個勢力歸附。
        var yearly = DemoUnification.Advance(span.ToWeek - 52 * 3, TimeSpan.Zero, span, fold, lands, world.Sites, _ => true, none, 1);
        var joined = Assert.Single(yearly);
        Assert.Equal((DemoSettlementEventKind.VassalJoined, (long)heads[0]), (joined.Kind, joined.Count));
        // 本週勢力事件動到的勢力不動。
        Assert.DoesNotContain(DemoUnification.Advance(span.ToWeek - 52 * 3, TimeSpan.Zero, span, fold, lands, world.Sites, _ => true, new HashSet<int>(heads.Skip(1)), 1),
            e => e.Kind == DemoSettlementEventKind.VassalJoined);
        // 最後一週：依序歸附到 80%，稱帝。
        var final = DemoUnification.Advance(span.ToWeek, TimeSpan.Zero, span, fold, lands, world.Sites, _ => true, none, 1);
        Assert.Equal(2, final.Count(e => e.Kind == DemoSettlementEventKind.VassalJoined));
        var empire = Assert.Single(final, e => e.Kind == DemoSettlementEventKind.EmpireProclaimed);
        Assert.Equal(heads[0], empire.SettlementId);
        Assert.True(empire.Count >= DemoUnification.TempTargetPercent);
        Assert.Equal(final.Select((e, i) => 1L + i), final.Select(e => e.EventId));
        foreach (var e in final)
            fold.Apply(e);
        Assert.Equal(heads[0], fold.EmpireHead);
        Assert.Equal(2, heads.Skip(1).Count(h => DemoRealms.Top(h, fold.Liege) == heads[0]));
    }

    [Fact]
    public void TheEmpireFallsWhenItLosesTooMuchLand()
    {
        var (world, heads, territory) = Setup(new[] { 4, 3, 3 });
        var fold = new DemoRealms.Fold();
        fold.Apply(new DemoSettlementEvent(10, TimeSpan.Zero, heads[0], "帝都", DemoSettlementEventKind.EmpireProclaimed, 85, "稱帝"));
        Assert.Equal(heads[0], fold.EmpireHead);
        var lands = DemoUnification.Lands(territory, fold.Liege, _ => true);
        var after = new DemoAgeSpan(DemoAge.Hope, 121, 150);
        var fell = Assert.Single(DemoUnification.Advance(after.FromWeek, TimeSpan.Zero, after, fold, lands, world.Sites, _ => true, new HashSet<int>(), 1));
        Assert.Equal((DemoSettlementEventKind.EmpireFell, heads[0], 40L), (fell.Kind, fell.SettlementId, fell.Count));
        fold.Apply(fell);
        Assert.Null(fold.EmpireHead);
        // 還有一半以上的土地：帝國還在。
        var strong = DemoUnification.Lands(Setup(new[] { 6, 3, 1 }).Territory, fold.Liege, _ => true);
        fold.Apply(new DemoSettlementEvent(20, TimeSpan.Zero, heads[0], "帝都", DemoSettlementEventKind.EmpireProclaimed, 85, "稱帝"));
        Assert.Empty(DemoUnification.Advance(after.FromWeek, TimeSpan.Zero, after, fold, strong, world.Sites, _ => true, new HashSet<int>(), 1));
    }

    /// <summary>第 08-98a 章：勢力多的時候，每年歸附到當年的進度（剩 5 年＝四成）。</summary>
    [Fact]
    public void ManyRealmsSubmitYearByYearUpToThatYearsGoal()
    {
        var world = new DemoObserverWorld(WorldRecipe.ForSeeds(1UL, null, DemoMapSize.Wide), DemoWeeklyTempConfig.LivingForagingSample);
        var heads = world.Sites.Settlements.Where(s => !s.IsRuin).Take(10).Select(s => s.Id).ToArray();
        Assert.Equal(10, heads.Length);
        var cells = new Dictionary<DemoCellRef, DemoTerritoryCell>();
        var column = 0;
        for (var i = 0; i < heads.Length; i++)
            for (var k = 0; k < (i == 0 ? 2 : 1); k++)
                cells[new DemoCellRef(column++, 0)] = new DemoTerritoryCell(heads[i], heads[i]);
        var lands = DemoUnification.Lands(new DemoTerritoryMap(cells, new Dictionary<int, int>(), heads.ToDictionary(h => h, h => h)), new Dictionary<int, int>(), _ => true);
        var span = new DemoAgeSpan(DemoAge.Conquest, 81, 120);
        // 剩 5 年：目標的一半＝40%；霸主 2/11 → 要再收 3 個（5/11＝45%）。
        var events = DemoUnification.Advance(span.ToWeek - 52 * 5, TimeSpan.Zero, span, new DemoRealms.Fold(), lands, world.Sites, _ => true, new HashSet<int>(), 1);
        Assert.Equal(3, events.Count(e => e.Kind == DemoSettlementEventKind.VassalJoined));
        Assert.DoesNotContain(events, e => e.Kind == DemoSettlementEventKind.EmpireProclaimed);
    }

    /// <summary>第 08-107 章：帝國國運——越早一統越高、每年看皇帝與國土增減、國運越高下級越忠誠。</summary>
    [Fact]
    public void TheEmpiresFortuneRisesAndFallsWithItsEmperors()
    {
        Assert.Equal(DemoUnification.TempFortuneFloor, DemoUnification.StartFortune(0));
        Assert.Equal(DemoUnification.TempFortuneMax, DemoUnification.StartFortune(52 * DemoUnification.TempFinalYears));
        Assert.Equal(DemoUnification.TempFortuneMax, DemoUnification.StartFortune(52 * 30));
        Assert.Equal(25, DemoUnification.PenaltyPercent(100));
        Assert.Equal(25, DemoUnification.PenaltyPercent(DemoUnification.TempFortuneSteady));
        Assert.Equal(63, DemoUnification.PenaltyPercent(DemoUnification.TempFortuneSteady / 2));
        Assert.Equal(100, DemoUnification.PenaltyPercent(0));
        Assert.Equal((72, 85), DemoUnification.UnpackFortune(DemoUnification.PackFortune(72, 85)));
        Assert.Equal(DemoUnification.TempFortuneDecay, DemoUnification.FortuneChanges(DemoTrait.None, false, 0).Sum(c => c.Value));
        // 第 08-107a 章：穩固的帝國不會自己變弱。
        Assert.Empty(DemoUnification.FortuneChanges(DemoTrait.None, false, 0, DemoUnification.TempFortunePeak));
        Assert.True(DemoUnification.FortuneChanges(DemoTrait.Just, false, 0).Sum(c => c.Value) > 0);
        Assert.True(DemoUnification.FortuneChanges(DemoTrait.Cruel, true, -5, usurped: true).Sum(c => c.Value) < DemoUnification.TempFortuneNewReign);
        // 第 08-107b 章：同一王朝傳位只扣一點；國運不到鼎盛時，太平的一年回升，丟地就不算太平。
        Assert.Equal(DemoUnification.TempFortuneHeir, DemoUnification.FortuneChanges(DemoTrait.None, true, 0, 60).Sum(c => c.Value));
        Assert.Equal(DemoUnification.TempFortuneNewReign, DemoUnification.FortuneChanges(DemoTrait.None, true, 0, 60, usurped: true).Sum(c => c.Value));
        Assert.Equal(DemoUnification.TempFortunePeace, DemoUnification.FortuneChanges(DemoTrait.None, false, 0, 60, peaceful: true).Sum(c => c.Value));
        Assert.Equal(-2, DemoUnification.FortuneChanges(DemoTrait.None, false, -2, 60, peaceful: true).Sum(c => c.Value));
        Assert.DoesNotContain(DemoUnification.FortuneChanges(DemoTrait.None, false, 0, DemoUnification.TempFortunePeak, peaceful: true), c => c.Text == "天下太平");

        // 每滿一年結算一次：暴虐的皇帝、國土沒變。
        var (world, heads, territory) = Setup(new[] { 9, 1 });
        var fold = new DemoRealms.Fold();
        fold.Apply(new DemoSettlementEvent(10, TimeSpan.Zero, heads[0], "帝都", DemoSettlementEventKind.EmpireProclaimed, 90, "稱帝"));
        Assert.Equal(DemoUnification.TempFortuneMax, fold.EmpireFortune);
        var lands = DemoUnification.Lands(territory, fold.Liege, _ => true);
        var hope = new DemoAgeSpan(DemoAge.Hope, 121, 150);
        Assert.Empty(DemoUnification.Advance(10 + 51, TimeSpan.Zero, hope, fold, lands, world.Sites, _ => true, new HashSet<int>(), 1, _ => DemoTrait.Cruel));
        var yearly = Assert.Single(DemoUnification.Advance(10 + 52, TimeSpan.Zero, hope, fold, lands, world.Sites, _ => true, new HashSet<int>(), 1, _ => DemoTrait.Cruel));
        Assert.Equal(DemoSettlementEventKind.EmpireFortune, yearly.Kind);
        Assert.Equal((DemoUnification.TempFortuneMax + DemoUnification.TempFortuneDecay + DemoUnification.TempFortuneCruel, 90),
            DemoUnification.UnpackFortune(yearly.Count));
        fold.Apply(yearly);
        Assert.Equal(DemoUnification.TempFortuneMax + DemoUnification.TempFortuneDecay + DemoUnification.TempFortuneCruel, fold.EmpireFortune);
    }

    /// <summary>第 08-107 章：帝國的下級忠誠扣分乘國運的倍率（國運 100＝25%、0＝跟平常一樣）。</summary>
    [Fact]
    public void TheEmpiresVassalsAreLoyalWhileItsFortuneLasts()
    {
        var (world, heads, _) = Setup(new[] { 1, 1 });
        var (a, b) = (heads[0], heads[1]);
        var fold = new DemoRealms.Fold();
        fold.Apply(new DemoSettlementEvent(1, TimeSpan.Zero, b, "", DemoSettlementEventKind.VassalJoined, a, ""));
        var ctx = new DemoRealmContext(world.Sites, _ => 50, _ => 1, _ => null, _ => DemoSettlementTier.Village, _ => false);
        var plain = DemoRealms.Loyalty(b, a, 100, fold, ctx);
        Assert.Contains(plain, f => f.Value < 0);
        fold.Apply(new DemoSettlementEvent(2, TimeSpan.Zero, a, "", DemoSettlementEventKind.EmpireProclaimed, 85, ""));
        Assert.Equal(plain.Sum(f => f.Value < 0 ? f.Value * 25 / 100 : f.Value) + DemoUnification.FortuneLoyalty(DemoUnification.TempFortuneMax),
            DemoRealms.LoyaltyValue(b, a, 100, fold, ctx));
        Assert.Contains(DemoRealms.Loyalty(b, a, 100, fold, ctx), f => f.Text == $"帝國國運 {DemoUnification.TempFortuneMax}"
            && f.Value == DemoUnification.TempFortuneMax * DemoUnification.TempFortuneLoyaltyPercent / 100);
        fold.Apply(new DemoSettlementEvent(3, TimeSpan.Zero, a, "", DemoSettlementEventKind.EmpireFortune, DemoUnification.PackFortune(0, 85), ""));
        Assert.Equal(plain.Sum(f => f.Value), DemoRealms.LoyaltyValue(b, a, 100, fold, ctx));
    }
}
