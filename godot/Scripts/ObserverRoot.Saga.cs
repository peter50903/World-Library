using System.Globalization;
using System.Text;
using Godot;
using WorldSimulation.Core.World.Demo;

namespace WorldSimulation.GodotClient;

/// <summary>
/// 第 05-1 章：右側「史書」分頁——文字史書（第 08-10e 章）直接顯示在遊戲裡：每個世界時代一卷，
/// 有大事、人物、英雄，終章列出最大的聚落、傳說物品、家族與勢力。
/// 第 05-2 章：名稱可以點（十字軍之王的名稱底線）——聚落：地圖移過去並開詳情；人物：人物頁（過世的人也打得開）；家族：家族頁。
/// 資料全部來自 Core <see cref="DemoSaga.WriteMarked"/>，只讀不改世界。分頁開著才重寫，而且每個世界年只重寫一次（快轉時不每週重算）。
/// </summary>
public partial class ObserverRoot
{
    private PanelContainer _sagaPanel = null!;
    private RichTextLabel _sagaText = null!;
    private Button _sagaToggle = null!;
    private (object? World, int Year) _sagaKey;

    private void BuildSaga()
    {
        _sagaPanel = new PanelContainer();
        Skin(_sagaPanel);
        _hud.AddChild(_sagaPanel);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 6);
        _sagaPanel.AddChild(column);
        column.AddChild(new Label { Text = "史書（名稱可以點）" });
        column.AddChild(SagaFilterRow()); // 第 08-86 章：分類篩選
        _sagaText = new RichTextLabel
        {
            BbcodeEnabled = true,
            ScrollActive = true,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SelectionEnabled = false
        };
        _sagaText.MetaClicked += meta => OnSagaMeta(meta.AsString());
        column.AddChild(_sagaText);
        _sagaPanel.Visible = false;
    }

    /// <summary>分頁開著才重寫；同一個世界、同一年只寫一次。</summary>
    private void RefreshSaga()
    {
        if (_sagaText is null || _rightView != RightView.Saga)
            return;
        var key = ((object?)_world, DemoSettlementHistory.YearOfDay(_world.Snapshot().DaysElapsed) * 16 + Array.IndexOf(SagaKinds, _sagaFilter ?? "") + 1);
        if (key == _sagaKey)
            return;
        _sagaKey = key;
        _sagaText.Text = SagaLayout(DemoSaga.WriteMarked(_world));
    }

    /// <summary>史書目錄：每一卷的標題與它在內文的段落位置（點目錄捲過去）。</summary>
    private readonly List<int> _sagaVolumeParagraphs = new();

    /// <summary>【TEMP】史書的要事：寫到這些字的大事以金色◆標出（王國、征服、英雄、傳說、信仰創立…）。</summary>
    private static readonly string[] TempSagaKeyWords =
    {
        "王國", "征服", "收服", "滅亡", "英雄", "傳說", "肅清", "攻克", "創立", "內戰", "篡位", "獨立", "第一", "世界進入", "王朝"
    };

    /// <summary>
    /// 【TEMP】第 08-58 章（使用者 2026-11-26：史書的字太不清楚）：史書配色。原本是給深色面板的淺色字（米白、金、灰），
    /// 面板改成羊皮紙後只剩 1.1～1.9 倍對比；改成深色墨水——內文深褐、卷名與要事深紅褐、年份深琥珀、統計深灰褐（羊皮紙中央 6.8～11 倍）。
    /// </summary>
    private const string SagaGold = "#6b2414", SagaInk = "#2b1d10", SagaDim = "#4a3f31", SagaYear = "#633800", SagaKey = "#1a0f05";

    /// <summary>
    /// 第 08-21 章（使用者 2026-11-17：史書排版不佳，沒有重點）：分頁裡的史書排版——
    /// 頂端一列各卷的目錄（點了捲到那一卷）；卷名與終章是金色大字；每條大事前面的年份上色、寫到王國征服英雄傳說等要事的整條加亮並標◆；
    /// 每卷末的統計（技術、各地、生死）縮小變淡；終章「某某：」的標籤加粗。文字內容與 Core 的史書相同。
    /// </summary>
    private string SagaLayout(IReadOnlyList<string> marked)
    {
        var body = new List<string>();
        var volumes = new List<(string Title, int Paragraph)>();
        var lastYear = "";
        foreach (var line in marked)
        {
            var plain = string.Concat(DemoSaga.Pieces(line).Select(p => p.Text));
            var code = SagaBbcode(line);
            if (plain.StartsWith("===", StringComparison.Ordinal))
            {
                body.Add($"[center][font_size=19][b][color={SagaGold}]{code.Trim('=', ' ')}[/color][/b][/font_size][/center]");
                continue;
            }
            if (plain.StartsWith("卷 ", StringComparison.Ordinal) || plain.StartsWith("終章", StringComparison.Ordinal))
            {
                var parts = code.Split('　', 2);
                var head = parts[0] + (plain.StartsWith("卷 ", StringComparison.Ordinal) && parts.Length > 1 ? "　" + parts[1].Split('　')[0] : "");
                var rest = parts.Length > 1 && plain.StartsWith("卷 ", StringComparison.Ordinal) ? string.Join("　", parts[1].Split('　').Skip(1)) : parts.Length > 1 ? parts[1] : "";
                body.Add("");
                volumes.Add((string.Concat(DemoSaga.Pieces(head).Select(p => p.Text)), body.Count));
                body.Add($"[font_size=20][b][color={SagaGold}]{head}[/color][/b][/font_size]");
                if (rest.Length > 0)
                    body.Add($"[i][color={SagaDim}]{rest}[/color][/i]");
                body.Add($"[color={SagaDim}]────────────────[/color]");
                continue;
            }
            if (plain.StartsWith("序", StringComparison.Ordinal))
            {
                body.Add($"[i][color={SagaInk}]{code}[/color][/i]");
                continue;
            }
            if (plain.StartsWith("　世人學會了", StringComparison.Ordinal) || plain.StartsWith("　各地：", StringComparison.Ordinal)
                || plain.StartsWith("　這些年裡", StringComparison.Ordinal) || plain.StartsWith("　另有", StringComparison.Ordinal))
            {
                body.Add($"[font_size=13][color={SagaDim}]{code}[/color][/font_size]");
                continue;
            }
            var year = System.Text.RegularExpressions.Regex.Match(code, "^　第 (\\d+) 年，");
            if (year.Success)
            {
                // 第 08-86 章（使用者 2026-11-30：盡量視覺化）：每條大事前面一個分類圖示（顏色分類，CK3／EU4 的事件分類），可以只看某一類。
                var (icon, iconColor, kind) = SagaKind(plain);
                if (_sagaFilter is { } only && only != kind)
                    continue;
                var key = TempSagaKeyWords.Any(k => plain.Contains(k, StringComparison.Ordinal));
                var text = code[year.Length..];
                var mark = (key ? $"[color={SagaGold}]◆[/color]" : "　") + $"[color={iconColor}]{icon}[/color] ";
                var color = key ? SagaKey : SagaInk;
                // 第 08-74 章（使用者 2026-11-29：粗體難以辨識）：重大事件不再整句粗體，只靠 ◆ 與深色字區分（CK3 史書也只強調名字、不整句加粗）。
                // 第 08-86 章：同一年只寫一次年份（小標），底下一條條是圖示＋大事。
                if (year.Groups[1].Value != lastYear)
                {
                    lastYear = year.Groups[1].Value;
                    body.Add($"[color={SagaYear}][b]第 {lastYear} 年[/b][/color]");
                }
                body.Add($"{mark}[color={color}]{text}[/color]");
                continue;
            }
            var label = System.Text.RegularExpressions.Regex.Match(code, "^　([^：\\[]{1,8})：");
            if (label.Success)
            {
                body.Add($"　[color={SagaGold}][b]{label.Groups[1].Value}[/b][/color]：[color={SagaInk}]{code[label.Length..]}[/color]");
                continue;
            }
            body.Add($"[color={SagaInk}]{code}[/color]");
        }
        // 目錄放最上面：卷名可以點，捲到那一卷。
        var toc = volumes.Count == 0 ? "" : $"[color={SagaDim}]目錄：[/color]" + string.Join($"[color={SagaDim}]　·　[/color]",
            volumes.Select((v, i) => $"[url=vol:{i}]{v.Title.Replace("[", "[lb]", StringComparison.Ordinal)}[/url]"));
        _sagaVolumeParagraphs.Clear();
        _sagaVolumeParagraphs.AddRange(volumes.Select(v => v.Paragraph + (toc.Length > 0 ? 1 : 0)));
        return (toc.Length > 0 ? toc + "\n" : "") + string.Join("\n", body);
    }

    /// <summary>第 08-86 章：史書篩選的分類（null＝全部）。</summary>
    private string? _sagaFilter;

    private static readonly string[] SagaKinds = { "戰爭", "信仰", "天災", "怪物", "發展", "人物" };

    /// <summary>第 08-86 章：一條大事的分類圖示、顏色、分類名（依內文關鍵字）。</summary>
    internal static (string Icon, string Color, string Kind) SagaKind(string text) => text switch
    {
        _ when Has(text, "宣戰", "征服", "戰爭", "攻陷", "內戰", "獨立", "擊敗", "叛", "議和", "王軍", "圍城") => ("⚔", "#8a1c10", "戰爭"),
        _ when Has(text, "信仰", "教派", "異端", "聖地", "改信", "祖靈") => ("✦", "#5b2a86", "信仰"),
        _ when Has(text, "地震", "龍捲", "隕石", "洪水", "天災", "瘟疫", "飢荒", "餓死", "挨餓") => ("⚡", "#b35a00", "天災"),
        _ when Has(text, "地下城", "怪物", "獸潮", "遠征", "討伐") => ("☠", "#5a1010", "怪物"),
        _ when Has(text, "時代", "英雄", "傳說", "即位", "為王", "繼承", "篡", "家族", "出生", "去世", "過世") => ("★", "#8a6200", "人物"),
        _ => ("▲", "#3c5a1e", "發展")
    };

    private static bool Has(string text, params string[] words) => words.Any(w => text.Contains(w, StringComparison.Ordinal));

    /// <summary>第 08-86 章：史書頂端的分類小籤（全部＋六類；彩色圖示，按一下只看那一類）。</summary>
    private Control SagaFilterRow()
    {
        var row = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddThemeConstantOverride("h_separation", 4);
        void Add(string? kind, string icon, string color)
        {
            var button = new Button { Text = $"{icon} {kind ?? "全部"}", ToggleMode = true, ButtonPressed = _sagaFilter == kind, FocusMode = FocusModeEnum.None };
            button.AddThemeColorOverride("font_color", new Color(color));
            button.AddThemeColorOverride("font_pressed_color", new Color(color));
            button.AddThemeColorOverride("font_hover_color", new Color(color));
            button.Pressed += () =>
            {
                _sagaFilter = kind;
                foreach (var other in row.GetChildren().OfType<Button>())
                    other.SetPressedNoSignal(other == button);
                _sagaKey = default;
                RefreshSaga();
            };
            row.AddChild(button);
        }
        Add(null, "≡", "#2b1d10");
        foreach (var kind in SagaKinds)
        {
            var (icon, color, _) = SagaKind(kind switch { "戰爭" => "戰爭", "信仰" => "信仰", "天災" => "天災", "怪物" => "怪物", "人物" => "英雄", _ => "" });
            Add(kind, icon, color);
        }
        return row;
    }

    /// <summary>有連結標記的一行 → BBCode（正文的 [ 跳脫；連結寫成 [url=種類:編號]）。</summary>
    private static string SagaBbcode(string marked)
    {
        var sb = new StringBuilder(marked.Length + 32);
        foreach (var piece in DemoSaga.Pieces(marked))
        {
            var text = piece.Text.Replace("[", "[lb]", StringComparison.Ordinal);
            if (piece.Kind == '\0')
                sb.Append(text);
            else
                sb.Append("[url=").Append(piece.Kind).Append(':').Append(piece.Id.ToString(CultureInfo.InvariantCulture)).Append(']')
                    .Append(text).Append("[/url]");
        }
        return sb.ToString();
    }

    /// <summary>點史書裡的名稱：s＝聚落、p＝人物、h＝家族。</summary>
    private void OnSagaMeta(string meta)
    {
        var parts = meta.Split(':', 2);
        if (parts.Length != 2 || !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var id))
            return;
        switch (parts[0])
        {
            case "vol" when id < _sagaVolumeParagraphs.Count:
                _sagaText.ScrollToParagraph(_sagaVolumeParagraphs[(int)id]); // 第 08-21 章：目錄
                break;
            case "s":
                FocusSettlement((int)id);
                break;
            case "p":
                ShowPersonDetail(id);
                break;
            case "h":
                ShowHouseDetail(id);
                break;
        }
    }

    /// <summary>冒煙測試用：目前史書分頁的文字（分頁沒開是空字串）。</summary>
    internal string SagaShown() => _rightView == RightView.Saga && _sagaText is not null ? _sagaText.GetParsedText() : string.Empty;
}
