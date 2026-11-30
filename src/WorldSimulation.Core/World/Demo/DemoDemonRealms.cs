using System.Collections.Immutable;

namespace WorldSimulation.Core.World.Demo;

/// <summary>
/// 第 08-96 章：魔王國（由事件推得、不另存）。<see cref="ThroneCellId"/>＝魔王的巢穴（地下城格編號）；
/// <see cref="Occupied"/>＝被魔王軍攻破、成為魔物佔領地的聚落（遺跡）；<see cref="Members"/>＝本週聽命於魔王的地下城（格編號，含王座；由目前的地下城推得）。
/// </summary>
public sealed record DemoDemonRealm(long ThroneCellId, int RoseWeek, string Name)
{
    public ImmutableHashSet<int> Occupied { get; init; } = ImmutableHashSet<int>.Empty;

    public IReadOnlyList<long> Members { get; init; } = Array.Empty<long>();

    /// <summary>本週的國土（成員地下城的地盤與巢穴，加上王座、成員附近不屬於人類的陸地；不含佔領地）。</summary>
    public IReadOnlyList<DemoCellRef> Lands { get; init; } = Array.Empty<DemoCellRef>();

    /// <summary>魔王的名字（國名去掉「魔王國」）。</summary>
    public string Lord => Name.EndsWith(DemoDemonRealms.Suffix, StringComparison.Ordinal) ? Name[..^DemoDemonRealms.Suffix.Length] : Name;
}

/// <summary>第 08-96 章：週結算時給怪物行動用的魔王國（王座、國名、成員地下城）。</summary>
public sealed record DemoDemonRealmContext(long ThroneCellId, string Name, IReadOnlySet<long> Members);

/// <summary>
/// 第 08-96 章【TEMP 規則】魔王國（使用者 2026-11-30：怪物在魔物時代大量出現、變強，甚至建立自己的帝國；提案後「照你推薦的做」）。
/// <list type="number">
/// <item>興起：魔物時代每一段最多一次——有一座至少 <see cref="TempMinLayers"/> 層、還有怪物的陸上地下城時，最大的一座（層數多、怪物多、出現早的先）
///   的魔王建立「某某魔王國」；離王座 <see cref="TempReach"/> 格內、陸路走得到的活躍地下城都聽命於魔王。</item>
/// <item>魔王軍：成員地下城的獸潮打得更遠（<see cref="TempSwarmReach"/> 格）、怪物到上限的 <see cref="TempMusterPercent"/>% 就出擊、淺洞窟也會出擊、
///   攻得破城鎮，一隻怪物抵 <see cref="TempArmyWeight"/> 個人（怪物×這個數比全村的人多就攻得破）；王座的怪物再強 <see cref="TempThroneLevels"/> 級、
///   繁衍快 <see cref="TempThroneSpawnFactor"/> 倍（魔王召喚）。</item>
/// <item>國土：成員地下城的地盤，加上離王座 <see cref="TempThroneLand"/> 格、離成員 <see cref="TempMemberLand"/> 格內不屬於人類的陸地；人類不能在國土上建村。</item>
/// <item>魔物佔領地：被魔王軍攻破的聚落成為佔領地（遺跡，魔王國存在時不能重建）。</item>
/// <item>反擊：討伐王座的遠征軍可以從更遠的地方來（多 <see cref="TempHuntReachBonus"/> 格）。</item>
/// <item>覆滅：魔物時代結束、或王座的怪物被殺光；佔領地回歸廢墟（可以重建）。這一段魔物時代不會再興起。</item>
/// </list>
/// 參考：CK3 的蒙古入侵（某個時間冒出的超強勢力，會擴張也會瓦解）、文明帝國 VI 的蠻族部落模式、WorldBox 的非人種族王國。
/// </summary>
public static class DemoDemonRealms
{
    /// <summary>
    /// 【TEMP】王座至少幾層；成員離王座幾格；魔王軍獸潮打幾格；王座怪物多幾級；討伐王座多幾格；國土離王座、成員幾格；
    /// 魔王軍一隻怪物抵幾個人（攻破看怪物×這個數比全村的人多）；魔王軍在怪物到上限的幾 % 就出擊；王座的怪物繁衍快幾倍。
    /// </summary>
    public const int TempMinLayers = 2, TempReach = 16, TempSwarmReach = 10, TempThroneLevels = 1, TempHuntReachBonus = 6, TempThroneLand = 6, TempMemberLand = 4,
        TempArmyWeight = 3, TempMusterPercent = 75, TempThroneSpawnFactor = 3;

    public const string Suffix = "魔王國";

