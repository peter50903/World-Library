using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using WorldSimulation.Core.World.Demo;

namespace WorldSimulation.Core.World;

/// <summary>
/// V0-07 TEMP save (not a production format). Version 5 (第 02 章 a 節, written now) is restored directly:
/// see DemoObserverWorld.Snapshot.cs. Version 3 (C04) added the world entity-ID allocator (44H SAVE_ID);
/// version 4 (C05) retires the V0-01 daily food fields and adds per-week RNG stream counters;
/// version 5 stores the full world recipe (world/history seed, rules version, config hash, code version);
/// version 6 (第 03 章 b 節) adds State.History, the append-only formal event history (rebuilt and compared on load);
/// version 7 (第 04 章 a 節) draws births/deaths from the history seed's POP stream and drops the demography seed;
/// version 8 (第 04 章 b 節) keeps only Version, Manifest (<see cref="DemoSaveManifest"/>), WeeklyConfig and State at the top level
/// and checks the header (structure/rules/config/TEMP config/code version, world time, State checksum) before anything else;
/// version 9 (第 04 章 c 節) adds per-source weekly ledgers for shared foraging (DemoWeekReport.Sources);
/// version 10 (第 06 章 c 節) adds persistent source stocks (State.SourceStocks) and stock fields in the source ledger;
/// version 11 (第 06 章 d 節) adds spoilage, water shortage, water carriers and child/elder starvation to the settlement ledger;
/// version 12 (第 07 章 a 節) adds parents and stable partners to each person and a mixed-age opening cohort;
/// version 13 (第 07 章 b 節) adds each traveller's batch and travel births/natural deaths to the migration ledger;
/// version 14 (第 07 章 c 節) adds the ruin week to settlements;
/// version 15 (第 08 章 a 節) retires automatic grassland farmland and adds land development state.
/// Every older version is rejected with ONE message, "版本太舊，請建立新世界" (user ruling 2026-10-14):
/// no converter, the file is never modified or deleted, and the running world is untouched.
/// The stored scenario and weekly config must also be one of the known TEMP presets
/// (<see cref="KnownTempWeeklyConfigs"/>); otherwise a hand-edited file with self-consistent
/// but invented numbers would replay "successfully" and be accepted.
/// </summary>
public sealed partial class DemoObserverWorld
{
    /// <summary>The actual TEMP seed of this world; may differ after loading another save.</summary>
    public ulong TempWorldSeed => _recipe.WorldSeed;

