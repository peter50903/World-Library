using WorldSimulation.Core.History;

namespace WorldSimulation.Core.World.Demo;

/// <summary>
/// 第 03 章 b 節（Claude 定案，TEMP）：聚落事件種類 → 正式事件類型的單一對照表。
/// 出生→正式 EV_BIRTH；餓死、途中餓死、自然死亡→正式 EV_DEATH（死因放根因與摘要）；
/// 24 表尚無的 5 種用 TEMP_EV_*（登記在 TEMP 清單）。根因：飢餓、遷徙、建村＝資源；出生、自然死亡＝生命週期【TEMP】。
/// 本節不給重要度、不做 L0～L4 對照（第 13 章）。
/// </summary>
public static class DemoEventTypes
{
    public sealed record Entry(string TypeId, string Name, CauseRootCategory Root)
    {
        /// <summary>24 表尚無正式列的 TEMP 類型。</summary>
        public bool IsTemp => TypeId.StartsWith("TEMP_", StringComparison.Ordinal);

        /// <summary>畫面用：「EV_DEATH 死亡」；TEMP 類型加【TEMP】。</summary>
        public string Display => IsTemp ? $"【TEMP】{TypeId} {Name}" : $"{TypeId} {Name}";
    }

    private static readonly Dictionary<DemoSettlementEventKind, Entry> ByKind = new()
    {
        [DemoSettlementEventKind.Hunger] = new("TEMP_EV_HUNGER", "飢餓", CauseRootCategory.Resource),
        [DemoSettlementEventKind.StarvationDeath] = new("EV_DEATH", "死亡", CauseRootCategory.Resource),
        [DemoSettlementEventKind.HungerRecovered] = new("TEMP_EV_HUNGER_RECOVERED", "飢餓解除", CauseRootCategory.Resource),
        [DemoSettlementEventKind.Emigration] = new("TEMP_EV_EMIGRATION", "外移", CauseRootCategory.Resource),
        [DemoSettlementEventKind.Arrival] = new("TEMP_EV_ARRIVAL", "抵達", CauseRootCategory.Resource),
        [DemoSettlementEventKind.MigrantStarvationDeath] = new("EV_DEATH", "死亡", CauseRootCategory.Resource),
        [DemoSettlementEventKind.SettlementFounded] = new("TEMP_EV_SETTLEMENT_FOUNDED", "建立新聚落", CauseRootCategory.Resource),
        [DemoSettlementEventKind.Birth] = new("EV_BIRTH", "出生", CauseRootCategory.Lifecycle),
        [DemoSettlementEventKind.NaturalDeath] = new("EV_DEATH", "死亡", CauseRootCategory.Lifecycle),
        [DemoSettlementEventKind.SettlementRuined] = new("TEMP_EV_SETTLEMENT_RUINED", "聚落成為遺跡", CauseRootCategory.Resource),
        [DemoSettlementEventKind.KnowledgeLearned] = new("TEMP_EV_KNOWLEDGE_LEARNED", "習得技術", CauseRootCategory.Knowledge),
        [DemoSettlementEventKind.EraBegan] = new("TEMP_EV_ERA_BEGAN", "文明里程碑", CauseRootCategory.Knowledge),
        [DemoSettlementEventKind.FarmlandCleared] = new("TEMP_EV_FARMLAND_CLEARED", "開墾農田", CauseRootCategory.Knowledge),
        [DemoSettlementEventKind.FarmlandAbandoned] = new("TEMP_EV_FARMLAND_ABANDONED", "農田荒廢", CauseRootCategory.Resource),
        [DemoSettlementEventKind.CultureSplit] = new("TEMP_EV_CULTURE_SPLIT", "文化分化", CauseRootCategory.Culture),
        [DemoSettlementEventKind.FaithFounded] = new("TEMP_EV_FAITH_FOUNDED", "創立信仰", CauseRootCategory.Culture),
        [DemoSettlementEventKind.FaithExtinct] = new("TEMP_EV_FAITH_EXTINCT", "信仰失傳", CauseRootCategory.Culture),
        [DemoSettlementEventKind.BeastAttack] = new("TEMP_EV_BEAST_ATTACK", "野獸襲擊", CauseRootCategory.Resource),
        [DemoSettlementEventKind.Earthquake] = new("TEMP_EV_EARTHQUAKE", "地震", CauseRootCategory.Disaster),
        [DemoSettlementEventKind.Tornado] = new("TEMP_EV_TORNADO", "龍捲風", CauseRootCategory.Disaster),
        [DemoSettlementEventKind.Meteorite] = new("TEMP_EV_METEORITE", "隕石", CauseRootCategory.Disaster),
        [DemoSettlementEventKind.Flood] = new("TEMP_EV_FLOOD", "洪水", CauseRootCategory.Disaster),
        [DemoSettlementEventKind.MeteoriteOre] = new("TEMP_EV_METEORITE_ORE", "隕石礦脈", CauseRootCategory.Disaster),
        [DemoSettlementEventKind.Heatwave] = new("TEMP_EV_HEATWAVE", "熱浪", CauseRootCategory.Disaster),
        [DemoSettlementEventKind.HeatwaveEnded] = new("TEMP_EV_HEATWAVE_ENDED", "熱浪結束", CauseRootCategory.Disaster),
        [DemoSettlementEventKind.Wildfire] = new("TEMP_EV_WILDFIRE", "野火", CauseRootCategory.Disaster),
        [DemoSettlementEventKind.ForestRegrown] = new("TEMP_EV_FOREST_REGROWN", "森林重生", CauseRootCategory.Disaster),
        [DemoSettlementEventKind.DungeonAppeared] = new("TEMP_EV_DUNGEON_APPEARED", "地下城出現", CauseRootCategory.Disaster),
        [DemoSettlementEventKind.Logging] = new("TEMP_EV_LOGGING", "伐木", CauseRootCategory.Resource),
        [DemoSettlementEventKind.MiningBegan] = new("TEMP_EV_MINING_BEGAN", "開始採礦", CauseRootCategory.Resource),
        [DemoSettlementEventKind.OreExhausted] = new("TEMP_EV_ORE_EXHAUSTED", "礦脈挖空", CauseRootCategory.Resource),
        [DemoSettlementEventKind.MonsterRaid] = new("TEMP_EV_MONSTER_RAID", "怪物襲擊", CauseRootCategory.Disaster),
        [DemoSettlementEventKind.MonsterHunt] = new("TEMP_EV_MONSTER_HUNT", "討伐怪物", CauseRootCategory.Disaster),
        [DemoSettlementEventKind.MonsterSlain] = new("TEMP_EV_MONSTER_SLAIN", "擊殺怪物", CauseRootCategory.Disaster),
        [DemoSettlementEventKind.DungeonCleared] = new("TEMP_EV_DUNGEON_CLEARED", "地下城沉寂", CauseRootCategory.Disaster),
        [DemoSettlementEventKind.DungeonAwakened] = new("TEMP_EV_DUNGEON_AWAKENED", "怪物再生", CauseRootCategory.Disaster),
        [DemoSettlementEventKind.VassalJoined] = new("TEMP_EV_VASSAL_JOINED", "歸附", CauseRootCategory.Culture),
        [DemoSettlementEventKind.SecessionArmed] = new("TEMP_EV_SECESSION_ARMED", "獨立戰爭", CauseRootCategory.Culture),
        [DemoSettlementEventKind.SecessionPeaceful] = new("TEMP_EV_SECESSION_PEACEFUL", "請願抗議", CauseRootCategory.Culture),
        [DemoSettlementEventKind.SecessionBattle] = new("TEMP_EV_SECESSION_BATTLE", "獨立戰爭交戰", CauseRootCategory.Culture),
        [DemoSettlementEventKind.Independence] = new("TEMP_EV_INDEPENDENCE", "獨立", CauseRootCategory.Culture),
        [DemoSettlementEventKind.SecessionFailed] = new("TEMP_EV_SECESSION_FAILED", "脫離失敗", CauseRootCategory.Culture),
        [DemoSettlementEventKind.FactionJoined] = new("TEMP_EV_FACTION_JOINED", "加入獨立派系", CauseRootCategory.Culture),
        [DemoSettlementEventKind.FactionLeft] = new("TEMP_EV_FACTION_LEFT", "退出獨立派系", CauseRootCategory.Culture),
        [DemoSettlementEventKind.WarDeclared] = new("TEMP_EV_WAR_DECLARED", "宣戰", CauseRootCategory.Culture),
        [DemoSettlementEventKind.ConquestBattle] = new("TEMP_EV_CONQUEST_BATTLE", "征服戰爭交戰", CauseRootCategory.Culture),
        [DemoSettlementEventKind.Conquered] = new("TEMP_EV_CONQUERED", "征服", CauseRootCategory.Culture),
        [DemoSettlementEventKind.WarEnded] = new("TEMP_EV_WAR_ENDED", "征服失敗", CauseRootCategory.Culture),
        [DemoSettlementEventKind.Succession] = new("TEMP_EV_SUCCESSION", "繼位", CauseRootCategory.Culture),
        [DemoSettlementEventKind.CivilWar] = new("TEMP_EV_CIVIL_WAR", "內戰", CauseRootCategory.Culture),
        [DemoSettlementEventKind.Usurped] = new("TEMP_EV_USURPED", "篡位", CauseRootCategory.Culture),
        [DemoSettlementEventKind.Occupied] = new("TEMP_EV_OCCUPIED", "攻陷", CauseRootCategory.Culture), // 第 08-22a 章
        [DemoSettlementEventKind.MonsterSwarm] = new("TEMP_EV_MONSTER_SWARM", "獸潮", CauseRootCategory.Disaster), // 第 12-2h 章
        [DemoSettlementEventKind.FaithSchism] = new("TEMP_EV_FAITH_SCHISM", "異端分裂", CauseRootCategory.Culture), // 第 08-22d 章
        [DemoSettlementEventKind.FaithConverted] = new("TEMP_EV_FAITH_CONVERTED", "改宗", CauseRootCategory.Culture), // 第 08-22g 章
        [DemoSettlementEventKind.BuildingCompleted] = new("TEMP_EV_BUILDING_COMPLETED", "建成", CauseRootCategory.Resource), // 第 08-35 章
        [DemoSettlementEventKind.BuildingRuined] = new("TEMP_EV_BUILDING_RUINED", "建築毀損", CauseRootCategory.Disaster),
        [DemoSettlementEventKind.ExpeditionSetOut] = new("TEMP_EV_EXPEDITION_SET_OUT", "遠征出發", CauseRootCategory.Disaster), // 第 08-50 章
        [DemoSettlementEventKind.SwarmSetOut] = new("TEMP_EV_SWARM_SET_OUT", "獸潮出巢", CauseRootCategory.Disaster),
        [DemoSettlementEventKind.ExpeditionReturned] = new("TEMP_EV_EXPEDITION_RETURNED", "遠征撤回", CauseRootCategory.Disaster),
        [DemoSettlementEventKind.DemonRealmRose] = new("TEMP_EV_DEMON_REALM_ROSE", "魔王國興起", CauseRootCategory.Disaster), // 第 08-96 章
        [DemoSettlementEventKind.DemonRealmFell] = new("TEMP_EV_DEMON_REALM_FELL", "魔王國覆滅", CauseRootCategory.Disaster),
        [DemoSettlementEventKind.DemonOccupied] = new("TEMP_EV_DEMON_OCCUPIED", "魔物佔領", CauseRootCategory.Disaster),
        [DemoSettlementEventKind.EmpireProclaimed] = new("TEMP_EV_EMPIRE_PROCLAIMED", "一統稱帝", CauseRootCategory.Culture), // 第 08-98 章
        [DemoSettlementEventKind.EmpireFell] = new("TEMP_EV_EMPIRE_FELL", "帝國崩潰", CauseRootCategory.Culture),
        [DemoSettlementEventKind.EmpireFortune] = new("TEMP_EV_EMPIRE_FORTUNE", "帝國國運", CauseRootCategory.Culture) // 第 08-107 章
    };

    private static readonly HashSet<string> Known = ByKind.Values.Select(e => e.TypeId).ToHashSet(StringComparer.Ordinal);

    public static Entry Of(DemoSettlementEventKind kind)
        => ByKind.TryGetValue(kind, out var entry) ? entry : throw new ArgumentOutOfRangeException(nameof(kind), kind, "未登錄的聚落事件種類。");

    public static bool IsKnown(string typeId) => Known.Contains(typeId);

    public static IReadOnlyCollection<string> TypeIds => Known;

    public static string Name(string typeId) => ByKind.Values.FirstOrDefault(e => e.TypeId == typeId)?.Name ?? typeId;

    public static string Display(string typeId)
        => ByKind.Values.FirstOrDefault(e => e.TypeId == typeId)?.Display ?? typeId;

    public static string RootName(CauseRootCategory root) => root switch
    {
        CauseRootCategory.Resource => "資源",
        CauseRootCategory.Lifecycle => "【TEMP】生命週期",
        CauseRootCategory.Knowledge => "【TEMP】知識",
        _ => root.ToString()
    };
}
