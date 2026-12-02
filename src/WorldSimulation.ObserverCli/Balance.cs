using System.Globalization;
using System.Text;
using WorldSimulation.Core.World;
using WorldSimulation.Core.World.Demo;

namespace WorldSimulation.ObserverCli;

/// <summary>
/// 第 12-2h 章：人類與怪物的消長（使用者 2026-11-18：雙方勢均力敵、輪流佔上風）。普通世界（人類採集）每 10 年取一次，
/// 每個種子印一行：人口、出生、怪物害死的人、有人聚落、城鎮與城市、最大聚落的人口、遺跡（第 12-2i 章：重建過的不算）、在遺跡上重建、獸潮次數與攻破、
/// 殺死的怪物、殺光的地下城、活著的地下城與怪物數、時代。只讀世界，不改規則；給調整獸潮、襲擊與討伐的數值用。
/// 第 08-93 章：另外記戰爭、征服、聖地之戰，活著的信仰、聖地數與聖地易手（第 08-82 章的稀少聖地）；地圖可選玩家的四種大小。
/// 用法：--balance [--seeds a,b,c] [--years 100] [--map wide|large|vast|huge|small|medium] [--age monster:60-90]
/// 第 08-96 章：--age 時代:a-b＝第 a 年底起指定這個時代、第 b 年底回到自動輪替（monster＝魔物時代看魔王國；第 08-98 章 conquest＝征服時代看大一統）。
/// 舊的 --monster-age a-b 等於 --age monster:a-b。
/// </summary>
public static class Balance
{
    private const string Usage = "用法：--balance [--seeds a,b,c] [--years 1～1000] [--map wide|large|vast|huge|small|medium] [--age 時代:起-迄]";

    public static int Run(IReadOnlyList<string> args, TextWriter output, int daysPerYear)
    {
        var seeds = new List<ulong> { 1, 2, 3, 4, 5 };
        var years = 100;
        var size = DemoMapSize.Small;
        (DemoAge Age, int From, int To)? monster = null;
        if (args.Count % 2 != 0)
        {
            output.WriteLine(Usage);
            return 2;
        }
        for (var i = 0; i + 1 < args.Count; i += 2)
        {
            if (args[i] == "--seeds" && TryParseSeeds(args[i + 1], out var list))
                seeds = list;
            else if (args[i] == "--years" && int.TryParse(args[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out var y) && y is >= 1 and <= 1000)
                years = y;
            else if (args[i] == "--map" && Enum.TryParse<DemoMapSize>(args[i + 1], ignoreCase: true, out var m) && Enum.IsDefined(m))
                size = m;
            else if ((args[i] == "--age" || args[i] == "--monster-age")
                && (args[i] == "--age" ? args[i + 1] : "monster:" + args[i + 1]).Split(':') is [var named, var range]
                && Enum.TryParse<DemoAge>(named, ignoreCase: true, out var forced) && Enum.IsDefined(forced)
                && range.Split('-') is [var a, var b]
                && int.TryParse(a, NumberStyles.None, CultureInfo.InvariantCulture, out var from)
                && int.TryParse(b, NumberStyles.None, CultureInfo.InvariantCulture, out var to) && from >= 1 && to > from)
                monster = (forced, from, to); // 第 08-96、08-98 章
            else
            {
                output.WriteLine(Usage);
                return 2;
            }
        }
        foreach (var seed in seeds)
            output.WriteLine(Line(seed, years, size, daysPerYear, monster));
        return 0;
    }

    /// <summary>一個種子跑完，回傳一行（每一欄是每 10 年的數字，以空格分隔）；小地圖另外存讀檔一次。</summary>
    public static string Line(ulong seed, int years, DemoMapSize size, int daysPerYear, (DemoAge Age, int From, int To)? monster = null)
    {
        var world = new DemoObserverWorld(WorldRecipe.ForSeeds(seed, null, size), DemoWeeklyTempConfig.LivingForagingSample);
        var tracker = new BalanceTracker();
        for (var year = 1; year <= years; year++)
        {
            for (var d = 0; d < daysPerYear; d++)
                world.AdvanceOneDay();
            tracker.ObserveYearEnd(world, year, year == years);
            if (monster is { } span && year == span.From)
                world.AgeSetting = span.Age; // 第 08-96 章：指定時代
            else if (monster is { } end && year == end.To)
                world.AgeSetting = null;
        }
        var text = new StringBuilder(tracker.Line(seed, size));
        if (monster is { } m)
            text.Append(CultureInfo.InvariantCulture, $"｜{DemoAges.Name(m.Age)} {m.From + 1}～{m.To} 年（指定）");
        // 第 12-2i 章：小地圖跑完再存讀檔一次（遺跡上重建的聚落也要讀得回來）。
        if (size is DemoMapSize.Small or DemoMapSize.Wide) // 第 08-93 章：玩家的小地圖也存讀檔一次
        {
            try
            {
                var json = world.ExportTempSave();
                text.Append(DemoObserverWorld.ImportTempSave(json).ExportTempSave() == json ? "｜存讀檔 一致" : "｜存讀檔 不一致");
            }
            catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException or ArgumentException)
            {
                text.Append("｜存讀檔 失敗：").Append(ex.Message);
            }
        }
        return text.ToString();
    }

