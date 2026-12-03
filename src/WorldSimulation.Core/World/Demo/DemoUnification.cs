namespace WorldSimulation.Core.World.Demo;

/// <summary>
/// 第 08-98 章【TEMP 規則】征服時代的霸主與大一統（使用者 2026-11-30：時代最後一定會出現大一統的帝國，至少統治 80% 的土地；提案通過）。
/// <list type="number">
/// <item>土地＝有人聚落的勢力範圍格數（荒野、怪物的地不算；附庸的地算上級的）。土地最多的勢力是<b>霸主</b>（每週重算，霸主被滅就換人）。</item>
/// <item>霸主：交戰造成的死傷 ×<see cref="TempHegemonBattlePercent"/>%、兵力只要跟對方一樣就出兵、對方兵力差 <see cref="TempHegemonSurrenderPercent"/>% 就不戰而降。</item>
/// <item><b>天下歸心</b>：時代結束前 <see cref="TempFinalYears"/> 年起，霸主每年還不到 <see cref="TempTargetPercent"/>% 的土地，
///   離它最近（同距離土地少的先）的獨立勢力就歸附。第 08-98a 章：每年至少一個，直到當年的進度（剩 n 年＝目標的 (10−n)/10）——
///   大地圖勢力多，原本大半要在最後 13 週一口氣歸附，改成逐年追上。</item>
/// <item><b>一統</b>：時代最後 <see cref="TempFinalWeeks"/> 週還不到，剩下的勢力從近到遠依序歸附，直到 <see cref="TempTargetPercent"/>%——保證一定出現。
///   世界法則指定、不再輪替的征服時代以 <see cref="TempManualYears"/> 年為期。</item>
/// <item>霸主一到 <see cref="TempTargetPercent"/>% 就稱帝：「某某帝國」（史書的世界大事）。之後不再保護：帝國的頭被併、亡國，或土地掉到
///   <see cref="TempEmpireKeepPercent"/>% 以下就分崩離析（繼位內戰、獨立、混沌時代都可能讓它分裂）。</item>
/// </list>
/// 參考：CK3 的霸權（帝國之上的一級，要統一廣大地區才建得起來）與中國的王朝循環（統一、鼎盛、衰落、崩潰）；文明帝國 VII 每個時代的尾聲都有固定的高潮（危機）。
/// </summary>
public static class DemoUnification
{
    /// <summary>【TEMP】一統要幾 % 的土地；最後幾年天下歸心；最後幾週強制歸附；指定的征服時代幾年為期；霸主交戰死傷倍率；霸主出兵的兵力要求；霸主逼降的兵力倍數；帝國保住幾 %。</summary>
    public const int TempTargetPercent = 80, TempFinalYears = 10, TempFinalWeeks = 13, TempManualYears = 30, TempHegemonBattlePercent = 120,
        TempHegemonNeedPercent = 100, TempHegemonSurrenderPercent = 300, TempEmpireKeepPercent = 50;

    private const int WeeksPerYear = 52;

    /// <summary>
    /// 【TEMP】第 08-107 章（使用者 2026-12-02 同意：帝國國運——有的帝國時代一結束就崩，有的撐過好幾個時代、幾百年）：
    /// 稱帝時的國運（時代將盡才勉強一統＝下限，離時代結束還有 <see cref="TempFinalYears"/> 年以上就一統＝上限）；
    /// 每年的變動：歲月消磨、皇帝公正、皇帝身負天命、皇帝暴虐、新君即位、國土每增減 1%；國運到幾以上帝國穩住（下級扣分只剩 25%）。
    /// </summary>
    public const int TempFortuneMax = 100, TempFortuneFloor = 40, TempFortuneDecay = -1, TempFortuneJust = 3, TempFortuneChosen = 3,
        TempFortuneCruel = -3, TempFortuneNewReign = -15, TempFortunePerShare = 1, TempFortuneSteady = 50, TempFortuneLoyaltyPercent = 80,
        TempFortunePeak = 75, // 第 08-107a 章：盛極而衰——國運高於這個才有歲月消磨
        TempFortuneHeir = -5, TempFortunePeace = 1; // 第 08-107b 章：同一王朝傳位只扣這麼多（篡位照舊 TempFortuneNewReign）；太平的一年回升

    /// <summary>
    /// 第 08-107 章：帝國的下級另外加的忠誠「帝國國運」＝國運 × <see cref="TempFortuneLoyaltyPercent"/>%（國運 100＝+80）。
    /// 第 08-107a 章：一半→八成——國運 60 時遠方舊王國（扣分 −120 以上）還是不忠，帝國在國運 60 上下就開始崩。
    /// 只乘倍率不夠：離都城遠、文化不同的舊王國扣分疊到 −100 以上，乘 25% 還是不忠，征服時代一結束 2～7 年就崩。
    /// </summary>
    public static int FortuneLoyalty(int fortune) => Math.Clamp(fortune, 0, TempFortuneMax) * TempFortuneLoyaltyPercent / 100;

