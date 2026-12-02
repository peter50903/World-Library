using WorldSimulation.Core.Entity;
using WorldSimulation.Core.Rng;

namespace WorldSimulation.Core.World.Demo;

/// <summary>
/// 第 08-6c 章：世界時代（參考 WorldBox 的時代）——世界的氣候與命運，每隔數十年輪替，改變既有世界法則的強弱。
/// 與文明的進度（<see cref="DemoEra"/>：第一項技術、第一個王國）無關。
/// </summary>
public enum DemoAge
{
    /// <summary>希望時代：風調雨順，沒有額外的災厄。世界的第一個時代。</summary>
    Hope = 0,

    /// <summary>烈日時代：熱浪與野火頻仍。</summary>
    Sun = 1,

    /// <summary>黑暗時代：地下城接連出現，數量上限加倍；第 12-2j 章：怪物繁衍加倍、沉寂的地下城提早甦醒。</summary>
    Dark = 2,

    /// <summary>混沌時代：人心浮動，下級對上級的忠誠降低。</summary>
    Chaos = 3,

    /// <summary>第 08-6c 章：霜雪時代：寒冬漫長，採集與收成都減少。</summary>
    Frost = 4,

    /// <summary>第 08-6c 章：奇蹟時代：研究加快，士兵更強（地下城更容易被殺光，英雄與傳說物品更常出現）。</summary>
    Miracle = 5,

    /// <summary>第 08-95 章：魔物時代（使用者 2026-11-30：設一個時期讓怪物大量出現、變得更強，甚至建立自己的帝國）。</summary>
    Monster = 6,

    /// <summary>第 08-98 章：征服時代（使用者 2026-11-30：怪物與天災減少、食物礦產提升、國力大增、戰爭增加，最後一定出現統治八成土地的大一統帝國）。</summary>
    Conquest = 7
}

/// <summary>一段世界時代：第 <see cref="FromYear"/>～<see cref="ToYear"/> 年。</summary>
public sealed record DemoAgeSpan(DemoAge Age, int FromYear, int ToYear)
{
    /// <summary>第 08-6c 章：從第幾週結算起（輪替表的時代從那一年的第一週起）。</summary>
    public int FromWeek { get; init; } = DemoAges.FirstWeek(FromYear);

    /// <summary>第 08-6c 章：到第幾週結算為止（指定而不再輪替的時代＝<see cref="DemoAges.Forever"/>）。</summary>
    public int ToWeek { get; init; } = DemoAges.LastWeek(ToYear);

    /// <summary>第 08-6c 章：在世界法則視窗指定的（不是輪替到的）。</summary>
    public bool Manual { get; init; }
}

/// <summary>
/// 第 08-6c 章：世界法則視窗指定時代的紀錄——第 <see cref="AfterWeek"/> 週結算之後起，時代固定是 <see cref="Age"/>，
/// 直到下一筆紀錄；<see cref="Age"/> 是 null＝回到自動輪替（接回輪替表在那一週的時代）。
/// </summary>
public sealed record DemoAgeChange(int AfterWeek, DemoAge? Age);

/// <summary>
/// 第 08-6c 章：世界時代的輪替表。由歷史種子決定（THREAT 流的實體局部亂數，不推進計數器），不另存：
/// 同一個世界任何時候重算都相同，讀檔與重播驗證不需要額外資料。
/// </summary>
public static class DemoAges
{
    /// <summary>【TEMP】每個時代持續 30～60 年（第 08-108 章起不再使用，改成 <see cref="TempAgeYears"/>）。</summary>
    public const int TempMinYears = 30, TempMaxYears = 60;

    /// <summary>
    /// 【TEMP】第 08-108 章（使用者 2026-12-02：「固定每一百年才重新抽選一個時代，下一個時代可以重複」）：每個時代幾年。
    /// 抽到同一個時代就是延續（合成一段，例如兩百年的征服時代）。<see cref="TempMinYears"/>、<see cref="TempMaxYears"/> 不再使用。
    /// </summary>
    public const int TempAgeYears = 100;

    /// <summary>
    /// 【TEMP】烈日時代熱浪與野火的機率 ×2.5（第 08-108 章：時代拉長到一百年，原本 ×3）；黑暗時代地下城出現的機率 ×3、數量上限 ×2；混沌時代忠誠 −15。
    /// </summary>
    public const int TempSunFirePercent = 250, TempDarkDungeonPercent = 300, TempDarkDungeonTargetPercent = 200, TempChaosLoyalty = -15;