    /// <summary>【TEMP】魔王名字的音節（依王座格編號決定，同一個地下城永遠同名）。</summary>
    private static readonly string[] TempHead = { "巴", "莫", "阿", "卡", "薩", "維", "厄", "佐", "格", "魯", "奈", "塔", "貝", "瑪", "伊", "烏" };
    private static readonly string[] TempMid = { "爾", "洛", "斯", "隆", "茲", "納", "克", "姆", "迦", "瑟", "里", "德" };
    private static readonly string[] TempTail = { "巴斯", "頓", "克", "洛斯", "斯", "爾", "蒙", "薩" };

    /// <summary>魔王國的名字（「某某魔王國」）。</summary>
    public static string NameOf(long throneCellId)
    {
        // 格編號的各位數（16×12×8 種組合）：不另做雜湊、不抽亂數（第 04 章 a 節：Core/Rng 以外不自製雜湊常數）。
        var h = (ulong)Math.Max(0L, throneCellId);
        return TempHead[(int)(h % (ulong)TempHead.Length)] + TempMid[(int)(h / 16 % (ulong)TempMid.Length)]
            + TempTail[(int)(h / 192 % (ulong)TempTail.Length)] + Suffix;
    }

    /// <summary>可以稱王的地下城：活躍、陸上、夠深；層數多、怪物多、出現早、格編號小的先。</summary>
    public static DemoMonsterNest? PickThrone(IEnumerable<DemoMonsterNest> nests)
    {
        ArgumentNullException.ThrowIfNull(nests);
        return nests.Where(n => !n.Dormant && n.Monsters > 0 && !n.AtSea && n.Dungeon.Layers >= TempMinLayers)
            .OrderByDescending(n => n.Dungeon.Layers).ThenByDescending(n => n.Monsters).ThenBy(n => n.Dungeon.AppearedWeek).ThenBy(n => n.CellId)
            .FirstOrDefault();
    }

    /// <summary>本週聽命於魔王的地下城（格編號，王座在最前；王座已沉寂或不在＝空）。</summary>
    public static IReadOnlyList<long> Members(long throneCellId, IReadOnlyList<DemoMonsterNest> nests, DemoHexWorld map)
    {
        ArgumentNullException.ThrowIfNull(nests);
        ArgumentNullException.ThrowIfNull(map);
        var throne = nests.FirstOrDefault(n => n.CellId == throneCellId);
        if (throne is null || throne.Dormant || throne.Monsters <= 0)
            return Array.Empty<long>();
        return new[] { throneCellId }.Concat(nests.Where(n => n.CellId != throneCellId && !n.Dormant && n.Monsters > 0 && !n.AtSea
                && DemoHexWorld.Distance(n.Dungeon.Cell, throne.Dungeon.Cell) <= TempReach
                && DemoMonsters.LandReach(map, throne.Dungeon.Cell, n.Dungeon.Cell))
            .Select(n => n.CellId)).ToList();
    }

    /// <summary>
    /// 國土：每個成員地下城的地盤與巢穴，再從巢穴往外（八方向、陸地、不進人類的勢力範圍）佔到王座 <see cref="TempThroneLand"/> 格、
    /// 成員 <see cref="TempMemberLand"/> 格（依列、欄排序）。
    /// </summary>
    public static IReadOnlyList<DemoCellRef> Lands(IReadOnlyList<long> members, IReadOnlyList<DemoMonsterNest> nests, DemoHexWorld map, Func<DemoCellRef, bool> human)
    {
        ArgumentNullException.ThrowIfNull(members);
        ArgumentNullException.ThrowIfNull(nests);
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(human);
        var lands = new HashSet<DemoCellRef>();
        for (var i = 0; i < members.Count; i++)
        {
            var id = members[i];
            if (nests.FirstOrDefault(n => n.CellId == id) is not { } nest || !map.Contains(nest.Dungeon.Cell.Column, nest.Dungeon.Cell.Row))
                continue;
            var start = nest.Dungeon.Cell;
            lands.Add(start);
            lands.UnionWith(nest.Cells);
            var reach = i == 0 ? TempThroneLand : TempMemberLand;
            var seen = new HashSet<DemoCellRef> { start };
            var frontier = new Queue<DemoCellRef>();
            frontier.Enqueue(start);
            while (frontier.Count > 0)
            {
                var at = frontier.Dequeue();
                for (var dr = -1; dr <= 1; dr++)
                    for (var dc = -1; dc <= 1; dc++)
                    {
                        var n = new DemoCellRef(at.Column + dc, at.Row + dr);
                        if (!map.Contains(n.Column, n.Row) || !seen.Add(n) || DemoHexWorld.Distance(n, start) > reach
                            || map.GetCell(n.Column, n.Row).Terrain == DemoTerrain.Water || human(n))
                            continue;
                        lands.Add(n);
                        frontier.Enqueue(n);
                    }
            }
        }
        return lands.OrderBy(c => c.Row).ThenBy(c => c.Column).ToList();
    }

