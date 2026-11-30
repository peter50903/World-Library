using System.Text.RegularExpressions;
using Godot;
using WorldSimulation.Core.World.Demo;

namespace WorldSimulation.GodotClient;

/// <summary>
/// 第 08-88 章（使用者 2026-11-30：比對大戰略遊戲、盡量視覺化）：信仰視窗（參考 CK3 的信仰介面）——
/// ① 狂熱度量尺（低紅高金）＋各項來源的小籤；② 聖地卡（握著它的信仰符號、狀態章、所有奉它為聖地的信仰符號）；
/// ③ 信條與教義改成兩欄卡片（名稱、說明、在這個世界裡的作用）；與其他信仰的關係改成彩色小籤（敵對紅、誤入歧途橘）；
/// ④ 信徒分布改成長條；⑤ 其他各行配圖示。
/// </summary>
public partial class ObserverRoot
{
    /// <summary>狂熱度量尺＋來源小籤（失傳的信仰不畫）。</summary>
    private Control FervorSection(int faithId)
    {
        var (value, factors) = _world.FaithFervor(faithId);
        var box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 3);
        var head = new HBoxContainer();
        head.AddThemeConstantOverride("separation", 8);
        if (SmallIcon("ic_stat_16", 22) is { } icon)
            head.AddChild(icon);
        head.AddChild(WarText($"狂熱度 {value}", 17, TempWarInk));
        var color = new Color(0.75f, 0.20f, 0.12f).Lerp(new Color(0.85f, 0.65f, 0.15f), value / 100f);
        var bar = new MiniBar { Value = value / 100f, BarColor = color, CustomMinimumSize = new Vector2(0, 12), SizeFlagsHorizontal = SizeFlags.ExpandFill,
            TooltipText = "狂熱度低的信仰容易分裂出異端，改宗時也守不住信徒" };
        bar.MouseFilter = MouseFilterEnum.Pass;
        head.AddChild(bar);
        box.AddChild(head);
        var chips = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        chips.AddThemeConstantOverride("h_separation", 4);
        chips.AddThemeConstantOverride("v_separation", 4);
        foreach (var (text, v) in factors)
            chips.AddChild(Chip(LineIcon(text), $"{text} {(v >= 0 ? "+" : "")}{v}", text, v < 0));
        box.AddChild(chips);
        return box;
    }

    /// <summary>聖地卡：握著它的信仰符號、聖地名、狀態章、所有奉它為聖地的信仰（符號，點一下看那個信仰）、看聖地。</summary>
    private Control HolySiteCard(DemoFaith shown, DemoFaithState state)
    {
        var card = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        card.AddThemeStyleboxOverride("panel", ArtAssets.Track(new StyleBoxFlat
        {
            BgColor = new Color(0.98f, 0.92f, 0.74f, 0.75f), BorderColor = new Color(0.75f, 0.58f, 0.20f),
            BorderWidthLeft = 2, BorderWidthRight = 2, BorderWidthTop = 2, BorderWidthBottom = 2,
            CornerRadiusTopLeft = 5, CornerRadiusTopRight = 5, CornerRadiusBottomLeft = 5, CornerRadiusBottomRight = 5,
            ContentMarginLeft = 8, ContentMarginRight = 8, ContentMarginTop = 6, ContentMarginBottom = 6
        }));
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 10);
        card.AddChild(row);
        var holy = _world.Sites.Settlements.FirstOrDefault(s => s.Id == shown.HolySite);
        var holder = holy is null ? null : state.KeeperOf(holy.Id); // 第 08-94 章：持有信仰（只在聖地之戰打贏時換人）
        row.AddChild(holder is { } h ? FaithSignControl(h, 44) : Swatch(new Color(0.55f, 0.50f, 0.42f)));
        var text = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        text.AddThemeConstantOverride("separation", 3);
        text.AddChild(WarText(holy is null ? "聖地：—" : $"聖地：{TitledName(holy)}", 17, new Color(0.45f, 0.30f, 0.05f)));
        var status = new HFlowContainer();
        status.AddThemeConstantOverride("h_separation", 4);
        var mine = holder == shown.Id;
        status.AddChild(Chip(mine ? "ic_stat_16" : "ic_stat_31",
            holy is null || holy.IsRuin ? "已成遺跡" : mine ? "在信徒手中" : holder is { } other && state.Faith(other) is { } of ? $"在「{of.Name}」手中" : "無人信奉",
            "聖地在手狂熱度 +30，失去聖地 −20（第 08-82 章）", !mine));
        // 第 08-94 章：每座聖地每 100 年只能被打一次聖地之戰，打完鎖到下一個百年。
        if (holy is not null)
        {
            var open = state.HolySiteOpen(holy.Id, _world.CommittedWeeks + 1);
            var century = DemoFaiths.CenturyOf(_world.CommittedWeeks + 1);
            status.AddChild(Chip(open ? "b11_sym_battle" : "ic_stat_35", open ? "這個百年可發動聖地之戰" : $"已鎖定・第 {(century + 1) * 100 + 1} 年解鎖",
                "每座聖地每 100 年只能被打一次聖地之戰；打完（不管輸贏）鎖到下一個百年，平時不會易手", false));
        }
        var rivals = state.Faiths.Where(f => f.ExtinctWeek == 0 && f.HolySite == shown.HolySite).OrderBy(f => f.Id).ToList();
        if (rivals.Count >= 2)
            status.AddChild(Chip("b11_sym_battle", $"{rivals.Count} 個信仰爭奪", string.Join("、", rivals.Select(f => f.Name)), true));
        text.AddChild(status);
        if (rivals.Count >= 2)
        {
            var signs = new HFlowContainer();
            signs.AddThemeConstantOverride("h_separation", 4);
            foreach (var rival in rivals)
            {
                var id = rival.Id;
                var pick = new Button { Flat = true, FocusMode = FocusModeEnum.None, TooltipText = $"{rival.Name}（點一下看）", CustomMinimumSize = new Vector2(30, 30) };
                var sign = FaithSignControl(id, 26);
                sign.MouseFilter = MouseFilterEnum.Ignore;
                pick.AddChild(sign);
                pick.Pressed += () =>
                {
                    _faithShown = id;
                    RefreshFaithWindow();
                };
                signs.AddChild(pick);
            }
            text.AddChild(signs);
        }
        row.AddChild(text);
        if (holy is not null)
        {
            var go = new Button { Text = "看聖地", FocusMode = FocusModeEnum.None, SizeFlagsVertical = SizeFlags.ShrinkCenter };
            var (column, rowAt) = (holy.Column, holy.Row);
            var faithId = shown.Id;
            go.Pressed += () =>
            {
                CloseModal();
                ShowFaithOnMap(faithId);
                _hexMap.FocusCell(_world.Map.GetCell(column, rowAt));
            };
            row.AddChild(go);
        }
        return card;
    }

    private static readonly Regex FollowerLine = new(@"^・(.+?)　(\d+) 人", RegexOptions.Compiled);

    /// <summary>Core 信仰頁的一個分頁：信條與教義→兩欄卡片、關係→彩色小籤、信徒分布→長條、其他→圖示列。</summary>
    private Control FaithTabVisual(DemoDetailTab tab)
    {
        var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", 4);
        var lines = (tab.Title == "信條" ? tab.Lines.Skip(1) : tab.Lines).ToList();
        var plain = new List<string>();
        GridContainer? cards = null;
        PanelContainer? lastCard = null;
        var most = lines.Select(l => FollowerLine.Match(l)).Where(m => m.Success).Select(m => long.Parse(m.Groups[2].Value)).DefaultIfEmpty(1).Max();
        void Flush()
        {
            if (plain.Count == 0)
                return;
            column.AddChild(DetailRows(plain));
            plain.Clear();
        }
        foreach (var raw in lines)
        {
            var line = raw.TrimEnd();
            if (line.StartsWith("狂熱度 ", StringComparison.Ordinal))
                continue; // 上面已經畫成量尺
            if (line is "核心信條：" or "教義與戒律：")
            {
                Flush();
                column.AddChild(WarText(line.TrimEnd('：'), 16, TempWarInk));
                cards = new GridContainer { Columns = 2, SizeFlagsHorizontal = SizeFlags.ExpandFill };
                cards.AddThemeConstantOverride("h_separation", 6);
                cards.AddThemeConstantOverride("v_separation", 6);
                column.AddChild(cards);
                continue;
            }
            if (cards is not null && line.StartsWith("・", StringComparison.Ordinal))
            {
                var colon = line.IndexOf('：');
                lastCard = TenetCard(colon > 0 ? line[1..colon] : line[1..], colon > 0 ? line[(colon + 1)..] : "");
                cards.AddChild(lastCard);
                continue;
            }
            if (lastCard is not null && line.StartsWith("　（在這個世界裡：", StringComparison.Ordinal))
            {
                var effect = WrapLabel("⚙ " + line.Trim().TrimStart('（').TrimEnd('）'));
                effect.AddThemeFontSizeOverride("font_size", 12);
                effect.AddThemeColorOverride("font_color", new Color(0.25f, 0.40f, 0.20f));
                (lastCard.GetChild(0) as VBoxContainer)?.AddChild(effect);
                continue;
            }
            if (line.StartsWith("與其他信仰：", StringComparison.Ordinal))
            {
                Flush();
                column.AddChild(WarText("與其他信仰", 14, TempWarInk));
                var flow = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
                flow.AddThemeConstantOverride("h_separation", 4);
                flow.AddThemeConstantOverride("v_separation", 4);
                foreach (var item in line["與其他信仰：".Length..].Split('、', StringSplitOptions.RemoveEmptyEntries))
                    flow.AddChild(Chip(item.Contains("敵對", StringComparison.Ordinal) ? "b11_sym_battle" : "ic_stat_16", item,
                        item.Contains("敵對", StringComparison.Ordinal) ? "敵對：可能發動聖戰" : "誤入歧途：同源的信仰", item.Contains("敵對", StringComparison.Ordinal)));
                column.AddChild(flow);
                continue;
            }
            if (FollowerLine.Match(line) is { Success: true } follower)
            {
                Flush();
                var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, TooltipText = line };
                row.AddThemeConstantOverride("separation", 6);
                var name = WarText(follower.Groups[1].Value, 14, TempWarInk);
                name.CustomMinimumSize = new Vector2(120, 0);
                row.AddChild(name);
                row.AddChild(new MiniBar
                {
                    Value = long.Parse(follower.Groups[2].Value) / (float)Math.Max(1L, most), BarColor = new Color(0.45f, 0.28f, 0.55f),
                    CustomMinimumSize = new Vector2(0, 10), SizeFlagsHorizontal = SizeFlags.ExpandFill
                });
                row.AddChild(WarText($"{follower.Groups[2].Value} 人", 13, TempDetailDim));
                column.AddChild(row);
                continue;
            }
            cards = line.Length == 0 ? null : cards;
            if (line.Length > 0)
                plain.Add(line);
        }
        Flush();
        return column;
    }

    private static PanelContainer TenetCard(string title, string note)
    {
        var card = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, TooltipText = note };
        card.AddThemeStyleboxOverride("panel", ArtAssets.Track(new StyleBoxFlat
        {
            BgColor = new Color(0.93f, 0.88f, 0.96f, 0.55f), BorderColor = new Color(0.45f, 0.28f, 0.55f),
            BorderWidthLeft = 3, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
            CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4, CornerRadiusBottomLeft = 4, CornerRadiusBottomRight = 4,
            ContentMarginLeft = 8, ContentMarginRight = 6, ContentMarginTop = 4, ContentMarginBottom = 4
        }));
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 2);
        var name = WrapLabel("✦ " + title);
        name.AddThemeFontSizeOverride("font_size", 15);
        name.AddThemeColorOverride("font_color", new Color(0.36f, 0.16f, 0.45f));
        box.AddChild(name);
        if (note.Length > 0)
        {
            var desc = WrapLabel(note);
            desc.AddThemeFontSizeOverride("font_size", 12);
            desc.AddThemeColorOverride("font_color", new Color(0.30f, 0.24f, 0.18f));
            box.AddChild(desc);
        }
        card.AddChild(box);
        return card;
    }
}