    /// <summary>第 08-107 章：國運事件的人數欄＝國運 ×1000＋國土 %。</summary>
    public static long PackFortune(int fortune, int share) => fortune * 1000L + Math.Clamp(share, 0, 100);

    /// <summary>第 08-107 章：從國運事件的人數欄讀出國運與國土 %。</summary>
    public static (int Fortune, int Share) UnpackFortune(long count) => ((int)(count / 1000), (int)(count % 1000));

    /// <summary>第 08-107 章：國運的說法（鼎盛 75 以上、穩固 50 以上、動搖 25 以上、衰微）。</summary>
    public static string FortuneTier(int fortune) => fortune >= 75 ? "鼎盛" : fortune >= 50 ? "穩固" : fortune >= 25 ? "動搖" : "衰微";

    /// <summary>第 08-107 章：稱帝時的國運——離時代結束還有幾週就一統（越早越高；最後 13 週強制歸一＝<see cref="TempFortuneFloor"/>）。</summary>
    public static int StartFortune(int weeksBeforeDeadline)
        => TempFortuneFloor + (TempFortuneMax - TempFortuneFloor) * Math.Clamp(weeksBeforeDeadline, 0, TempFinalYears * WeeksPerYear) / (TempFinalYears * WeeksPerYear);

    /// <summary>
    /// 第 08-107 章：帝國下級的忠誠扣分乘幾 %——國運 <see cref="TempFortuneSteady"/> 以上＝25%（跟征服時代一樣，帝國穩住）；
    /// 以下越低越接近 100%（國運 0＝跟平常一樣）。第一版照國運直線換算，國運 70 時扣分還有 47%，時代一結束 3～7 年就崩，改成鼎盛、穩固都撐得住。
    /// </summary>
    public static int PenaltyPercent(int fortune)
        => fortune >= TempFortuneSteady ? 25 : 100 - 75 * Math.Clamp(fortune, 0, TempFortuneSteady) / TempFortuneSteady;

    /// <summary>
    /// 第 08-107 章：一年的國運變動（各項與數值；<paramref name="newReign"/>＝這一年換了皇帝）。
    /// 第 08-107a 章：盛極而衰——只有國運高於 <see cref="TempFortunePeak"/>（鼎盛）才有歲月消磨；穩固的帝國不會自己變弱，
    /// 要靠換皇帝、暴君、丟地才會動搖（三百年長跑：每年都消磨時，時代結束後多數只撐 8～21 年，沒有撐上百年的）。
    /// </summary>
    /// <remarks>
    /// 第 08-107b 章（使用者 2026-12-03：「照你推薦的繼續製作」）：同一王朝傳位只 −5，篡位、改朝換代才 −15；
    /// 國運不到鼎盛時，沒有叛亂、內戰也沒丟地的一年「天下太平」+1（三百年長跑：征服時代一百年裡國運常被繼位扣光，時代一結束就崩）。
    /// </remarks>
    public static IReadOnlyList<(string Text, int Value)> FortuneChanges(DemoTrait emperor, bool newReign, int shareChange, int fortune = TempFortuneMax,
        bool usurped = false, bool peaceful = false)
    {
        var list = new List<(string, int)>();
        if (fortune > TempFortunePeak)
            list.Add(("盛極而衰", TempFortuneDecay));
        if ((emperor & DemoTrait.Just) != 0)
            list.Add(("皇帝公正", TempFortuneJust));
        if ((emperor & DemoTrait.Chosen) != 0)
            list.Add(("皇帝身負天命", TempFortuneChosen));
        if ((emperor & DemoTrait.Cruel) != 0)
            list.Add(("皇帝暴虐", TempFortuneCruel));
        if (newReign)
            list.Add(usurped ? ("篡位，改朝換代", TempFortuneNewReign) : ("新君即位", TempFortuneHeir));
        if (peaceful && shareChange >= 0 && fortune < TempFortunePeak)
            list.Add(("天下太平", TempFortunePeace));
        if (shareChange != 0)
            list.Add((shareChange > 0 ? $"國土 +{shareChange}%" : $"國土 {shareChange}%", shareChange * TempFortunePerShare));
        return list;
    }

