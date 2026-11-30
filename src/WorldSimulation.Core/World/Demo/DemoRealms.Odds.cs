namespace WorldSimulation.Core.World.Demo;

/// <summary>第 08-79 章：交戰的一項優勢加減（造成的死傷 ×<see cref="Percent"/>%）。</summary>
public sealed record DemoBattleFactor(string Label, int Percent);

/// <summary>
/// 第 08-79 章（使用者 2026-11-29：交戰符號希望可以像 CK3 那樣看到更細節的部份）：一場征服戰爭本週交戰的雙方兵力與優勢加減
/// （CK3 戰鬥提示的「優勢」、文明帝國 VI 攻擊前的戰力預覽）。<see cref="Besieged"/>＝圍攻的聚落。
/// 數字與 <see cref="DemoRealms"/> 的交戰結算用同一組函式與常數（地形 <see cref="DemoRealms.TerrainFactors"/>、城牆、守方本土、英雄、領袖性格）。
/// </summary>
public sealed record DemoBattleOdds(int Besieged, long AttackArmy, long DefendArmy, IReadOnlyList<DemoBattleFactor> Attack, IReadOnlyList<DemoBattleFactor> Defend)
{
    /// <summary>攻方造成的死傷合計百分比（各項依序相乘）。</summary>
    public int AttackPercent => Attack.Aggregate(100, (v, f) => v * f.Percent / 100);

    /// <summary>守方造成的死傷合計百分比（各項依序相乘，含本土加成）。</summary>
    public int DefendPercent => Defend.Aggregate(100, (v, f) => v * f.Percent / 100);
}

public static partial class DemoRealms
{
    /// <summary>第 08-79 章：攻方打這個目標時的各項地形（<see cref="BattleTerrain"/> 由它依序相乘）。</summary>
    public static IReadOnlyList<DemoBattleFactor> TerrainFactors(DemoHexWorld? map, DemoSettlement? attacker, DemoSettlement? target)
    {
        var factors = new List<DemoBattleFactor>();
        if (map is null || attacker is null || target is null || !map.Contains(target.Column, target.Row))
            return factors;
        switch (map.GetCell(target.Column, target.Row).Terrain)
        {
            case DemoTerrain.Hills:
                factors.Add(new DemoBattleFactor("據守丘陵", TempHillsAttackPercent));
                break;
            case DemoTerrain.Forest:
                factors.Add(new DemoBattleFactor("據守森林", TempForestAttackPercent));
                break;
        }
        if (CrossesRiver(map, attacker.Column, attacker.Row, target.Column, target.Row))
            factors.Add(new DemoBattleFactor("攻方渡河", TempRiverAttackPercent));
        return factors;
    }

    /// <summary>第 08-79 章：征服戰爭本週（圍城）交戰的雙方兵力與優勢加減。</summary>
    public static DemoBattleOdds Odds(DemoWar war, DemoWarStatus status, Fold fold, DemoWorldSites sites, Func<int, long> residents,
        Func<int, DemoTrait>? temper = null, DemoHexWorld? map = null, Func<int, string?>? heroOf = null, Func<int, DemoDefense>? defense = null,
        int hegemon = 0) // 第 08-98 章：征服時代的霸主
    {
        ArgumentNullException.ThrowIfNull(war);
        ArgumentNullException.ThrowIfNull(status);
        ArgumentNullException.ThrowIfNull(fold);
        ArgumentNullException.ThrowIfNull(sites);
        ArgumentNullException.ThrowIfNull(residents);
        DemoSettlement? Site(int id) => sites.Settlements.FirstOrDefault(s => s.Id == id);
        var alive = sites.Settlements.Where(s => !s.IsRuin && residents(s.Id) > 0).Select(s => s.Id).ToList();
        var besieged = status.Besieged != 0 ? status.Besieged : war.TargetId;
        var attack = new List<DemoBattleFactor>();
        var trait = DemoTraits.BattlePercent(temper?.Invoke(fold.Seat(war.AttackerId)) ?? DemoTrait.None);
        if (trait != 100)
            attack.Add(new DemoBattleFactor("領袖性格", trait));
        attack.AddRange(TerrainFactors(map, Site(war.AttackerId), Site(besieged)));
        if (defense?.Invoke(besieged) is { Wall: { } wall } walls)
            attack.Add(new DemoBattleFactor($"守方{wall}", walls.WarDamagePercent));
        if (heroOf?.Invoke(war.AttackerId) is { } attackHero)
            attack.Add(new DemoBattleFactor($"英雄{attackHero}率軍", TempHeroBattlePercent));
        var defend = new List<DemoBattleFactor> { new("守方在本土", TempHomePercent) };
        var defendTrait = DemoTraits.BattlePercent(temper?.Invoke(fold.Seat(war.DefenderId)) ?? DemoTrait.None);
        if (defendTrait != 100)
            defend.Add(new DemoBattleFactor("領袖性格", defendTrait));
        if (heroOf?.Invoke(besieged) is { } defendHero)
            defend.Add(new DemoBattleFactor($"英雄{defendHero}守城", TempHeroBattlePercent));
        if (hegemon != 0 && war.AttackerId == hegemon) // 第 08-98 章
            attack.Add(new DemoBattleFactor("霸主", DemoUnification.TempHegemonBattlePercent));
        if (hegemon != 0 && Top(besieged, fold.Liege) == hegemon)
            defend.Add(new DemoBattleFactor("霸主", DemoUnification.TempHegemonBattlePercent));
        return new DemoBattleOdds(besieged, RealmArmy(war.AttackerId, fold.Liege, alive, residents),
            RealmArmy(Top(war.TargetId, fold.Liege), fold.Liege, alive, residents), attack, defend);
    }
}