    internal const int TempSaveVersion = 120; // 第 08-107b 章第 120 版同一王朝傳位、天下太平；第 08-108 章第 119 版每個時代一百年、嚴酷時代減弱；第 08-107a 章第 118 版國運盛極而衰；第 08-107 章第 117 版帝國國運；第 08-106 章第 116 版征服、混沌時代調整忠誠度扣分；第 08-103 章第 115 版大地圖一場戰爭打下一片；第 08-101 章第 114 版舊時代的特色（烈日、霜雪、混沌、奇蹟）；第 08-100 章第 113 版大地圖的影響範圍與征服範圍放大；第 08-98 章第 112 版征服時代（時代輪替表多一種；新事件：一統稱帝、帝國崩潰）；第 08-96 章第 111 版魔王國（新事件：魔王國興起、覆滅、魔物佔領）；第 08-95 章第 110 版魔物時代（時代輪替表多一種）；第 08-94 章第 109 版聖地記持有信仰與百年聖戰；第 08-82 章第 108 版稀少聖地（信仰記聖地聚落）；第 08-67 章第 107 版行軍照陸路路線（遠征每週 2 格、隔海坐船每週 4 格、陸上獸潮不打陸路到不了的聚落；規則改變）；第 08-65 章第 106 版河流存下流向、卡在內陸的河不留（少數種子的地圖改變）；第 08-50 章：遠征軍行軍、逐層攻打地下城；獸潮先出巢、走到了才打；第 08-49 章第 104 版戰爭平衡（野戰潰敗撤兵、兵力不支撤兵；規則改變）；第 08-47 章第 103 版圍城糧盡（會戰落下風時圍到兩倍週數照樣攻陷；規則改變）；第 08-45 章第 102 版行軍、野戰與圍城（軍隊從首都行軍到城下、守方出城野戰、攻下目標後接著佔領附近的聚落；規則改變）；第 08-44 章第 101 版航海殖民（陸路找不到空地時，出得了海的聚落搭船到海外的空地開拓、航路避開海上怪物；隊伍路線可以渡海；規則改變）；第 08-43 章第 100 版地形帶動科技（靠水捕魚造船航行、靠山冶鐵打獵、靠森林木工藥學、靠草原農耕紡織較快；規則改變）；第 08-42 章第 99 版海上地下城與海戰（外海出現地下城、海上的怪物佔海、只打沿岸、只有出得了海的聚落討伐得到；航線與海運；規則改變）；第 08-37 章第 98 版建築的作用（研究、存糧、施工、士兵、醫護、城堡；規則改變）；第 08-36 章第 97 版等級看真的建築（本級設施要解鎖並蓋好建築才升級、建築還在就保留等級、保留建築格；規則改變）；第 08-35 章第 96 版建設大事（新事件「建成」「建築毀損」）；第 08-34 章第 95 版城防（城牆、塔樓讓守方佔便宜、獸潮攻不破、圍城週數；規則改變）；第 08-32 章：正式建築（建築、住宅、建材庫存）；第 06-6 章：自然的世界生成（大陸形狀、山脈、群島、風帶濕度）；第 12-2l 章第 92 版地下城分散（新的地下城離既有的越遠越好；規則改變）；第 08-22i 章第 91 版戰爭的傷亡（交戰死亡 ÷20 → ÷60；規則改變）；第 12-2k 章第 90 版大地圖的地下城（目標數依地圖格數、大地圖一年擲多次；規則改變）；第 08-24 章第 89 版王國的誕生（城市級設施、首都門檻 1000→400；規則改變）；第 08-23 章第 88 版貿易、賦稅與農耕技術（週帳多賣出、買進、上週收入三欄；規則改變）；第 08-22h 章第 87 版體魄與壽命（強壯、虛弱、龍血改變具名人物的老死機率；規則改變）；第 12-2j 章第 86 版黑暗時代怪物猖獗（繁衍加倍、提早甦醒；規則改變）；第 08-22g 章第 85 版信仰的狂熱、改宗與敵意（信仰多一欄母信仰、新事件「改宗」）；第 12-2i 章第 84 版收復遺跡（遺跡格可以重建，同一格可有遺跡與新聚落）；第 08-22d 章第 83 版異端分裂（新事件）；第 08-22c 章第 82 版身體特質與傳說特性（人物特質欄多了新的位元）；第 12-2h 章第 81 版獸潮（新事件、攻破時全村覆滅）；第 08-22f 章第 80 版英雄帶兵；第 08-22e 章第 79 版宣戰理由「收復失地」；第 08-22b 章第 78 版會戰地形（丘陵、森林據守，攻方渡河）；第 08-22a 章第 77 版征服戰爭改為圍城、攻陷與戰爭分數（新事件「攻陷」、勝負規則改變）；第 08-10l 節第 76 版領袖稱號依聚落等級（小史與創立信仰的文字改變）； 第 08-19j 節第 75 版請願的讓步機率乘上派系兵力的比例（規則改變）； 第 08-10k 節第 74 版世襲取名避開這一脈用過的名（規則改變）； 第 12-2g 節第 73 版怪物襲擊與民兵討伐的死亡有上限（規則改變）； 第 12-2f 節第 72 版怪物等級改為地下城層數（規則改變）； 第 08-6c 章第 71 版世界法則視窗可以指定時代（存檔多一欄指定紀錄）； 第 08-6c 章第 70 版霜雪時代（減產）與奇蹟時代（研究加快、士兵 +1）加入輪替（規則改變）；第 12-2e 節第 69 版勢力的士兵出征討伐、怪物 13 週多一隻（規則改變）；第 08-10i 章第 68 版英雄（殺光地下城怪物的聚落出一位具名英雄，士兵等級 +1；規則改變）；第 07-2、12-2d 章第 67 版自然死亡機率提高（多數人活不過 90 歲）、移除冒險者（規則改變）；第 08-10h 章第 66 版領袖性格增為八組十六項、每人三項（規則改變）；第 08-10g 章第 65 版領袖的性格、世襲與家族（代表人物多父母與性格兩欄；規則改變）；第 08-19i 章第 64 版城市不必等王國成立就能出兵征服（規則改變）；第 08-6c 章第 63 版世界時代（烈日、黑暗、混沌改變熱浪野火、地下城與忠誠；規則改變）；第 08-19h 章第 62 版獨立後不再歸附舊主、兵力不到 3 不開獨立戰爭（規則改變）；第 14-1 章★4 第 61 版宣戰與通牒只知道對方的舊消息（規則改變）；第 14-1 章第 60 版亂數抽樣鍵不撞號（大編號聚落、代表人物的結果改變）；第 08-20h 章第 59 版大、巨大地圖放大（地圖改變）； 第 08-6b 章第 58 版農田產量 40→100、只在不夠吃時開墾；第 08-18l 章第 57 版野火、怪物襲擊減少、婚嫁由大村搬到小村（規則改變）；第 06-5 章第 56 版中大地圖改為多塊大陸（地圖改變）；第 08-19f 章第 55 版繼位與內戰（篡位派系、換王朝；規則改變）；第 08-19e 章第 54 版征服時代的王國戰爭（宣戰、征服；規則改變）；第 08-19d 章第 53 版征服時代（第一個王國成立；規則改變）；第 08-19b 章第 52 版隸屬改由歸附、脫離鬥爭與獨立事件決定（規則改變）；第 08-19a 章第 51 版勢力範圍依建築、工作地與人走的路（怪物地盤與建村跟著變）；第 12-2a 節第 50 版怪物佔據的格、不能在怪物地盤建村（規則改變）；第 12-2 章第 49 版地下城怪物的襲擊、討伐與再生（規則改變）；第 08-18a 章第 48 版世界改為方格（地圖與路網改變）；第 08-16 章第 14 節第 47 版伐木與採礦（規則改變）；第 06-4 章第 46 版中大地圖森林依濕度（地圖改變）；第 08-8 章 B2 第 45 版遷徙之民路糧與遠行、守土不因擁擠分家（規則改變）；第 06-4 章第 44 版中大地圖改高度圖大陸（地圖改變）；第 08-13 章第 43 版文化與信仰範圍、野火燒草原；第 12-1 章 C3b 第 42 版熱浪與野火；第 12-1 章第 41 版隕石礦脈；第 12-1 章 C3 第 40 版聚落帳加天災死亡；第 12-1 章 C2 第 39 版隊伍帳加獸襲死亡；第 12-1 章 C1 第 38 版野生動物；第 06-3 章第 37 版丘陵與礦脈（地圖改變）；第 08-8 章 B2 第 36 版主要文化紀錄、生計文化來源加成；第 08-8 章 B3 第 35 版信仰；第 08-8 章 B4 第 34 版文化分化與往來計時；B1 第 33 版文化；第 08-12 章第 32 版來源帳記每週供應、技術加成；第 31 版農田供應 40、擁擠聚集；第 08-11 章第 30 版居住地五級；第 29 版掘井、農田荒廢事件；第 08-9 章 A2 第 28 版知識紀錄加實踐加速旗標、代表人物加獵人巫祝學者；第 08-7a 章 A1 第 27 版知識樹改讀正式設定（技術以 TechID 字串保存）；第 08-10a 章 V4 第 26 版知識門檻改倍率 110、鄰近傳播；第 06-2 章第 25 版地形成片與多條河流；C04 第 3 版加入實體 ID 分配器；C05 第 4 版退役每日糧食線、加入週亂數計數器；第 02 章 a 節第 5 版以世界配方取代 Scenario；第 03 章 b 節第 6 版加入正式史庫；第 04 章 a 節第 7 版人口改走 POP 流、名冊快照刪除自製種子；第 04 章 b 節第 8 版加標頭（Manifest）與校驗碼；第 04 章 c 節第 9 版週報加共享採集來源帳；第 06 章 c 節第 10 版加來源存量；第 06 章 d 節第 11 版週帳加腐敗、缺水、取水者與老幼餓死；第 07 章 a 節第 12 版名冊加父母與伴侶、混齡開局；第 07 章 b 節第 13 版名冊加所屬隊伍、隊伍帳加途中出生與自然死亡；第 07 章 c 節第 14 版聚落加遺跡週次；第 08 章 a 節第 15 版舊自動農田退場、加土地開發狀態；第 08-1 章第 16 版人口規則修正（宜居開局、開拓需伴侶、擇偶依年齡）；第 08-2 章第 17 版希望時代（不餓死、只有老死、開局存糧與分散）；第 06-1 章第 18 版海洋與河流分開、淺灘渡口；第 07-1 章第 19 版群體人口（不再存個體名冊）、第 20 版代表人物與命名；第 04-1 章第 21 版分層存檔（只存目前狀態＋近期週報，之前的只存年帳、事件與聚落小史）；第 04-2 章第 22 版出生與老死每村每週合計一筆、正式史庫不另存；第 08-5 章第 23 版代表人物只剩村長（採集、漁撈代表取消）；第 08-6 章第 24 版知識樹與時代。比目前舊的一律「版本太舊」。
    internal const int TempMaxSaveDays = 100 * 365; // TEMP（#90）：100 個正式 365 日年＝36500 日（01 表 WORLD_DAYS_PER_YEAR），避免讀檔無上限重播。
    private const int TempMaxSaveBytes = 256 * 1024 * 1024; // 【TEMP】第 04-1 章：大地圖百年的正式史庫仍大，史庫分層見第 13 章
    internal const long TempMaxSaveFileBytes = TempMaxSaveBytes;