    /// <summary>每個勢力（頂層聚落）的土地格數。</summary>
    public static IReadOnlyDictionary<int, int> Lands(DemoTerritoryMap territory, IReadOnlyDictionary<int, int> lieges, Func<int, bool> alive)
    {
        ArgumentNullException.ThrowIfNull(territory);
        ArgumentNullException.ThrowIfNull(lieges);
        ArgumentNullException.ThrowIfNull(alive);
        var lands = new Dictionary<int, int>();
        foreach (var cell in territory.Cells.Values)
        {
            if (!alive(cell.SettlementId))
                continue;
            var top = DemoRealms.Top(cell.SettlementId, lieges);
            lands[top] = lands.GetValueOrDefault(top) + 1;
        }
        return lands;
    }

    /// <summary>霸主：土地最多的勢力（同樣多時編號小的；沒有勢力＝null）。</summary>
    public static int? Hegemon(IReadOnlyDictionary<int, int> lands)
    {
        ArgumentNullException.ThrowIfNull(lands);
        return lands.Count == 0 ? null : lands.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key).First().Key;
    }

    /// <summary>某勢力佔全世界土地的幾 %（無條件捨去）。</summary>
    public static int SharePercent(IReadOnlyDictionary<int, int> lands, int head)
    {
        ArgumentNullException.ThrowIfNull(lands);
        var total = lands.Values.Sum();
        return total == 0 ? 0 : (int)((long)lands.GetValueOrDefault(head) * 100 / total);
    }

    /// <summary>這一段征服時代的期限（輪替的照輪替表；指定、不再輪替的從開始算 <see cref="TempManualYears"/> 年）。</summary>
    public static int Deadline(DemoAgeSpan span)
    {
        ArgumentNullException.ThrowIfNull(span);
        return span.Manual ? (int)Math.Min(span.ToWeek, (long)span.FromWeek + TempManualYears * WeeksPerYear - 1) : span.ToWeek;
    }

    /// <summary>
    /// 本週的帝國與天下歸心（接在勢力事件之後；<paramref name="touched"/>＝本週勢力事件已經動到的聚落，不再動）。
    /// <paramref name="span"/>＝目前的時代（不是征服時代時只檢查帝國是否崩潰）。
    /// </summary>
    public static IReadOnlyList<DemoSettlementEvent> Advance(int week, TimeSpan worldTime, DemoAgeSpan span, DemoRealms.Fold fold,
        IReadOnlyDictionary<int, int> lands, DemoWorldSites sites, Func<int, bool> alive, IReadOnlySet<int> touched, long nextEventId,
        Func<int, DemoTrait>? rulerTraits = null) // 第 08-107 章：頂層聚落的國君特質（帝國國運看皇帝）
    {
        ArgumentNullException.ThrowIfNull(span);
        ArgumentNullException.ThrowIfNull(fold);
        ArgumentNullException.ThrowIfNull(lands);
        ArgumentNullException.ThrowIfNull(sites);
        ArgumentNullException.ThrowIfNull(alive);
        ArgumentNullException.ThrowIfNull(touched);
        var events = new List<DemoSettlementEvent>();
        var byId = sites.Settlements.ToDictionary(s => s.Id);
        string Name(int id) => byId.TryGetValue(id, out var s) ? s.Name : $"#{id}";
        void Add(int settlementId, DemoSettlementEventKind kind, long count, string cause)
            => events.Add(new DemoSettlementEvent(week, worldTime, settlementId, Name(settlementId), kind, count, cause + "【TEMP】",
                EventId: checked(nextEventId + events.Count)));

        // ① 帝國還在不在：頭被併、亡國，或土地掉到 TempEmpireKeepPercent% 以下就分崩離析。
        if (fold.EmpireHead is { } emperor)
        {
            var share = SharePercent(lands, emperor);
            if (!alive(emperor) || fold.Liege.ContainsKey(emperor) || share < TempEmpireKeepPercent)
            {
                Add(emperor, DemoSettlementEventKind.EmpireFell, Math.Max(0, share),
                    !alive(emperor) ? $"{Name(emperor)}帝國的都城陷落，帝國分崩離析"
                    : fold.Liege.ContainsKey(emperor) ? $"{Name(emperor)}失去了帝位，帝國分崩離析"
                    : $"{Name(emperor)}帝國的國土只剩 {share}%，帝國分崩離析");
                return events;
            }
            // 第 08-107 章：每滿一年結算一次國運（歲月消磨、皇帝、換皇帝、國土增減）。
            if (week > fold.EmpireWeek && (week - fold.EmpireWeek) % WeeksPerYear == 0)
            {
                var reign = fold.ReignWeek(emperor);
                var usurp = fold.UsurpedWeek(emperor);
                var changes = FortuneChanges(rulerTraits?.Invoke(emperor) ?? DemoTrait.None,
                    reign is { } r && r > week - WeeksPerYear && r > fold.EmpireWeek, share - fold.EmpireShare, fold.EmpireFortune,
                    usurp is { } u && u > week - WeeksPerYear && u > fold.EmpireWeek, // 第 08-107b 章：篡位才算改朝換代
                    !fold.Struggles.Values.Any(s => DemoRealms.Top(s.LiegeId, fold.Liege) == emperor)); // 第 08-107b 章：帝國裡沒有叛亂、內戰
                var next = Math.Clamp(fold.EmpireFortune + changes.Sum(c => c.Value), 0, TempFortuneMax);
                if (changes.Count > 0) // 第 08-107a 章：沒有任何變動（穩固、皇帝平庸、國土沒變）就不記
                    Add(emperor, DemoSettlementEventKind.EmpireFortune, PackFortune(next, share),
                        $"{Name(emperor)}帝國國運 {next}（{FortuneTier(next)}；{string.Join("、", changes.Select(c => $"{c.Text} {(c.Value > 0 ? "+" : "")}{c.Value}"))}）");
            }
        }
        if (span.Age != DemoAge.Conquest || Hegemon(lands) is not { } hegemon || !alive(hegemon))
            return events;
        var deadline = Deadline(span);
        var left = deadline - week; // 到期限還有幾週（0＝最後一週）
        var lord = new Dictionary<int, int>(lands);
        var total = lord.Values.Sum();
        int Share() => total == 0 ? 0 : (int)((long)lord.GetValueOrDefault(hegemon) * 100 / total);
        void Proclaim(string how)
        {
            if (fold.EmpireHead == hegemon || events.Any(e => e.Kind == DemoSettlementEventKind.EmpireProclaimed))
                return;
            Add(hegemon, DemoSettlementEventKind.EmpireProclaimed, Share(), $"{Name(hegemon)}{how}一統天下，建立{Name(hegemon)}帝國（國土 {Share()}%）");
            // 第 08-107 章：稱帝時的國運——越早一統越高，時代將盡才勉強一統的人心未附。
            var start = StartFortune(left);
            Add(hegemon, DemoSettlementEventKind.EmpireFortune, PackFortune(start, Share()),
                $"{Name(hegemon)}帝國國運 {start}（{FortuneTier(start)}；{(left >= TempFinalYears * WeeksPerYear ? "天命所歸" : $"離時代結束還有 {Math.Max(0, left / WeeksPerYear)} 年才一統")}）");
        }
        if (Share() >= TempTargetPercent)
        {
            Proclaim("");
            return events;
        }
        var final = left >= 0 && left < TempFinalWeeks;
        var yearly = !final && left >= 0 && left < TempFinalYears * WeeksPerYear && left % WeeksPerYear == 0;
        if (!final && !yearly)
            return events;
        // 歸附的順序：離霸主最近的獨立勢力先（同距離土地少的先、編號小的先）。
        var own = sites.Settlements.Where(s => alive(s.Id) && DemoRealms.Top(s.Id, fold.Liege) == hegemon).ToList();
        int Distance(int head)
        {
            var theirs = sites.Settlements.Where(s => alive(s.Id) && DemoRealms.Top(s.Id, fold.Liege) == head).ToList();
            return own.Count == 0 || theirs.Count == 0 ? int.MaxValue
                : theirs.Min(t => own.Min(o => DemoHexWorld.Distance(new DemoCellRef(o.Column, o.Row), new DemoCellRef(t.Column, t.Row))));
        }
        // 第 08-98a 章：當年的進度——剩 n 年時要到目標的 (TempFinalYears−n)/TempFinalYears（最後幾週＝目標）。
        var goal = final ? TempTargetPercent : TempTargetPercent * (TempFinalYears - left / WeeksPerYear) / TempFinalYears;
        var rivals = lord.Keys.Where(h => h != hegemon && alive(h) && !fold.Liege.ContainsKey(h) && !touched.Contains(h)
                && (final || !fold.Struggles.Values.Any(s => s.LiegeId == h || s.VassalId == h)))
            .Select(h => (Head: h, Distance: Distance(h), Land: lord[h]))
            .OrderBy(x => x.Distance).ThenBy(x => x.Land).ThenBy(x => x.Head).ToList();
        var first = true;
        foreach (var (head, _, land) in rivals)
        {
            if (Share() >= TempTargetPercent || !first && Share() >= goal)
                break;
            first = false;
            Add(head, DemoSettlementEventKind.VassalJoined, hegemon, final
                ? $"征服時代將盡，{Name(head)}歸附{Name(hegemon)}，天下歸一"
                : $"天下歸心，{Name(head)}望風歸附霸主{Name(hegemon)}");
            lord[hegemon] = lord.GetValueOrDefault(hegemon) + land;
            lord.Remove(head);
        }
        if (Share() >= TempTargetPercent)
            Proclaim("");
        return events;
    }
}