    /// <summary>
    /// 【TEMP】第 08-95 章魔物時代：最早第幾年才會輪到；地下城出現機率 ×3.5、數量上限 ×2.25；怪物戰力等級 +1；獸潮機率 ×2.5（見 <see cref="DemoMonsters.SwarmPercent"/>）。
    /// 第 08-108 章：時代拉長到一百年，原本 ×4、×2.5、×3。
    /// </summary>
    public const int TempMonsterFirstYear = 60, TempMonsterDungeonPercent = 350, TempMonsterDungeonTargetPercent = 225, TempMonsterLevels = 1;

    /// <summary>
    /// 【TEMP】第 08-98 章征服時代：最早第幾年才會輪到；地下城出現機率、數量上限、天災機率（含熱浪野火）各幾 %；食物來源 +幾 %；
    /// 士兵人數 +幾 %、等級 +1；宣戰機率幾 %；找礦範圍多幾格（獸潮減半、怪物繁衍減半見 <see cref="DemoMonsters.SwarmPercent"/> 與怪物的繁衍）。
    /// </summary>
    public const int TempConquestFirstYear = 80, TempConquestDungeonPercent = 50, TempConquestDisasterPercent = 50, TempConquestSourcePercent = 25,
        TempConquestSoldierPercent = 50, TempConquestWarPercent = 200, TempConquestOreRange = 1;

    /// <summary>
    /// 【TEMP】第 08-101 章（使用者 2026-11-30 同意：舊時代各加特色）：烈日時代農田 −幾 %、持有聖地的信仰狂熱 +幾；
    /// 霜雪時代遠征與獸潮行軍週數 ×幾 %、南北幾 % 的列海面結冰；混沌時代派系不滿累積到行動的週數 ×幾 %；
    /// 奇蹟時代立下事蹟時，幾格內另一個沒有英雄的聚落也出一位英雄（一個聚落同時只能有一位英雄，所以加在鄰近的聚落）。
    /// </summary>
    public const int TempSunFarmlandPercent = -15, TempSunHolyFervor = 15, TempFrostMarchPercent = 150, TempFrostIcePercent = 15, // 第 08-108 章：農田 −20%→−15%
        TempChaosDiscontentPercent = 50, TempMiracleHeroReach = 6;

    /// <summary>【TEMP】霜雪時代每個食物來源的產量 −20%（第 08-108 章：時代拉長到一百年，原本 −25%）；奇蹟時代研究 ×150%、士兵等級 +1。</summary>
    public const int TempFrostSourcePercent = -20, TempMiracleResearchPercent = 150, TempMiracleSoldierLevels = 1;

    private const string Namespace = "TEMP-AGE-v1";

    /// <summary>第 08-6c 章：指定而不再輪替的時代的結束年份與週次（永遠）。</summary>
    public const int Forever = int.MaxValue;

    /// <summary>第 <paramref name="year"/> 年的第一次週結算。</summary>
    internal static int FirstWeek(int year) => year >= Forever ? Forever : DemoObserverWorld.FirstWeekOfYear(Math.Max(1, year));

    /// <summary>第 <paramref name="year"/> 年的最後一次週結算。</summary>
    internal static int LastWeek(int year) => year >= Forever - 1 ? Forever : DemoObserverWorld.FirstWeekOfYear(year + 1) - 1;

    /// <summary>第 <paramref name="week"/> 週結算在第幾年。</summary>
    internal static int YearOfWeek(int week) => week >= Forever ? Forever : DemoSettlementHistory.YearOfDay(checked(Math.Max(1, week) * 7));

    private static ulong Draw(RngRegistry rng, int index, int k)
        => EntityLocalRandom.Create(rng, EntityId.From(1UL), RngStreams.Threat, Namespace).GetUInt64(checked((ulong)index * 4UL + (ulong)k));