    /// <summary>C04：可讀的存檔版本只有目前版本；其他一律拒絕。</summary>
    internal static bool IsSupportedTempSaveVersion(int version) => version == TempSaveVersion;

    /// <summary>C04：比目前版本舊的存檔（第 1 版起）；讀檔與存檔槽都顯示同一句「版本太舊，請建立新世界」。</summary>
    internal static bool IsOutdatedTempSaveVersion(int version) => version >= 1 && version < TempSaveVersion;

    /// <summary>C04：舊版存檔的唯一拒讀訊息（Godot 通知列、存檔槽清單、CLI 共用）。</summary>
    internal static string OutdatedTempSaveMessage(int version)
        => $"版本太舊，請建立新世界（存檔第 {version} 版，目前第 {TempSaveVersion} 版）";

    /// <summary>V0-07C：已知 TEMP 生存情境的中文名稱；不是已知情境回傳 null。</summary>
    public static string? TempScenarioName(DemoWeeklyTempConfig weekly)
    {
        if (weekly == DemoWeeklyTempConfig.LivingForagingSample) return "希望時代：人類採集";
        if (weekly == DemoWeeklyTempConfig.ForagingSample) return "森林河流生存";
        if (weekly == DemoWeeklyTempConfig.CrowdedForagingSample) return "森林周邊人口過密";
        if (weekly == DemoWeeklyTempConfig.Sample) return "一般示範";
        if (weekly == DemoWeeklyTempConfig.FamineSample) return "全面饑荒";
        if (weekly == DemoWeeklyTempConfig.LocalFamineSample) return "局部饑荒";
        if (weekly == DemoWeeklyTempConfig.FrontierSample) return "開拓";
        return null;
    }