    private static bool TryParseSeeds(string text, out List<ulong> seeds)
    {
        seeds = new List<ulong>();
        foreach (var part in text.Split(','))
        {
            if (!ulong.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var s))
                return false;
            seeds.Add(s);
        }
        return seeds.Count > 0;
    }
}

/// <summary>
/// 第 12-2h 章：逐年觀察世界、每 10 年取一次人類與怪物的消長（<see cref="Balance"/> 與文字史書共用；只讀世界）。
/// </summary>
public sealed class BalanceTracker
{
    /// <summary>每幾年取一次。</summary>
    public const int StepYears = 10;

    private sealed class Step
    {
        public long Population, Births, MonsterDeaths, WarDeaths, Slain, Largest, Tax, Trade;
        public int Living, Ruins, Rebuilt, Swarms, Overruns, Cleared, Lairs, Monsters, Towns, Cities, Capitals, Kingdoms;
        public int Wars, Conquests, HolyWars, Faiths, HolySites, HolySwaps; // 第 08-93 章
        public int Freed, Lapsed; // 第 08-104 章：脫離上級獨立（叛亂、請願、上級沒落）的次數，其中上級沒落的
        public int Vassals, Disloyal; // 第 08-104 章：下級幾個、其中忠誠度是負的幾個
        public string Grievances = ""; // 第 08-104 章：不忠的下級最常見的扣分因素（前 4 項：幾個下級有）
        public int DemonRose, DemonFell, DemonOccupied; // 第 08-96 章
        public int Lead, Empires, EmpireFalls, Submitted; // 第 08-98 章：最大勢力的國土 %、稱帝、帝國崩潰、天下歸心的歸附
        public int Fortune = -1; // 第 08-107 章：十年末帝國的國運（沒有帝國＝−1）
        public string Crown = "", CityFacilities = "";
        public char Age;
    }

    private readonly List<Step> _steps = new();
    private Step _current = new();
    private int _lastWeek;
    private readonly Dictionary<int, int> _empireSince = new(); // 第 08-107 章：還在的帝國從第幾年開始
    private readonly List<string> _empires = new(); // 第 08-107 章：崩了的帝國「起～迄」年

