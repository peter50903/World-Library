using Godot;
using WorldSimulation.Core.World.Demo;

namespace WorldSimulation.GodotClient;

/// <summary>
/// 第 08-89 章（使用者 2026-11-30：遊戲內的其他部分也這樣檢視、盡量視覺化）：勢力頁的「概況」（參考 CK3 的國度頁）——
/// 上方紋章（框是勢力色）、名字與等級章（王國／城市勢力…）；一排數值小籤（聚落、臣屬、人口、兵力）；下面 Core 的說明每行配圖示。
/// </summary>
public partial class ObserverRoot
{
    private Control RealmOverview(int top, IReadOnlyList<string> lines)
    {
        var column = Column();
        var head = new HBoxContainer();
        head.AddThemeConstantOverride("separation", 10);
        var color = _hexMap.PoliticalRealmColor(top);
        head.AddChild(WarShield(top, color));
        var titles = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        titles.AddThemeConstantOverride("separation", 4);
        var capital = _world.Sites.Settlements.FirstOrDefault(s => s.Id == top);
        var rank = _hexMap.RealmRank(top); // 第 08-98 章：帝國、王國
        var kingdom = rank is not null;
        titles.AddChild(WarText(capital is null ? $"#{top}" : kingdom ? capital.Name + rank : TitledName(capital), 20, TempWarInk));
        var tier = _hexMap.SettlementScale.TryGetValue(top, out var scale) ? DemoSettlementHistory.TierName(scale.Tier) : "";
        var badges = new HFlowContainer();
        badges.AddThemeConstantOverride("h_separation", 4);
        badges.AddChild(Chip(kingdom ? "ic_stat_23" : "ic_stat_22", rank ?? $"{tier}勢力", "勢力的等級（勢力之首的層級；王國要有臣屬；帝國＝征服時代一統天下）", false));
        badges.AddChild(new ColorRect { Color = color, CustomMinimumSize = new Vector2(60, 12), SizeFlagsVertical = SizeFlags.ShrinkCenter, TooltipText = "地圖上的勢力色" });
        titles.AddChild(badges);
        head.AddChild(titles);
        column.AddChild(head);

        var members = _world.Sites.Settlements.Where(s => !s.IsRuin && _hexMap.Territory.RealmOf(s.Id) == top).Select(s => s.Id).ToList();
        var people = members.Sum(id => _world.SettlementPopulation(id));
        var army = members.Sum(id => DemoRealms.Army(_world.SettlementPopulation(id)) + _world.CombatForceOf(id).Soldiers);
        var direct = _hexMap.Territory.VassalsOf(top).Count();
        var stats = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        stats.AddThemeConstantOverride("h_separation", 4);
        stats.AddThemeConstantOverride("v_separation", 4);
        stats.AddChild(Chip("ic_stat_12", $"聚落 {members.Count}", "勢力裡所有有人的聚落（含臣屬的臣屬）", false));
        stats.AddChild(Chip("ic_stat_13", $"直屬臣屬 {direct}", "直接向首都效忠的聚落", false));
        stats.AddChild(Chip("ic_stat_01", $"人口 {N(people)}", "勢力裡所有聚落的人口", false));
        stats.AddChild(Chip("b12_ic_cat_military", $"兵力 {N(army)}", "戰時徵兵＋常備士兵", false));
        if (_hexMap.WarFronts.Any(f => f.AttackerRealm == top || f.DefenderRealm == top))
            stats.AddChild(Chip("b11_sym_battle", "交戰中", "這個勢力正在打仗（見「戰況」）", true));
        column.AddChild(stats);
        column.AddChild(new HSeparator());
        column.AddChild(DetailRows(lines));
        return column;
    }
}