    /// <summary>給週結算的怪物行動用（沒有魔王國、或王座已沉寂＝null）。</summary>
    public static DemoDemonRealmContext? Context(DemoDemonRealm? realm, IReadOnlyList<DemoMonsterNest> nests, DemoHexWorld map)
    {
        if (realm is null)
            return null;
        var members = Members(realm.ThroneCellId, nests, map);
        return members.Count == 0 ? null : new DemoDemonRealmContext(realm.ThroneCellId, realm.Name, members.ToHashSet());
    }

    /// <summary>
    /// 本週魔王國的興起與覆滅（接在怪物事件之後，編號從 <paramref name="nextEventId"/> 起）。<paramref name="nests"/>＝本週開始時的地下城；
    /// <paramref name="ageFromWeek"/>＝目前這一段時代從第幾週起；<paramref name="lastRoseWeek"/>＝上一次興起是第幾週（沒有＝int.MinValue）。
    /// </summary>
    public static IReadOnlyList<DemoSettlementEvent> Advance(int week, TimeSpan worldTime, DemoAge age, int ageFromWeek, DemoDemonRealm? realm,
        int lastRoseWeek, IReadOnlyList<DemoMonsterNest> nests, DemoMonsters.Plan plan, DemoWorldSites sites, DemoHexWorld map, long nextEventId)
    {
        ArgumentNullException.ThrowIfNull(nests);
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(sites);
        ArgumentNullException.ThrowIfNull(map);
        var events = new List<DemoSettlementEvent>();
        string Name(int id) => sites.Settlements.FirstOrDefault(s => s.Id == id)?.Name ?? $"#{id}";
        void Add(int settlementId, DemoSettlementEventKind kind, long count, string cause)
            => events.Add(new DemoSettlementEvent(week, worldTime, settlementId, Name(settlementId), kind, count, cause + "【TEMP】",
                EventId: checked(nextEventId + events.Count)));
        if (realm is not null)
        {
            var throne = nests.FirstOrDefault(n => n.CellId == realm.ThroneCellId);
            var lair = throne?.Dungeon.Name ?? "魔王的巢穴";
            var near = throne?.Dungeon.NearSettlementId ?? sites.Settlements.Select(s => s.Id).DefaultIfEmpty(0).Min();
            var occupied = realm.Occupied.Count == 0 ? "" : $"，{realm.Occupied.Count} 處佔領地回歸廢墟";
            if (throne is not null && plan.Cleared.Any(n => n.CellId == realm.ThroneCellId))
            {
                // 殺光王座怪物的聚落（本週最後一筆對王座的擊殺）。
                var hero = plan.Kills.LastOrDefault(k => k.CellId == realm.ThroneCellId && k.Kills > 0).SettlementId;
                Add(hero > 0 ? hero : near, DemoSettlementEventKind.DemonRealmFell, realm.ThroneCellId,
                    $"{(hero > 0 ? Name(hero) + "的軍隊" : "人類")}攻陷{lair}、討伐魔王{realm.Lord}，{realm.Name}覆滅{occupied}");
                return events;
            }
            if (age != DemoAge.Monster || throne is null || throne.Dormant || throne.Monsters <= 0)
            {
                Add(near, DemoSettlementEventKind.DemonRealmFell, realm.ThroneCellId,
                    age != DemoAge.Monster ? $"魔物時代結束，{realm.Name}瓦解{occupied}" : $"魔王{realm.Lord}的巢穴沉寂，{realm.Name}瓦解{occupied}");
                return events;
            }
            return events;
        }
        if (age != DemoAge.Monster || lastRoseWeek >= ageFromWeek)
            return events;
        var cleared = plan.Cleared.Select(n => n.CellId).ToHashSet();
        if (PickThrone(nests.Where(n => !cleared.Contains(n.CellId))) is not { } seat)
            return events;
        var name = NameOf(seat.CellId);
        var vassals = Members(seat.CellId, nests.Where(n => !cleared.Contains(n.CellId)).ToList(), map).Count - 1;
        Add(seat.Dungeon.NearSettlementId, DemoSettlementEventKind.DemonRealmRose, seat.CellId,
            $"{seat.Dungeon.Name}的魔王{name[..^Suffix.Length]}崛起，建立{name}" + (vassals > 0 ? $"，統領附近 {vassals} 座地下城" : ""));
        return events;
    }
}