    /// <summary>從第 1 年排到涵蓋 <paramref name="untilYear"/> 的那一段為止。第一段一定是希望時代；下一段從其他時代裡抽，不連續重複。</summary>
    public static IReadOnlyList<DemoAgeSpan> Schedule(RngRegistry rng, int untilYear)
    {
        ArgumentNullException.ThrowIfNull(rng);
        var spans = new List<DemoAgeSpan>();
        var all = Enum.GetValues<DemoAge>();
        var age = DemoAge.Hope;
        var from = 1;
        for (var index = 0; ; index++)
        {
            // 第 08-108 章：每一百年抽一次；抽到同一個時代就延續（合成一段）。
            if (spans.Count > 0 && spans[^1].Age == age)
                spans[^1] = new DemoAgeSpan(age, spans[^1].FromYear, from + TempAgeYears - 1);
            else
                spans.Add(new DemoAgeSpan(age, from, from + TempAgeYears - 1));
            from += TempAgeYears;
            // 第 08-95 章：魔物時代最早第 TempMonsterFirstYear 年才會輪到（開拓期不讓怪物壓垮人類）。
            // 第 08-98 章：征服時代最早第 TempConquestFirstYear 年（王國大多已經成立）。
            var options = all.Where(a => (a != DemoAge.Monster || from >= TempMonsterFirstYear)
                && (a != DemoAge.Conquest || from >= TempConquestFirstYear)).ToArray();
            var next = options[(int)(Draw(rng, index, 1) % (ulong)options.Length)];
            // 算到 untilYear 為止；最後一段如果下一個百年還是同一個時代，要先接上，時代的結束年才對（征服時代的期限要用）。
            if (from > untilYear && next != age)
                break;
            age = next;
        }
        return spans;
    }

    /// <summary>第 <paramref name="year"/> 年的世界時代。</summary>
    public static DemoAge At(RngRegistry rng, int year) => Schedule(rng, Math.Max(1, year))[^1].Age;

    /// <summary>第 <paramref name="week"/> 週結算時的世界時代。</summary>
    public static DemoAge AtWeek(RngRegistry rng, int week) => At(rng, DemoSettlementHistory.YearOfDay(checked(Math.Max(1, week) * 7)));

    /// <summary>第 08-6c 章：套用世界法則視窗的指定之後，第 <paramref name="week"/> 週結算時的世界時代。</summary>
    public static DemoAge AtWeek(RngRegistry rng, IReadOnlyList<DemoAgeChange> changes, int week)
    {
        ArgumentNullException.ThrowIfNull(changes);
        for (var i = changes.Count - 1; i >= 0; i--)
            if (changes[i].AfterWeek < week)
                return changes[i].Age ?? AtWeek(rng, week);
        return AtWeek(rng, week);
    }

    /// <summary>
    /// 第 08-6c 章：套用世界法則視窗的指定之後，從第 1 年排到涵蓋第 <paramref name="untilWeek"/> 週的那一段為止。
    /// 指定的時代從指定後的下一週起，一直持續到改回自動輪替；改回之後接回輪替表在那一週的時代。相鄰的同一個時代合成一段。
    /// 還沒生效的指定（下一週才開始）不列；目前這一段因此在本週結束。
    /// </summary>
    public static IReadOnlyList<DemoAgeSpan> Schedule(RngRegistry rng, IReadOnlyList<DemoAgeChange> changes, int untilWeek)
    {
        ArgumentNullException.ThrowIfNull(rng);
        ArgumentNullException.ThrowIfNull(changes);
        untilWeek = Math.Max(1, untilWeek);
        if (changes.Count == 0)
            return Schedule(rng, YearOfWeek(untilWeek));
        var spans = new List<DemoAgeSpan>();
        void Add(DemoAge age, int from, int to, bool manual)
        {
            if (from > to || from > untilWeek)
                return;
            if (spans.Count > 0 && spans[^1].Age == age)
                spans[^1] = spans[^1] with { ToYear = YearOfWeek(to), ToWeek = to };
            else
                spans.Add(new DemoAgeSpan(age, YearOfWeek(from), YearOfWeek(to)) { FromWeek = from, ToWeek = to, Manual = manual });
        }
        DemoAge? setting = null;
        var start = 1;
        for (var i = 0; i <= changes.Count; i++)
        {
            var end = i < changes.Count ? changes[i].AfterWeek : Forever;
            if (setting is { } fixedAge)
                Add(fixedAge, start, end, true);
            else if (start <= Math.Min(end, untilWeek))
                foreach (var s in Schedule(rng, YearOfWeek(Math.Min(end, untilWeek))))
                    Add(s.Age, Math.Max(s.FromWeek, start), Math.Min(s.ToWeek, end), false);
            if (i == changes.Count)
                break;
            setting = changes[i].Age;
            start = changes[i].AfterWeek + 1;
        }
        return spans;
    }

    public static string Name(DemoAge age) => age switch
    {
        DemoAge.Sun => "烈日時代",
        DemoAge.Dark => "黑暗時代",
        DemoAge.Chaos => "混沌時代",
        DemoAge.Frost => "霜雪時代",
        DemoAge.Miracle => "奇蹟時代",
        DemoAge.Monster => "魔物時代",
        DemoAge.Conquest => "征服時代",
        _ => "希望時代"
    };