    /// <summary>目前世界的 TEMP 情境名稱（給存檔槽與畫面顯示）。</summary>
    public string TempScenarioDisplayName => TempScenarioName(_weekly) ?? "自訂 TEMP 情境";

    /// <summary>TEMP presets a save may name; anything else is rejected before replay.</summary>
    private static readonly DemoWeeklyTempConfig[] KnownTempWeeklyConfigs =
    {
        DemoWeeklyTempConfig.Sample,
        DemoWeeklyTempConfig.ForagingSample,
        DemoWeeklyTempConfig.LivingForagingSample,
        DemoWeeklyTempConfig.CrowdedForagingSample,
        DemoWeeklyTempConfig.FamineSample,
        DemoWeeklyTempConfig.LocalFamineSample,
        DemoWeeklyTempConfig.FrontierSample
    };

    /// <summary>Shared TEMP save path for the Godot and text observers, not an official save slot.</summary>
    public static string DefaultTempSavePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WorldSimulation", "TEMP_observer_world.json");

    /// <summary>Deterministic, complete TEMP JSON checkpoint (not a formal save protocol).</summary>
    public string ExportTempSave()
    {
        // 第 04-1 章（使用者 2026-10-22：存檔只要能回到存檔當下的狀態，過程不需要逐週保存）：
        // 只存近期週報（SaveWindowStart 起）；之前的年份存年帳，之前的聚落事件另存，聚落小史隨聚落保存。
        var windowStart = SaveWindowStart();
        var state = new
        {
            WorldTimeTicks = _clock.Now.Ticks,
            SchedulerNextSequence = _scheduler.NextSequence,
            ScheduledWork = _scheduler.PendingInOrder().ToArray(),
            Random = _rng.Capture(),
            WeekBase = windowStart - 1,
            WeekReports = _weeks.Where(w => w.Week >= windowStart).ToArray(),
            EarlierYears = YearSummaries().Take(YearsBeforeWeek(windowStart)).ToArray(),
            EarlierEvents = SettlementEvents().Where(e => e.Week < windowStart).ToArray(),
            // 第 04-2 章：正式史庫不另存，由聚落事件經同一個轉換器重建；只有較早的途中餓死需要記下當時隊伍所在格。
            EarlierEventCells = EarlierEventCells(windowStart),
            Chronicle = _chronicle,
            DebtSources = _debtSources,
            Knowledge = _knowledge, // 第 08-6 章
            Culture = _culture, // 第 08-8 章 B1
            Wildlife = _wildlife, // 第 12-1 章 C1
            Buildings = _buildings, // 第 08-32 章：正式建築
            Laws = _laws, // 第 08-19c 章：世界法則
            LawChanges = _lawChanges.ToArray(), // 第 14-1 章第 1 項：法則切換紀錄
            AgeChanges = _ageChanges.ToArray(), // 第 08-6c 章：指定時代的紀錄
            People = _people.Values.ToArray(), // 第 14-1 章第 7 項：人物登記表
            Reserves = _reserves,
            SettlementFood = _settlementFood,
            Population = _population,
            HungerDebt = _hungerDebt,
            SourceStocks = _sourceStocks, // 第 06 章 c 節
            Land = _land.Parcels, // 第 08 章 a 節：土地開發狀態
            MigrationBatches = _migrations.ToArray(),
            EntityIds = _entityIds,
            Settlements = _sites.Settlements,
            ResourcePoints = _sites.ResourcePoints,
            PopulationGroups = _sites.PopGroups,
            WorldFingerprint = DemoSaveHeader.Checksum(Encoding.UTF8.GetBytes(StateFingerprint())), // 第 07-1 章 c 節：只存雜湊（全文曾佔存檔三成以上）
            Demography = _demography?.Snapshot()
        };
        // 第 04 章 b 節：State 先單獨序列化（無縮排），校驗碼取這段 UTF-8 位元組；再原文嵌入整份檔案。
        var stateJson = JsonSerializer.Serialize(state);
        using var stateDocument = JsonDocument.Parse(stateJson);
        var manifest = new DemoSaveManifest(
            TempSaveVersion, _recipe.RulesVersion, _recipe.ConfigHash, DemoSaveHeader.CurrentTempConfigHash,
            _recipe.CodeVersion, _clock.Now.Ticks, _recipe, DemoSaveHeader.Checksum(Encoding.UTF8.GetBytes(stateJson)));
        return JsonSerializer.Serialize(new
        {
            Version = TempSaveVersion,
            Manifest = manifest,
            WeeklyConfig = _weekly,
            State = stateDocument.RootElement
        });
    }