    /// <summary>每年年底呼叫一次；<paramref name="last"/>＝最後一年（不滿 10 年也取一次）。</summary>
    public void ObserveYearEnd(DemoObserverWorld world, int year, bool last)
    {
        ArgumentNullException.ThrowIfNull(world);
        foreach (var week in world.WeekReports().Where(w => w.Week > _lastWeek))
        {
            _current.Births += week.Settlements.Sum(l => l.Births);
            _current.Tax += week.Settlements.Sum(l => l.FoodTaxReceived); // 第 08-23 章：糧稅與貿易（每 10 年合計，千為單位）
            _current.Trade += week.Settlements.Sum(l => l.FoodTradeIn);
            foreach (var e in week.Events)
            {
                if (e.Count > 0 && DemoSaga.DeathCause(e.Kind) == "戰火")
                    _current.WarDeaths += e.Count; // 第 08-22i 章：戰火的死亡
                switch (e.Kind)
                {
                    case DemoSettlementEventKind.MonsterRaid or DemoSettlementEventKind.MonsterHunt:
                        _current.MonsterDeaths += e.Count;
                        break;
                    case DemoSettlementEventKind.MonsterSwarm:
                        _current.MonsterDeaths += e.Count;
                        _current.Swarms++;
                        if (e.Cause.Contains("攻破", StringComparison.Ordinal))
                            _current.Overruns++;
                        break;
                    case DemoSettlementEventKind.MonsterSlain:
                        _current.Slain += DemoMonsters.DecodeKills(e.Count).Kills;
                        break;
                    case DemoSettlementEventKind.DungeonCleared:
                        _current.Cleared++;
                        break;
                    case DemoSettlementEventKind.WarDeclared: // 第 08-93 章
                        _current.Wars++;
                        if (e.Cause.Contains("奪回聖地", StringComparison.Ordinal))
                            _current.HolyWars++;
                        break;
                    case DemoSettlementEventKind.Conquered:
                        _current.Conquests++;
                        break;
                    case DemoSettlementEventKind.Independence: // 第 08-104 章：大勢力為什麼長不大
                        _current.Freed++;
                        if (e.Cause.Contains("自然獨立", StringComparison.Ordinal))
                            _current.Lapsed++;
                        break;
                    case DemoSettlementEventKind.DemonRealmRose: // 第 08-96 章
                        _current.DemonRose++;
                        break;
                    case DemoSettlementEventKind.DemonRealmFell:
                        _current.DemonFell++;
                        break;
                    case DemoSettlementEventKind.DemonOccupied:
                        _current.DemonOccupied++;
                        break;
                    case DemoSettlementEventKind.EmpireProclaimed: // 第 08-98 章
                        _current.Empires++;
                        _empireSince[e.SettlementId] = year;
                        break;
                    case DemoSettlementEventKind.EmpireFell:
                        _current.EmpireFalls++;
                        if (_empireSince.Remove(e.SettlementId, out var since)) // 第 08-107 章：帝國撐了幾年
                            _empires.Add(string.Create(CultureInfo.InvariantCulture, $"{since}～{year}"));
                        break;
                    case DemoSettlementEventKind.VassalJoined when e.Cause.Contains("歸附霸主", StringComparison.Ordinal) || e.Cause.Contains("天下歸一", StringComparison.Ordinal):
                        _current.Submitted++;
                        break;
                    case DemoSettlementEventKind.FaithConverted when e.Cause.StartsWith("聖地易手", StringComparison.Ordinal):
                        _current.HolySwaps++;
                        break;
                    case DemoSettlementEventKind.SettlementFounded when world.Sites.RebuiltOn(e.SettlementId) is not null:
                        _current.Rebuilt++; // 第 12-2i 章：在遺跡上重建
                        break;
                }
            }
            _lastWeek = week.Week;
        }
        if (year % StepYears != 0 && !last)
            return;
        _current.Population = world.WorldPopulation;
        var living = world.Sites.Settlements.Where(s => !s.IsRuin && world.SettlementPopulation(s.Id) > 0).ToList();
        _current.Living = living.Count;
        // 文明發展：城鎮、城市以上幾個，最大的聚落幾人。
        _current.Towns = living.Count(s => world.ChronicleOf(s.Id).Tier >= DemoSettlementTier.Town);
        _current.Cities = living.Count(s => world.ChronicleOf(s.Id).Tier >= DemoSettlementTier.City);
        // 第 08-24 章：首都幾個、通往王權的技術與城市級設施各有幾個聚落會。
        _current.Capitals = living.Count(s => world.ChronicleOf(s.Id).Tier >= DemoSettlementTier.Capital);
        _current.Kingdoms = world.KingdomHeads().Count;
        string Knowing(params string[] techs) => string.Join('/', techs.Select(t => living.Count(s => world.Knowledge.Knows(s.Id, DemoTechnology.Of(t))))
            .Select(n => n.ToString(CultureInfo.InvariantCulture)));
        _current.Crown = Knowing("TECH_CODIFIED_LAW", "TECH_HEREDITARY_NOBILITY", "TECH_TAXATION", DemoSettlementHistory.CapitalTechId);
        _current.CityFacilities = Knowing(DemoSettlementHistory.FacilitiesOf(DemoSettlementTier.City).Select(f => f.TechId!).ToArray());
        _current.Largest = living.Count == 0 ? 0 : living.Max(s => world.SettlementPopulation(s.Id));
        _current.Ruins = world.Sites.Settlements.Count(world.Sites.IsStandingRuin);
        var nests = world.MonsterNests(world.CommittedWeeks);
        _current.Lairs = nests.Count(n => !n.Dormant && n.Monsters > 0);
        _current.Monsters = nests.Where(n => !n.Dormant).Sum(n => n.Monsters);
        _current.Age = DemoAges.Name(world.Age)[0];
        var lands = world.RealmLands(); // 第 08-98 章：最大勢力佔全世界土地幾 %
        _current.Lead = DemoUnification.Hegemon(lands) is { } top ? DemoUnification.SharePercent(lands, top) : 0;
        // 第 08-104 章：下級的忠誠度——幾個是負的、它們最常見的扣分因素（大勢力為什麼一邊擴張一邊有人獨立）。
        var loyalty = living.Select(s => world.LoyaltyFactors(s.Id)).Where(f => f.Count > 0).ToList();
        var disloyal = loyalty.Where(f => f.Sum(x => x.Value) < 0).ToList();
        _current.Vassals = loyalty.Count;
        _current.Disloyal = disloyal.Count;
        static string Kind(string text) => new string(text.Where(c => !char.IsDigit(c) && c != ' ').ToArray());
        _current.Grievances = string.Join(',', disloyal.SelectMany(f => f.Where(x => x.Value < 0).Select(x => Kind(x.Text)).Distinct())
            .GroupBy(k => k).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal).Take(4)
            .Select(g => string.Create(CultureInfo.InvariantCulture, $"{g.Key}{g.Count()}")));
        _current.Fortune = world.Realms().EmpireHead is null ? -1 : world.Realms().EmpireFortune; // 第 08-107 章
        var faiths = world.Culture.Faith.Faiths.Where(f => f.ExtinctWeek == 0).ToList(); // 第 08-93 章
        _current.Faiths = faiths.Count;
        _current.HolySites = faiths.Select(f => f.HolySite).Distinct().Count();
        _steps.Add(_current);
        _current = new Step();
    }

    /// <summary>一行：每一欄是每 10 年的數字，以空格分隔。</summary>
    public string Line(ulong seed, DemoMapSize size)
    {
        string Row(string title, Func<Step, string> cell) => $"{title} {string.Join(' ', _steps.Select(cell))}";
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"種子 {seed}（{DemoMapSizes.Name(size)}）｜");
        text.AppendJoin('｜', new[]
        {
            Row("人口", s => s.Population.ToString(CultureInfo.InvariantCulture)),
            Row("出生", s => s.Births.ToString(CultureInfo.InvariantCulture)),
            Row("怪物害死", s => s.MonsterDeaths.ToString(CultureInfo.InvariantCulture)),
            Row("戰死", s => s.WarDeaths.ToString(CultureInfo.InvariantCulture)),
            Row("聚落", s => s.Living.ToString(CultureInfo.InvariantCulture)),
            Row("鎮/城/都/國", s => string.Create(CultureInfo.InvariantCulture, $"{s.Towns}/{s.Cities}/{s.Capitals}/{s.Kingdoms}")),
            Row("法/世/稅/王", s => s.Crown),
            Row("堡/殿/書/醫", s => s.CityFacilities),
            Row("最大", s => s.Largest.ToString(CultureInfo.InvariantCulture)),
            Row("稅/貿(千)", s => string.Create(CultureInfo.InvariantCulture, $"{s.Tax / 1000}/{s.Trade / 1000}")),
            Row("遺跡", s => s.Ruins.ToString(CultureInfo.InvariantCulture)),
            Row("重建", s => s.Rebuilt.ToString(CultureInfo.InvariantCulture)),
            Row("獸潮/攻破", s => string.Create(CultureInfo.InvariantCulture, $"{s.Swarms}/{s.Overruns}")),
            Row("殺怪", s => s.Slain.ToString(CultureInfo.InvariantCulture)),
            Row("殺光", s => s.Cleared.ToString(CultureInfo.InvariantCulture)),
            Row("巢/怪", s => string.Create(CultureInfo.InvariantCulture, $"{s.Lairs}/{s.Monsters}")),
            Row("戰/征/聖戰", s => string.Create(CultureInfo.InvariantCulture, $"{s.Wars}/{s.Conquests}/{s.HolyWars}")), // 第 08-93 章
            Row("獨立/沒落", s => string.Create(CultureInfo.InvariantCulture, $"{s.Freed}/{s.Lapsed}")), // 第 08-104 章
            Row("下級/不忠", s => string.Create(CultureInfo.InvariantCulture, $"{s.Vassals}/{s.Disloyal}")), // 第 08-104 章
            Row("國運", s => s.Fortune < 0 ? "-" : s.Fortune.ToString(CultureInfo.InvariantCulture)), // 第 08-107 章
            $"帝國（稱帝～崩，年）{string.Join(',', _empires.Concat(_empireSince.Values.Select(y => string.Create(CultureInfo.InvariantCulture, $"{y}～"))))}",
            $"不忠原因（第 {_steps.Count * 10} 年）{(_steps.Count == 0 ? "" : _steps[^1].Grievances)}",
            Row("信仰/聖地/易手", s => string.Create(CultureInfo.InvariantCulture, $"{s.Faiths}/{s.HolySites}/{s.HolySwaps}")),
            Row("魔王/滅/佔", s => string.Create(CultureInfo.InvariantCulture, $"{s.DemonRose}/{s.DemonFell}/{s.DemonOccupied}")), // 第 08-96 章
            Row("最大%/歸附/稱帝/崩", s => string.Create(CultureInfo.InvariantCulture, $"{s.Lead}/{s.Submitted}/{s.Empires}/{s.EmpireFalls}")), // 第 08-98 章
            Row("時代", s => s.Age.ToString()) // 第 08-97 章：紀元拿掉了
        });
        return text.ToString();
    }
}