    /// <summary>這個時代改變了什麼（玩家看得懂的一句）。</summary>
    public static string Description(DemoAge age) => age switch
    {
        DemoAge.Sun => "烈日當空，熱浪與野火頻仍，田地減產，朝聖者湧向聖地",
        DemoAge.Dark => "長夜降臨，地下城接連出現，怪物繁衍加快",
        DemoAge.Chaos => "人心浮動，下級的不滿加倍放大，叛亂與內戰頻起",
        DemoAge.Frost => "寒冬漫長，收成減少，行軍遲緩，南北的海面結冰",
        DemoAge.Miracle => "靈光遍地，學問與英雄輩出",
        DemoAge.Monster => "魔物橫行，地下城四處湧現，怪物更強、獸潮不斷，最大的地下城會建立魔王國",
        DemoAge.Conquest => "群雄逐鹿，國力大增、戰火四起，下級少有怨言，時代結束前必有一國一統天下",
        _ => "風調雨順，萬物滋長"
    };

    /// <summary>熱浪、野火機率的倍率（百分比）。</summary>
    public static int FirePercent(DemoAge age) => age switch
    {
        DemoAge.Sun => TempSunFirePercent,
        DemoAge.Conquest => TempConquestDisasterPercent, // 第 08-98 章
        _ => 100
    };

    /// <summary>第 08-98 章：天災機率的倍率（%；征服時代減半）。</summary>
    public static int DisasterPercent(DemoAge age) => age == DemoAge.Conquest ? TempConquestDisasterPercent : 100;

    /// <summary>第 08-98 章：士兵人數加幾 %（征服時代 +50%）。</summary>
    public static int SoldierPercent(DemoAge age) => age == DemoAge.Conquest ? TempConquestSoldierPercent : 0;

    /// <summary>第 08-98 章：宣戰機率的倍率（%；征服時代加倍）。</summary>
    public static int WarPercent(DemoAge age) => age == DemoAge.Conquest ? TempConquestWarPercent : 100;

    /// <summary>第 08-98 章：找礦範圍多幾格（征服時代 +1）。</summary>
    public static int OreRange(DemoAge age) => age == DemoAge.Conquest ? TempConquestOreRange : 0;

    /// <summary>
    /// 第 12-2j 章：第 <paramref name="after"/> 週之後到第 <paramref name="until"/> 週（含）之間，有幾週是 <paramref name="age"/>
    /// （依時代輪替表與世界法則視窗的指定；與 <see cref="AtWeek(RngRegistry, IReadOnlyList{DemoAgeChange}, int)"/> 一致）。
    /// </summary>
    public static int WeeksIn(RngRegistry rng, IReadOnlyList<DemoAgeChange> changes, DemoAge age, int after, int until)
    {
        ArgumentNullException.ThrowIfNull(rng);
        ArgumentNullException.ThrowIfNull(changes);
        if (until <= after)
            return 0;
        var spans = Schedule(rng, changes, until);
        var total = 0;
        for (var i = 0; i < spans.Count; i++)
        {
            if (spans[i].Age != age)
                continue;
            var start = Math.Max(after + 1, spans[i].FromWeek);
            var end = Math.Min(until, spans[i].ToWeek);
            if (end >= start)
                total += end - start + 1;
        }
        return total;
    }

    /// <summary>地下城出現機率的倍率（百分比）。</summary>
    public static int DungeonPercent(DemoAge age) => age switch
    {
        DemoAge.Dark => TempDarkDungeonPercent,
        DemoAge.Monster => TempMonsterDungeonPercent, // 第 08-95 章
        DemoAge.Conquest => TempConquestDungeonPercent, // 第 08-98 章
        _ => 100
    };

    /// <summary>地下城數量上限的倍率（百分比）。</summary>
    public static int DungeonTargetPercent(DemoAge age) => age switch
    {
        DemoAge.Dark => TempDarkDungeonTargetPercent,
        DemoAge.Monster => TempMonsterDungeonTargetPercent, // 第 08-95 章
        DemoAge.Conquest => TempConquestDungeonPercent, // 第 08-98 章
        _ => 100
    };

    /// <summary>第 08-95 章：怪物戰力等級加幾級（魔物時代 +1）。</summary>
    public static int MonsterLevels(DemoAge? age) => age == DemoAge.Monster ? TempMonsterLevels : 0;