    /// <summary>第 04 章 b 節：讀檔時程式版本與存檔不同的警告（不拒讀）；沒有就是 null。不屬於世界狀態。</summary>
    public string? LoadWarning { get; private set; }

    /// <summary>
    /// Builds a new fully verified world, leaving the caller's existing world untouched on error.
    /// Version 2 restores directly after verification; version 1 replays from the saved seed,
    /// comparing every saved state component (schedules, RNG, ledger, new settlements) before accepting.
    /// </summary>
    public static DemoObserverWorld ImportTempSave(string json)
    {
        if (string.IsNullOrWhiteSpace(json) || Encoding.UTF8.GetByteCount(json) > TempMaxSaveBytes)
            throw new InvalidDataException("TEMP 存檔為空白或超過大小限制。");

        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 128 });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("Version", out var versionElement))
                throw new InvalidDataException("TEMP 存檔版本不受支援。");
            if (versionElement.ValueKind != JsonValueKind.Number
                || !versionElement.TryGetInt32(out var version))
                throw new InvalidDataException("TEMP 存檔版本不受支援。");
            if (IsOutdatedTempSaveVersion(version))
                throw new InvalidDataException(OutdatedTempSaveMessage(version));
            if (!IsSupportedTempSaveVersion(version))
                throw new InvalidDataException("TEMP 存檔版本不受支援。");

            var (manifest, weekly, days, warning) = CheckHeader(root, version);

            // Current version restores directly (seed-determined parts re-derived, weekly state verified).
            var world = ImportDirectSnapshot(json, root, manifest.Recipe, weekly, days);
            world.LoadWarning = warning;
            return world;
        }
        catch (Exception ex) when (ex is JsonException or FormatException or ArgumentException
            or OverflowException or InvalidOperationException or KeyNotFoundException or NotSupportedException)
        {
            throw new InvalidDataException("TEMP 存檔損毀、格式不符或無法重播驗證。", ex);
        }
    }

    /// <summary>
    /// 第 04 章 b 節：①之後的標頭檢查（②～⑧，見 <see cref="DemoSaveHeader.Check"/>）＋已知 TEMP 生存情境。
    /// </summary>
    private static (DemoSaveManifest Manifest, DemoWeeklyTempConfig Weekly, int Days, string? Warning) CheckHeader(
        JsonElement root, int version)
    {
        var manifest = root.GetProperty("Manifest").Deserialize<DemoSaveManifest>()
            ?? throw new InvalidDataException("TEMP 存檔缺少標頭。");
        var state = root.GetProperty("State");
        var (days, warning) = DemoSaveHeader.Check(version, manifest, Encoding.UTF8.GetBytes(state.GetRawText()));
        var weekly = root.GetProperty("WeeklyConfig").Deserialize<DemoWeeklyTempConfig>()
            ?? throw new InvalidDataException("TEMP 存檔缺少生存情境。");
        // Record value equality: every field must equal a known TEMP preset exactly.
        if (!KnownTempWeeklyConfigs.Contains(weekly))
            throw new InvalidDataException("TEMP 存檔的生存情境不是已知的示範情境，已拒絕載入。");
        return (manifest, weekly, days, warning);
    }

    /// <summary>Atomic same-directory replacement so a failed write does not destroy a prior save.</summary>
    public void SaveTempFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        var temporary = fullPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, ExportTempSave(), new UTF8Encoding(false));
            File.Move(temporary, fullPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }

    /// <summary>Read and verify first; errors do not mutate a running world.</summary>
    public static DemoObserverWorld LoadTempFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var info = new FileInfo(path);
        if (info.Length > TempMaxSaveBytes)
            throw new InvalidDataException("TEMP 存檔超過大小限制。");
        return ImportTempSave(File.ReadAllText(path, Encoding.UTF8));
    }
}