    /// <summary>忠誠度的加減。</summary>
    public static int Loyalty(DemoAge age) => age == DemoAge.Chaos ? TempChaosLoyalty : 0;

    /// <summary>
    /// 【TEMP】第 08-106 章（使用者 2026-12-02：時代當作標籤調整數值；「征服時代國家的忠誠度高，各種扣分都會 −75%，混亂時代忠誠度扣分 +50%」）：
    /// 忠誠度的各項扣分乘幾 %（時代本身的加減不算在內）。
    /// </summary>
    public const int TempConquestPenaltyPercent = 25, TempChaosPenaltyPercent = 150;

    /// <summary>第 08-106 章：忠誠度的各項扣分乘幾 %（征服時代 25、混沌時代 150、其他 100）。</summary>
    public static int LoyaltyPenaltyPercent(DemoAge? age) => age switch
    {
        DemoAge.Conquest => TempConquestPenaltyPercent,
        DemoAge.Chaos => TempChaosPenaltyPercent,
        _ => 100
    };

    /// <summary>食物來源產量的加減（%；與技術、熱浪等其他修正相加）。</summary>
    public static long SourcePercent(DemoAge age) => age switch
    {
        DemoAge.Frost => TempFrostSourcePercent,
        DemoAge.Conquest => TempConquestSourcePercent, // 第 08-98 章
        _ => 0
    };

    /// <summary>第 08-101 章：某一種食物來源的產量加減（烈日時代農田另外減產）。</summary>
    public static long SourcePercent(DemoAge age, DemoCatchmentSourceKind kind)
        => SourcePercent(age) + (age == DemoAge.Sun && kind == DemoCatchmentSourceKind.Farmland ? TempSunFarmlandPercent : 0);

    /// <summary>第 08-101 章：持有聖地的信仰狂熱度加多少（烈日時代朝聖的人多）。</summary>
    public static int HolyFervor(DemoAge? age) => age == DemoAge.Sun ? TempSunHolyFervor : 0;

    /// <summary>第 08-101 章：遠征、獸潮行軍要幾週（霜雪時代慢一半，無條件進位）。</summary>
    public static int MarchWeeks(DemoAge? age, int weeks) => age == DemoAge.Frost ? Math.Max(weeks, (weeks * TempFrostMarchPercent + 99) / 100) : weeks;

    /// <summary>第 08-101 章：霜雪時代南北各幾列海面結冰（其他時代 0）。</summary>
    public static int IceRows(DemoAge? age, int rows) => age == DemoAge.Frost ? Math.Max(1, rows * TempFrostIcePercent / 100) : 0;

    /// <summary>第 08-101 章：結冰的海（南北兩端 <see cref="IceRows"/> 列裡的海格）。</summary>
    public static IReadOnlySet<DemoCellRef> Ice(DemoAge? age, DemoHexWorld map)
    {
        ArgumentNullException.ThrowIfNull(map);
        var rows = IceRows(age, map.Rows);
        var ice = new HashSet<DemoCellRef>();
        if (rows <= 0)
            return ice;
        for (var r = 0; r < map.Rows; r++)
        {
            if (r >= rows && r < map.Rows - rows)
                continue;
            for (var c = 0; c < map.Columns; c++)
                if (map.GetCell(c, r) is { Terrain: DemoTerrain.Water, Sea: true })
                    ice.Add(new DemoCellRef(c, r));
        }
        return ice;
    }

    /// <summary>第 08-101 章：派系的不滿累積幾週就行動（混沌時代減半）。</summary>
    public static int DiscontentWeeks(DemoAge? age, int weeks) => age == DemoAge.Chaos ? Math.Max(1, weeks * TempChaosDiscontentPercent / 100) : weeks;

    /// <summary>第 08-101 章：立下事蹟時，幾格內另一個聚落也受激勵出一位英雄（奇蹟時代 6 格；其他時代 0＝沒有）。</summary>
    public static int HeroReach(DemoAge? age) => age == DemoAge.Miracle ? TempMiracleHeroReach : 0;

    /// <summary>研究速度（%）。</summary>
    public static int ResearchPercent(DemoAge age) => age == DemoAge.Miracle ? TempMiracleResearchPercent : 100;

    /// <summary>士兵多幾級。</summary>
    public static int SoldierLevels(DemoAge age) => age is DemoAge.Miracle or DemoAge.Conquest ? TempMiracleSoldierLevels : 0; // 第 08-98 章：征服時代也 +1
}
