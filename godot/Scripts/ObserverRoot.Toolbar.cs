using Godot;
using WorldSimulation.Core.World.Demo;

namespace WorldSimulation.GodotClient;

/// <summary>
/// 第 05 章 b 節：地圖模式（地形／糧食狀況）與工具列（情境、存讀檔、說明）。
/// 第 08-3 章：兩者併成左下一條功能列，與右下時間控制並排置底；另加「開發」視窗（原世界控制台的開發用資訊）。
/// 工具列按鈕開置中的疊加視窗（modal，不是作業系統視窗）；Esc 或 ✕ 關閉。只改畫面，不改世界。
/// 圖示是 GPT 交付素材（使用者選定保留圖上的英文字），按鈕提示是繁中；素材缺少時改顯示繁中文字。
/// </summary>
public partial class ObserverRoot
{
    private const int TempToolButtonSize = 64; // TEMP：工具列與地圖模式圖示按鈕邊長

    private Button _mapTerrainButton = null!;
    private Button _mapFoodButton = null!;
    private Button _mapLineageButton = null!; // 第 08-10a 章 V2
    private Button _mapCultureButton = null!; // 第 08-8 章 B1
    private Button _mapFaithButton = null!; // 第 08-8 章 B3
    private Button? _mapRealmButton; // 第 08-19 章
    private Button _mapKnowledgeButton = null!; // 第 08-10a 章 V4
    private string _foodLegendText = string.Empty;
    private RichTextLabel _foodLegend = null!;
    private PanelContainer _legendPanel = null!;
    private PanelContainer _toolbarPanel = null!;
    private Button _toolScenario = null!;
    private Button _toolSave = null!;
    private Button _toolHelp = null!;
    private Button _toolDev = null!;
    private Control _modalBackdrop = null!;
    private PanelContainer _modalPanel = null!;
    private Label _modalTitle = null!;
    private VBoxContainer _modalPageHost = null!;
    private readonly Dictionary<string, Control> _modalPages = new();
    private string? _modalOpen;

    private static void SkinBar(PanelContainer panel)
        => panel.AddThemeStyleboxOverride("panel", (StyleBox?)ArtAssets.ToolbarStyle() ?? TempPanelStyle());

    /// <summary>第 08-18i 章：功能列分組的間隔（左右留白＋一條細線）。</summary>
    private static Control GroupGap()
    {
        var box = new HBoxContainer();
        box.AddThemeConstantOverride("separation", 0);
        box.AddChild(new Control { CustomMinimumSize = new Vector2(10, 0) });
        box.AddChild(new VSeparator());
        box.AddChild(new Control { CustomMinimumSize = new Vector2(10, 0) });
        return box;
    }

    private static Button ToolButton(string iconPath, string fallbackText, string tooltip)
    {
        var button = new Button
        {
            TooltipText = tooltip,
            CustomMinimumSize = new Vector2(TempToolButtonSize, TempToolButtonSize),
            FocusMode = Control.FocusModeEnum.None
        };
        SetButtonIcon(button, iconPath, fallbackText);
        button.Flat = button.Icon is not null; // 有圖示就讓木板底圖透出來。
        return button;
    }

    private void AddMapModeButtons(HBoxContainer row)
    {

        _mapTerrainButton = ToolButton(ArtAssets.UiMapTerrain, "地形", "地形模式：看山川地勢——平原、森林、丘陵、高山、河流與海（不塗勢力色，只留國界線）");
        _mapTerrainButton.Pressed += () => SetMapMode(DemoHexMap.Mode.Terrain);
        row.AddChild(_mapTerrainButton);
        _mapFoodButton = ToolButton(ArtAssets.UiMapFood, "糧食",
            $"地圖模式：糧食狀況（依最近一週聚落帳；綠＝充足、黃＝緊張：存糧不足 {MapFoodStatus.TempTightWeeks} 週〔TEMP〕、紅＝飢餓、灰＝尚未結算）");
        _mapFoodButton.Pressed += () => SetMapMode(DemoHexMap.Mode.Food);
        _mapFoodButton.Visible = false; // 第 08-18k 章（試玩回饋 2026-11-11 之 5）：拿掉糧食檢視
        row.AddChild(_mapFoodButton);
        // 第 08-10a 章 V2：家系模式（圖示素材 UI_ICON_MAPMODE_LINEAGE 未到前顯示文字）。
        _mapLineageButton = ToolButton(ArtAssets.UiMapLineage, "家系",
            "家系模式：看每個聚落是從哪個開局的聚落分出去的（同一個顏色＝同一個祖先）");
        _mapLineageButton.Pressed += () => SetMapMode(DemoHexMap.Mode.Lineage);
        row.AddChild(_mapLineageButton);
        // 第 08-10a 章 V4：知識模式（圖示素材 UI_ICON_MAPMODE_KNOWLEDGE 未到前顯示文字）。
        _mapKnowledgeButton = ToolButton(ArtAssets.UiMapKnowledge, "知識",
            "知識模式：看誰的技術最多、擅長什麼（顏色＝擅長的領域，越深技術越多）");
        _mapKnowledgeButton.Pressed += () => SetMapMode(DemoHexMap.Mode.Knowledge);
        row.AddChild(_mapKnowledgeButton);
        // 第 08-8 章 B1：文化模式。
        _mapCultureButton = ToolButton(ArtAssets.UiMapCulture, "文化",
            "文化模式：看各地的人屬於哪個文化（每個顏色一個文化）");
        _mapCultureButton.Pressed += () => SetMapMode(DemoHexMap.Mode.Culture);
        row.AddChild(_mapCultureButton);
        // 第 08-8 章 B3：信仰模式。
        _mapFaithButton = ToolButton(ArtAssets.UiMapFaith, "信仰",
            "信仰模式：看各地的人信什麼（每個顏色一個信仰，灰色＝還沒有信仰）");
        _mapFaithButton.Pressed += () => SetMapMode(DemoHexMap.Mode.Faith);
        row.AddChild(_mapFaithButton);
        // 第 08-19 章：勢力模式。
        _mapRealmButton = ToolButton("", "勢力",
            "勢力模式：看誰統治哪裡（每個顏色一個勢力：國王連同歸附他的城鎮、村莊）");
        _mapRealmButton.Pressed += () => SetMapMode(DemoHexMap.Mode.Realm);
        row.AddChild(_mapRealmButton);
        // 第 08-60 章：模式說明只在滑鼠移到按鈕上時出現（按鈕本身不再另外跳出系統提示，免得兩個框疊在一起）。
        _modeHelpButtons.Clear();
        foreach (var (button, mode) in new[]
        {
            (_mapTerrainButton, DemoHexMap.Mode.Terrain), (_mapFoodButton, DemoHexMap.Mode.Food), (_mapLineageButton, DemoHexMap.Mode.Lineage),
            (_mapKnowledgeButton, DemoHexMap.Mode.Knowledge), (_mapCultureButton, DemoHexMap.Mode.Culture), (_mapFaithButton, DemoHexMap.Mode.Faith),
            (_mapRealmButton!, DemoHexMap.Mode.Realm)
        })
        {
            button.TooltipText = "";
            _modeHelpButtons.Add((button, mode));
        }
        _foodLegend = new RichTextLabel
        {
            BbcodeEnabled = true,
            FitContent = false, // 第 08-52 章：高度由 FitLegend 依內容算（自動長高會蓋到功能列）
            ScrollActive = false,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Pass, // 第 08-18i 章：圖例的名稱可以點
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        // 第 08-52 章（試玩回饋 2026-11-26 之 6：各模式的說明文字太不清楚）：圖例改成羊皮紙小框——模式名稱與一句話「看什麼」、
        // 顏色與記號代表什麼、點了會開什麼，最後一行是人口最多的幾個（色塊＋名稱，可以點）。
        _legendPanel = new PanelContainer { MouseFilter = MouseFilterEnum.Pass, Visible = false };
        _legendPanel.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = new Color(0.95f, 0.90f, 0.78f, 0.95f), BorderColor = new Color(0.36f, 0.25f, 0.12f), BorderWidthLeft = 2, BorderWidthTop = 2,
            BorderWidthRight = 2, BorderWidthBottom = 2, CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4, CornerRadiusBottomLeft = 4, CornerRadiusBottomRight = 4,
            ContentMarginLeft = 10, ContentMarginRight = 10, ContentMarginTop = 6, ContentMarginBottom = 6
        });
        _foodLegend.AddThemeColorOverride("default_color", TempInk);
        _foodLegend.AddThemeFontSizeOverride("normal_font_size", 14);
        _foodLegend.AddThemeFontSizeOverride("bold_font_size", 16);
        _legendPanel.AddChild(_foodLegend);
        _foodLegend.MetaClicked += meta => OpenLegendEntry(meta.AsString());
        // 第 08-18i 章：滑鼠移到圖例的某一項時，地圖上其他群淡化。
        _foodLegend.MetaHoverStarted += meta => _hexMap.FocusGroup = LegendGroup(meta.AsString());
        _foodLegend.MetaHoverEnded += _ => _hexMap.FocusGroup = null;
        var legend = string.Join("  ", new[] { FoodStatus.Ample, FoodStatus.Tight, FoodStatus.Starving, FoodStatus.Unsettled }
            .Select(s => $"[color=#{DemoHexMap.FoodStatusColor(s).ToHtml(false)}]■[/color] {MapFoodStatus.Label(s)}"));
        _foodLegendText = legend;
        _foodLegend.Text = _foodLegendText;
        _hud.AddChild(_legendPanel);
        // 第 08-21 章：預設是政治地圖的勢力模式（CK3）；第 08-25 章：既有的冒煙測試用地形模式（點一下就選到格）。
        SetMapMode(SmokeTerrainMode ? DemoHexMap.Mode.Terrain : DemoHexMap.Mode.Realm);
    }

    /// <summary>
    /// 第 08-18i 章（GPT 試玩回饋 06：看得出色塊不同，卻不知道每個顏色代表誰、也不容易確認目前模式）：
    /// 每個模式的圖例都以「目前模式」開頭；家系、文化、信仰、勢力列出人口最多的幾個（色塊＋名稱），名稱可以點（開那個文化、信仰、勢力或聚落）。
    /// </summary>
    private string LegendFor(DemoHexMap.Mode mode)
    {
        string Swatch(Color c, string name, string meta) => $"[color=#{c.ToHtml(false)}]■[/color] [url={meta}]{name}[/url]";
        IEnumerable<(int Key, long People)> Top(Func<int, int?> groupOf)
            => _hexMap.SettlementScale.Select(kv => (Group: groupOf(kv.Key), People: kv.Value.Item1)).Where(x => x.Group is not null && x.People > 0)
                .GroupBy(x => x.Group!.Value).Select(g => (g.Key, g.Sum(x => x.People))).OrderByDescending(x => x.Item2).ThenBy(x => x.Key).Take(TempLegendEntries);
        string Name(int siteId) => _world.Sites.Settlements.FirstOrDefault(s => s.Id == siteId) is { } site && _hexMap.SettlementScale.TryGetValue(siteId, out var scale)
            ? DemoSettlementHistory.TitledName(site, scale.Item2) : $"#{siteId}";
        IEnumerable<string> entries = mode switch
        {
            DemoHexMap.Mode.Culture => Top(id => _hexMap.CultureOf.TryGetValue(id, out var c) ? c : null)
                .Select(x => Swatch(_hexMap.CultureColor(x.Key), _hexMap.CultureNames.GetValueOrDefault(x.Key, "？"), $"culture:{x.Key}")),
            DemoHexMap.Mode.Faith => Top(id => _hexMap.FaithOf.TryGetValue(id, out var f) && f > 0 ? f : null)
                .Select(x => FaithIcon(x.Key) + Swatch(_hexMap.FaithColor(x.Key), _hexMap.FaithNames.GetValueOrDefault(x.Key, "？"), $"faith:{x.Key}")),
            DemoHexMap.Mode.Realm => Top(id => _hexMap.Territory.Realm.ContainsKey(id) ? _hexMap.Territory.RealmOf(id) : null)
                .Select(x => Swatch(_hexMap.RealmColor(x.Key), Name(x.Key), $"realm:{x.Key}")),
            DemoHexMap.Mode.Lineage => Top(id => DemoLineageMap.LineageRoot(_world.Sites, id))
                .Select(x => Swatch(_hexMap.LineageColor(x.Key), Name(x.Key) + "家系", $"site:{x.Key}")),
            _ => Array.Empty<string>()
        };
        var (title, what, how) = ModeHelp(mode);
        var top = mode switch
        {
            DemoHexMap.Mode.Food => _foodLegendText,
            DemoHexMap.Mode.Knowledge => KnowledgeLegend(),
            _ => entries.Any() ? "人口最多：" + string.Join("　", entries) : ""
        };
        return $"[b]{title}模式[/b]｜{what}\n{how}" + (top.Length > 0 ? "\n" + top : "");
    }

    /// <summary>
    /// 【TEMP】第 08-52 章：每個地圖模式的說明——名稱、一句話看什麼、顏色與記號代表什麼、點了會開什麼（圖例小框與按鈕提示共用）。
    /// </summary>
    private static (string Title, string What, string How) ModeHelp(DemoHexMap.Mode mode) => mode switch
    {
        DemoHexMap.Mode.Realm => ("勢力", "看誰統治哪裡",
            "同一個顏色＝同一個勢力（國王連同歸附他的城鎮、村莊）。深色粗線是勢力之間的國界，淡細線分出每個聚落直接管的地；"
            + "斜紋＝被敵軍佔領，暗紫色＝怪物的地盤。點空地看勢力、點聚落看聚落；點軍隊或比分條看戰況。"),
        DemoHexMap.Mode.Culture => ("文化", "看各地的人屬於哪個文化",
            "每個顏色是一個文化（聚落裡人數最多的那個）。文化會隨遷徙、通婚慢慢擴散，顏色的交界就是文化的交界。點空地或下面的名字看那個文化。"),
        DemoHexMap.Mode.Faith => ("信仰", "看各地的人信什麼",
            "每個顏色是一個信仰，分裂出來的信仰跟母信仰顏色相近；灰色＝還沒有信仰。斜紋＝這裡的人跟統治者信的不一樣（斜紋是統治者的信仰色）；"
            + "金色光圈＝聖地。點空地或下面的名字看那個信仰，它的聖地會閃。"),
        DemoHexMap.Mode.Knowledge => ("知識", "看誰的技術最多、技術從哪裡傳開",
            "顏色＝這個聚落最擅長的領域，越深學會的技術越多，灰色＝還沒有技術。點聚落看它會哪些技術。"),
        DemoHexMap.Mode.Lineage => ("家系", "看每個聚落是從哪個開局的聚落分出去的",
            "同一個顏色＝同一個祖先聚落分出來的子孫，地圖上寫著「某某家系」（祖先聚落的名字），看得出開拓的路線。點聚落看它的來歷。"),
        DemoHexMap.Mode.Food => ("糧食", "看哪裡在挨餓", "依最近一週的帳：綠＝充足、黃＝存糧快不夠、紅＝挨餓、灰＝還沒結算。"),
        _ => ("地形", "看山川地勢", "不塗勢力色、不寫國名，只留國界線：平原、森林、丘陵、高山、河流與海一目了然；地形影響農田、行軍與各地擅長的技術。點聚落看聚落。")
    };

    /// <summary>第 08-54 章：圖例裡的信仰符號（白色剪影染深一點的信仰色，羊皮紙上看得清楚）。</summary>
    private string FaithIcon(int faithId)
        => _hexMap.FaithSymbolsById.TryGetValue(faithId, out var symbol)
            ? $"[img width=18 height=18 color=#{_hexMap.FaithColor(faithId).Darkened(0.35f).ToHtml(false)}]res://assets/emblems/faith_{symbol}.png[/img]" : "";

    /// <summary>【TEMP】圖例最多列幾個。</summary>
    private const int TempLegendEntries = 6;

    private static int? LegendGroup(string meta)
        => meta.Split(':') is { Length: 2 } parts && int.TryParse(parts[1], out var id) ? id : null;

    private void OpenLegendEntry(string meta)
    {
        var parts = meta.Split(':');
        if (parts.Length != 2 || !int.TryParse(parts[1], out var id))
            return;
        switch (parts[0])
        {
            case "culture": ShowBeliefDetail(false, id); break;
            case "faith": OpenFaith(id); break; // 第 08-55 章：信仰視窗
            case "realm": ShowRealmDetail(id); break;
            case "site" when _world.Sites.Settlements.FirstOrDefault(s => s.Id == id) is { } site:
                _hexMap.FocusCell(_world.Map.GetCell(site.Column, site.Row));
                ShowDetailAt(site.Column, site.Row);
                break;
        }
    }

    /// <summary>第 08-18i 章：圖例跟著世界更新（人口排名會變）；只在文字變了才換。</summary>
    private void RefreshLegend()
    {
        if (_foodLegend is null)
            return;
        var text = LegendFor(_modeHelpShown ?? _hexMap.MapMode);
        if (text != _foodLegend.Text)
        {
            _foodLegend.Text = text;
            Callable.From(FitLegend).CallDeferred();
        }
    }

    private string KnowledgeLegend()
    {
        // 第 08-13 章：圖例列出目前地圖上出現的擅長領域（顏色越淡＝技術越少）；沒有技術的聚落另列。
        var domains = _hexMap.KnowledgeDomain.Values.Distinct().OrderBy(d => d, StringComparer.Ordinal).ToList();
        var parts = domains.Select(d => $"[color=#{DemoHexMap.DomainMapColor(d).ToHtml(false)}]■[/color] 擅長{DemoPlayerDetail.DomainName(d)}")
            .Append($"[color=#{DemoHexMap.DomainMapColor(null).ToHtml(false)}]■[/color] 尚無技術");
        return $"{string.Join("　", parts)}（顏色越淡技術越少）";
    }

    private void SetMapMode(DemoHexMap.Mode mode)
    {
        _hexMap.MapMode = mode;
        _hexMap.FocusGroup = null;
        // 目前模式全亮，另一顆變暗（扁平圖示按鈕沒有按下底色）。
        _mapTerrainButton.SelfModulate = mode == DemoHexMap.Mode.Terrain ? Colors.White : new Color(1, 1, 1, 0.5f);
        _mapFoodButton.SelfModulate = mode == DemoHexMap.Mode.Food ? Colors.White : new Color(1, 1, 1, 0.5f);
        if (_mapLineageButton is not null)
            _mapLineageButton.SelfModulate = mode == DemoHexMap.Mode.Lineage ? Colors.White : new Color(1, 1, 1, 0.5f);
        if (_mapKnowledgeButton is not null)
            _mapKnowledgeButton.SelfModulate = mode == DemoHexMap.Mode.Knowledge ? Colors.White : new Color(1, 1, 1, 0.5f);
        if (_mapCultureButton is not null)
            _mapCultureButton.SelfModulate = mode == DemoHexMap.Mode.Culture ? Colors.White : new Color(1, 1, 1, 0.5f);
        if (_mapFaithButton is not null)
            _mapFaithButton.SelfModulate = mode == DemoHexMap.Mode.Faith ? Colors.White : new Color(1, 1, 1, 0.5f);
        if (_mapRealmButton is not null)
            _mapRealmButton.SelfModulate = mode == DemoHexMap.Mode.Realm ? Colors.White : new Color(1, 1, 1, 0.5f);
        // 第 08-10a 章 V4：圖例跟著模式換（糧食狀況／知識）。
        if (_foodLegend is not null)
            _foodLegend.Text = LegendFor(mode);
        if (_foodLegend is not null)
            ApplyHudLayout();
    }

    private void BuildToolbar(Control scenarioPage, Control savePage, Control devPage)
    {
        _toolbarPanel = new PanelContainer();
        SkinBar(_toolbarPanel);
        _hud.AddChild(_toolbarPanel);
        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 8);
        _toolbarPanel.AddChild(row);
        AddMapModeButtons(row); // 第 08-3 章：地圖模式併入同一條功能列。第 08-5 章：不畫分隔線（使用者 2026-10-23）。
        // 第 08-18i 章（GPT 試玩回饋 05）：地圖模式與世界功能分兩組（中間留間隔）。
        row.AddChild(GroupGap());

        _toolScenario = ToolButton(ArtAssets.UiScenario, "情境", "情境與新世界（世界種子、歷史種子、TEMP 示範情境）");
        _toolScenario.Pressed += () => ToggleModal("scenario");
        row.AddChild(_toolScenario);
        _toolSave = ToolButton(ArtAssets.UiSave, "存讀檔", "存檔／讀檔（TEMP 三個存檔槽）");
        _toolSave.Pressed += () => ToggleModal("save");
        row.AddChild(_toolSave);
        _toolHelp = ToolButton(ArtAssets.UiHelp, "說明", "說明與快捷鍵");
        _toolHelp.Pressed += () => ToggleModal("help");
        row.AddChild(_toolHelp);
        // 第 08 章 b 節：年度圖表（圖示 UI_ICON_CHART 尚待製作，缺少時顯示文字）。
        _toolChart = ToolButton(ArtAssets.UiChart, "圖表", "年度圖表：人口、出生死亡、遷徙、糧食採收與缺口（點某年看該年事件）");
        _toolChart.Pressed += () => ToggleModal("chart");
        _toolChart.Visible = false; // 第 08-18k 章：拿掉年度圖表
        row.AddChild(_toolChart);
        // 第 08-19c 章：世界法則（WorldBox 式的規則開關）。
        var laws = ToolButton(ArtAssets.UiLaws, "法則", "世界法則：開關天災、地下城與怪物、叛亂與獨立、野獸襲擊");
        laws.Pressed += () => ToggleModal("laws");
        row.AddChild(laws);
        // 第 08-47 章：戰爭總覽（參考 CK3 的戰爭視窗）。
        var war = ToolButton("res://assets/ui/ui_icon_war.png", "戰爭", "戰爭總覽：進行中的征服戰爭——雙方、目標、戰況、戰爭分數、會戰與佔領；最近結束的戰爭");
        war.Pressed += () => ToggleModal("war");
        row.AddChild(war);
        // 第 08-55 章：信仰視窗（參考 CK3 的信仰介面；圖示 UI_ICON_FAITH 交件前顯示文字）。
        var faithWindow = ToolButton("res://assets/ui/ui_icon_faith.png", "信仰", "信仰：全世界的信仰依家族排列——符號、顏色、信徒、聖地在誰手裡、信條與教義、歷史");
        faithWindow.Pressed += () => ToggleModal("faith");
        row.AddChild(faithWindow);
        // 第 08-3 章：開發資訊（原右側世界控制台：狀態、帳目、診斷、逐日推進、週結算文字）。
        _toolDev = ToolButton(ArtAssets.UiDev, "開發", "開發資訊：世界狀態、本週帳目、糧食診斷、逐日推進與週結算文字（開發用）");
        _toolDev.Pressed += () => ToggleModal("dev");
        row.AddChild(_toolDev);
        // 第 08-75 章（使用者 2026-11-29：不需要有開發者功能）：「開發資訊」與「開發工具」兩個按鈕拿掉（視窗留給冒煙測試）；
        // 家系模式改成一般的地圖模式，一直顯示（第 08-71 章起它跟勢力模式一樣寫家系名稱）。
        // 第 08-72 章：知識模式的按鈕一律不顯示。
        _mapKnowledgeButton.Visible = false;
        _toolDev.Visible = false;

        BuildModalHost();
        BuildHoldingPage(); // 第 08-33 章：領地大圖（從聚落詳情打開）
        BuildWarPage(); // 第 08-47 章：戰爭總覽
        BuildFaithPage(); // 第 08-55 章：信仰視窗
        AddModalPage("scenario", "情境與新世界", scenarioPage);
        AddModalPage("save", "存檔／讀檔", savePage);
        AddModalPage("chart", "年度圖表", BuildYearChartPage());
        AddModalPage("laws", "世界法則", _lawsPage);
        AddModalPage("dev", "開發資訊", devPage);
        AddModalPage("help", "說明", new Label
        {
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Text = string.Join("\n", new[]
            {
                "【快捷鍵】",
                "空白鍵：播放／暫停",
                $"數字鍵 1～{PlaybackClock.TempDaysPerSecondOptions.Count}：切換速度（每秒 {string.Join("／", PlaybackClock.TempDaysPerSecondOptions)} 天，TEMP）",
                "Esc：關閉視窗或左側詳情",
                "",
                "【地圖】",
                "滾輪放大／縮小，按住滑鼠中鍵拖曳，左鍵點聚落、名牌或勢力範圍開左側詳情。",
                "左下地圖模式：地形（預設）、文化、信仰、勢力。",
                "點地圖：點聚落或名牌開聚落；點勢力範圍裡的空地，照地圖模式選到聚落、勢力、文化或信仰，在同一處再點一次往上一層；點怪物的地盤開地下城；荒野與海不選。選到的整片範圍會框起來。",
                "",
                "【介面】",
                "頂部：世界時代、人口、糧食、本週出生／死亡、日期；♪ 開關背景音樂；右上「聚落清單」「編年史」「史書」切換右側面板，再按一次收合。",
                "右側史書：把這個世界的歷史寫成一頁——每個時代一卷，有大事、人物與英雄，最後列出傳說物品、家族與勢力。",
                "右側聚落清單：上方世界總覽；聚落依人口排序，色塊＝糧食狀況；點一列地圖置中並開詳情（現況、代表人物、技術、研究、歷史分頁）；遺跡另列在下方。",
                "右側編年史：依年份列出重大事件（新的在上）；勾「一般事件」或用「類型」選單篩選；點聚落名稱定位地圖；較早的年份每 10 年折疊，點一下展開；點「本年出生…」列出各聚落。",
                "右下：時間控制（播放、+1 日、5 檔速度）。左下功能列：地圖模式（地形／家系：聚落與採集範圍依源自哪個開局聚落著色／知識：依已習得的技術數著色／文化：依主要文化著色／信仰／勢力）、情境與新世界、存讀檔、說明、世界法則、開發資訊。",
                "",
                "所有人口、糧食與門檻都是 TEMP 示範值；介面操作不會改變世界。"
            })
        });
    }

    private void BuildModalHost()
    {
        // 半透明遮罩擋住地圖點擊；視窗置中。
        _modalBackdrop = new ColorRect { Color = new Color(0, 0, 0, 0.45f), Visible = false, MouseFilter = MouseFilterEnum.Stop };
        _hud.AddChild(_modalBackdrop);
        _modalBackdrop.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _modalBackdrop.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
                CloseModal();
        };
        var center = new CenterContainer { MouseFilter = MouseFilterEnum.Ignore };
        _modalBackdrop.AddChild(center);
        center.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _modalPanel = new PanelContainer();
        Skin(_modalPanel);
        center.AddChild(_modalPanel);
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 10);
        _modalPanel.AddChild(column);
        var header = new HBoxContainer();
        column.AddChild(header);
        _modalTitle = new Label { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _modalTitle.AddThemeFontSizeOverride("font_size", 20);
        header.AddChild(_modalTitle);
        var close = new Button { Text = "✕", TooltipText = "關閉（Esc）" };
        close.Pressed += CloseModal;
        header.AddChild(close);
        var scroll = new ScrollContainer
        {
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        column.AddChild(scroll);
        _modalPageHost = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        scroll.AddChild(_modalPageHost);
    }

    private void AddModalPage(string key, string title, Control page)
    {
        page.Visible = false;
        page.SetMeta("modal_title", title);
        _modalPageHost.AddChild(page);
        _modalPages[key] = page;
    }

    private void ToggleModal(string key)
    {
        if (_modalOpen == key)
        {
            CloseModal();
            return;
        }
        _modalOpen = key;
        foreach (var (name, page) in _modalPages)
            page.Visible = name == key;
        _modalTitle.Text = (string)_modalPages[key].GetMeta("modal_title");
        _modalBackdrop.Visible = true;
        SizeModal();
        if (key == "save")
            RefreshSlots();
        if (key == "chart")
            RefreshYearChart();
        if (key == "laws")
            RefreshLaws();
        if (key == "war")
            RefreshWarWindow(); // 第 08-47 章
        if (key == "faith")
            RefreshFaithWindow(); // 第 08-55 章
    }

    /// <summary>第 08-19c 章：世界法則頁（每條法則一個勾選框；改了從下一個結算週起生效）。</summary>
    private readonly VBoxContainer _lawsPage = new() { SizeFlagsHorizontal = SizeFlags.ExpandFill };

    /// <summary>
    /// 第 08-6c 章：世界法則視窗最上面的世界時代——目前的時代與預定到哪一年，下拉選單選自動輪替或指定一個時代
    /// （從下一個結算週起生效，指定的時代一直持續到改回自動輪替；存檔記下）。
    /// </summary>
    private void AddAgeSection()
    {
        var title = new Label { Text = "世界時代" };
        title.AddThemeFontSizeOverride("font_size", 18);
        _lawsPage.AddChild(title);
        _lawsPage.AddChild(AgeTimeline()); // 第 08-89 章：時代年表色帶
        _lawsPage.AddChild(new Label { Text = AgeNowText(), AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = SizeFlags.ExpandFill });
        var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var picker = new OptionButton { FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill, TooltipText = "自動輪替或指定一個時代" };
        picker.AddThemeFontSizeOverride("font_size", 16);
        picker.AddItem("自動輪替（每 30～60 年換一個時代）", 0);
        foreach (var age in Enum.GetValues<DemoAge>())
            picker.AddItem($"指定：{DemoAges.Name(age)}（{DemoAges.Description(age)}）", (int)age + 1);
        picker.Select(_world.AgeSetting is { } chosen ? (int)chosen + 1 : 0);
        var state = new Label();
        picker.ItemSelected += index =>
        {
            _world.AgeSetting = index == 0 ? null : (DemoAge)(int)(index - 1);
            PlayUi("ui_toggle_on");
            state.Text = "（下次結算生效）";
        };
        row.AddChild(picker);
        row.AddChild(state);
        _lawsPage.AddChild(row);
        _lawsPage.AddChild(new Label
        {
            Text = "　指定的時代從下一個結算週起開始，一直持續到改回自動輪替；改回之後接回輪替表上那時的時代。",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        });
        _lawsPage.AddChild(new HSeparator());
    }

    /// <summary>第 08-89 章：世界法則的圖示（依法則種類）。</summary>
    private static string LawIcon(string key) => key switch
    {
        "wars" => "b11_sym_battle",
        "monsters" => "ic_stat_33",
        "disasters" => "ic_stat_31",
        "beasts" => "ic_stat_28",
        _ when key.Contains("faith", StringComparison.Ordinal) || key.Contains("relig", StringComparison.Ordinal) => "ic_stat_16",
        _ when key.Contains("cult", StringComparison.Ordinal) => "ic_stat_15",
        _ when key.Contains("rebel", StringComparison.Ordinal) || key.Contains("seces", StringComparison.Ordinal) => "ic_stat_13",
        _ when key.Contains("know", StringComparison.Ordinal) || key.Contains("tech", StringComparison.Ordinal) => "ic_stat_14",
        _ => "ic_stat_22"
    };

    /// <summary>
    /// 第 08-89 章：時代年表色帶——從第 1 年到預定的最後一年，每個時代一段（顏色同頂部列的時代徽章），目前這年畫一條金線；滑鼠移上去看時代與年份。
    /// </summary>
    private Control AgeTimeline()
    {
        var spans = _world.Ages();
        var box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        if (spans.Count == 0)
            return box;
        var first = spans[0].FromYear;
        var last = Math.Max(spans[^1].ToWeek == DemoAges.Forever ? spans[^1].FromYear + 30 : spans[^1].ToYear, first + 1);
        var now = DemoSettlementHistory.YearOfDay(Math.Max(1, _world.Snapshot().DaysElapsed));
        var strip = new HBoxContainer { CustomMinimumSize = new Vector2(0, 18), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        strip.AddThemeConstantOverride("separation", 1);
        foreach (var span in spans)
        {
            var to = span.ToWeek == DemoAges.Forever ? last : Math.Min(span.ToYear, last);
            var current = span.FromYear <= now && now <= to;
            var piece = new ColorRect
            {
                Color = current ? AgeColor(span.Age).Lightened(0.15f) : AgeColor(span.Age), SizeFlagsHorizontal = SizeFlags.ExpandFill,
                SizeFlagsStretchRatio = Math.Max(1, to - span.FromYear + 1), MouseFilter = MouseFilterEnum.Pass,
                TooltipText = $"{DemoAges.Name(span.Age)}：第 {span.FromYear}～{(span.ToWeek == DemoAges.Forever ? "（指定，不再輪替）" : span.ToYear.ToString(System.Globalization.CultureInfo.InvariantCulture))} 年"
                    + (current ? "（現在）" : "")
            };
            strip.AddChild(piece);
        }
        box.AddChild(strip);
        var legend = new Label { Text = $"第 {first} 年 → 第 {now} 年（現在）→ 預定到第 {last} 年", HorizontalAlignment = HorizontalAlignment.Center };
        legend.AddThemeFontSizeOverride("font_size", 12);
        legend.AddThemeColorOverride("font_color", new Color(0.40f, 0.32f, 0.22f));
        box.AddChild(legend);
        return box;
    }

    /// <summary>第 08-6c 章：目前的時代一句（指定的不再輪替；剛改過設定的下次結算照新設定）。</summary>
    private string AgeNowText()
    {
        var current = _world.Ages()[^1];
        var tail = current.ToWeek == DemoAges.Forever ? "已指定，不會再輪替。"
            : current.ToWeek <= _world.CommittedWeeks ? "下次結算起照新的設定。"
            : $"預定到第 {current.ToYear} 年，之後輪替到其他時代。";
        return $"目前：{DemoAges.Name(current.Age)}——{DemoAges.Description(current.Age)}。{tail}";
    }

    private void RefreshLaws()
    {
        foreach (var child in _lawsPage.GetChildren())
        {
            _lawsPage.RemoveChild(child);
            child.QueueFree();
        }
        AddAgeSection(); // 第 08-6c 章：世界時代
        _lawsPage.AddChild(new Label
        {
            Text = "勾選的法則會在世界裡發生。改了之後從下一個結算週起生效，存檔會記下目前的法則。",
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        });
        foreach (var (key, name, description, on) in _world.Laws.Entries)
        {
            // 第 08-18i 章（GPT 試玩回饋 14：說明灰得像停用、切換後不確定何時生效）：每條右邊明寫開啟／關閉，切換後同一列寫「下次結算生效」。
            // 第 08-89 章：每條法則一張卡（圖示、名字、開關、說明；關閉的卡變淡）。
            var card = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            card.AddThemeStyleboxOverride("panel", ArtAssets.Track(new StyleBoxFlat
            {
                BgColor = new Color(0.98f, 0.94f, 0.84f, 0.6f), BorderColor = new Color(0.55f, 0.42f, 0.25f),
                BorderWidthLeft = 3, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
                CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4, CornerRadiusBottomLeft = 4, CornerRadiusBottomRight = 4,
                ContentMarginLeft = 8, ContentMarginRight = 8, ContentMarginTop = 4, ContentMarginBottom = 4
            }));
            card.Modulate = on ? Colors.White : new Color(1f, 1f, 1f, 0.65f);
            var cardBox = new VBoxContainer();
            card.AddChild(cardBox);
            var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            row.AddThemeConstantOverride("separation", 8);
            if (SmallIcon(LawIcon(key), 24) is { } lawIcon)
                row.AddChild(lawIcon);
            var box = new CheckBox { Text = name, ButtonPressed = on, FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill };
            box.AddThemeFontSizeOverride("font_size", 16);
            var state = new Label { Text = on ? "開啟" : "關閉" };
            state.AddThemeColorOverride("font_color", on ? new Color(0.10f, 0.32f, 0.08f) : new Color(0.52f, 0.10f, 0.06f));
            box.Toggled += pressed =>
            {
                _world.Laws = _world.Laws.With(key, pressed);
                PlayUi(pressed ? "ui_toggle_on" : "ui_toggle_off");
                state.Text = (pressed ? "開啟" : "關閉") + "（下次結算生效）";
                state.AddThemeColorOverride("font_color", pressed ? new Color(0.10f, 0.32f, 0.08f) : new Color(0.52f, 0.10f, 0.06f));
                card.Modulate = pressed ? Colors.White : new Color(1f, 1f, 1f, 0.65f);
            };
            row.AddChild(box);
            row.AddChild(state);
            cardBox.AddChild(row);
            var note = new Label { Text = description, AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = SizeFlags.ExpandFill };
            note.AddThemeFontSizeOverride("font_size", 13);
            note.AddThemeColorOverride("font_color", new Color(0.30f, 0.24f, 0.18f));
            cardBox.AddChild(note);
            _lawsPage.AddChild(card);
        }
    }

    private void CloseModal()
    {
        _modalOpen = null;
        _modalBackdrop.Visible = false;
    }

    private void SizeModal()
    {
        if (_modalBackdrop is null || !_modalBackdrop.Visible)
            return;
        var size = _hud.Size;
        if (_modalOpen == "holding")
        {
            // 第 08-33 章：領地大圖用大視窗；圖的高度要給定（視窗內容在捲動容器裡）。
            var panel = new Vector2(Math.Min(TempHoldingWindowWidth, size.X - 32f), Math.Min(TempHoldingWindowHeight, size.Y - 64f));
            _modalPanel.CustomMinimumSize = panel;
            _holdingPage.CustomMinimumSize = new Vector2(0, Math.Max(200f, panel.Y - 80f));
            return;
        }
        if (_modalOpen == "faith")
        {
            // 第 08-55 章：左右兩欄各自捲動，頁面要給定高度。
            var panel = new Vector2(Math.Min(TempFaithWindowWidth, size.X - 32f), Math.Min(TempFaithWindowHeight, size.Y - 64f));
            _modalPanel.CustomMinimumSize = panel;
            _faithPage.CustomMinimumSize = new Vector2(0, Math.Max(240f, panel.Y - 80f));
            return;
        }
        if (_modalOpen == "war")
        {
            _modalPanel.CustomMinimumSize = new Vector2(Math.Min(TempWarWindowWidth, size.X - 32f), Math.Min(TempWarWindowHeight, size.Y - 64f)); // 第 08-47 章
            return;
        }
        _modalPanel.CustomMinimumSize = new Vector2(Math.Min(640f, size.X - 32f), Math.Min(520f, size.Y - 96f)); // TEMP
    }

    /// <summary>【TEMP】第 08-52 章：圖例小框的寬上限與預設高（排好字之後依內容調整，最高 TempLegendMaxHeight）；第 08-60 章改成滑鼠移入的說明框，寬 560、最高 220。</summary>
    private const int TempLegendWidth = 560, TempLegendHeight = 96, TempLegendMaxHeight = 220;

    private int _legendBottom;

    /// <summary>第 08-60 章：地圖模式按鈕（滑鼠移上去才顯示那個模式的說明）。</summary>
    private readonly List<(Button Button, DemoHexMap.Mode Mode)> _modeHelpButtons = new();

    /// <summary>第 08-60 章：說明框目前顯示哪個模式（null＝沒顯示）、什麼時候收起。</summary>
    private DemoHexMap.Mode? _modeHelpShown;

    private ulong _modeHelpHideMs;

    /// <summary>【TEMP】第 08-60 章：滑鼠離開按鈕（也不在說明框上）多久後收起說明框（毫秒；留一點時間把滑鼠移到框裡點名字）。</summary>
    private const ulong TempModeHelpLingerMs = 350;

    /// <summary>
    /// 第 08-60 章（使用者 2026-11-29：功能說明太顯眼，滑鼠移到按鈕上面再顯示就好）：每幀看滑鼠在哪個模式按鈕上——
    /// 在按鈕上就在那顆按鈕正上方顯示說明；移到說明框裡也保留（裡面的名字可以點）；都離開一小段時間後收起。
    /// </summary>
    private void UpdateModeHelp()
    {
        if (_legendPanel is null || _modeHelpButtons.Count == 0)
            return;
        var mouse = _hud.GetGlobalMousePosition();
        var now = Time.GetTicksMsec();
        (Button Button, DemoHexMap.Mode Mode)? over = null;
        foreach (var entry in _modeHelpButtons)
            if (entry.Button.IsVisibleInTree() && entry.Button.GetGlobalRect().HasPoint(mouse))
                over = entry;
        if (over is { } hit)
        {
            _modeHelpHideMs = now + TempModeHelpLingerMs;
            if (_modeHelpShown != hit.Mode)
            {
                _modeHelpShown = hit.Mode;
                _foodLegend.Text = LegendFor(hit.Mode);
                PlaceModeHelp(hit.Button);
            }
            return;
        }
        if (_modeHelpShown is null)
            return;
        if (_legendPanel.GetGlobalRect().HasPoint(mouse))
            _modeHelpHideMs = now + TempModeHelpLingerMs;
        else if (now >= _modeHelpHideMs)
            HideModeHelp();
    }

    private void HideModeHelp()
    {
        _modeHelpShown = null;
        _legendPanel.Visible = false;
        _hexMap.FocusGroup = null;
    }

    /// <summary>第 08-60 章：說明框放在按鈕正上方（左右不超出畫面），高度依內容。</summary>
    private void PlaceModeHelp(Button button)
    {
        var width = Math.Min(TempLegendWidth, (int)_hud.Size.X - 16);
        var rect = button.GetGlobalRect();
        var hudOrigin = _hud.GetGlobalRect().Position;
        var x = Math.Clamp(rect.GetCenter().X - hudOrigin.X - width / 2f, 8f, Math.Max(8f, _hud.Size.X - width - 8f));
        _legendBottom = (int)Math.Max(0f, rect.Position.Y - hudOrigin.Y - 6f);
        _legendPanel.Position = new Vector2(x, Math.Max(0, _legendBottom - TempLegendHeight));
        _legendPanel.Size = new Vector2(width, TempLegendHeight);
        _legendPanel.Visible = true;
        Callable.From(FitLegend).CallDeferred();
    }

    /// <summary>第 08-52 章：圖例小框的高度跟著字的行數，底邊貼在功能列上方。</summary>
    private void FitLegend()
    {
        if (_legendPanel is null || !_legendPanel.Visible)
            return;
        var height = Math.Clamp(_foodLegend.GetContentHeight() + 14f, 30f, TempLegendMaxHeight);
        _legendPanel.Size = new Vector2(_legendPanel.Size.X, height);
        _legendPanel.Position = new Vector2(_legendPanel.Position.X, Math.Max(0f, _legendBottom - height));
    }

    /// <summary>由 <see cref="ApplyHudLayout"/> 呼叫：放工具列、地圖模式列與糧食圖例。</summary>
    private void PlaceToolbarRow(HudFrame frame)
    {
        if (_toolbarPanel is null)
            return;
        Place(_toolbarPanel, frame.Toolbar, true);
        // 第 08-60 章：模式說明改成滑鼠移到按鈕上才顯示（UpdateModeHelp），版面變動時先收起。
        if (_legendPanel is not null)
            HideModeHelp();
        SizeModal();
    }

    private bool CloseModalOnEscape(InputEventKey key)
    {
        if (_modalOpen is null || key.Keycode != Key.Escape)
            return false;
        CloseModal();
        return true;
    }

    /// <summary>第 05 章 b 節冒煙：工具列三個視窗、地圖模式切換、圖示套用；全部不改世界。</summary>
    private string VerifyToolbarSmoke(Action<string> fail, Action<Key> pressKey)
    {
        var modals = 0;
        foreach (var (button, key) in new[] { (_toolScenario, "scenario"), (_toolSave, "save"), (_toolHelp, "help") })
        {
            button.EmitSignal(BaseButton.SignalName.Pressed);
            if (!_modalBackdrop.Visible || _modalOpen != key || !_modalPages[key].Visible
                || _modalPages.Any(p => p.Key != key && p.Value.Visible))
                fail($"toolbar button did not open the {key} window.");
            pressKey(Key.Escape);
            if (_modalBackdrop.Visible || _modalOpen is not null)
                fail($"Esc did not close the {key} window.");
            modals++;
        }
        // 情境視窗裡就是原本的情境選單與種子輸入；存讀檔視窗裡就是存檔槽。
        if (!_modalPages["scenario"].IsAncestorOf(_scenarioPicker) || !_modalPages["scenario"].IsAncestorOf(_worldSeedInput)
            || !_modalPages["save"].IsAncestorOf(_slotLabels[1]) || !_modalPages["dev"].IsAncestorOf(_status)
            || !_modalPages["dev"].IsAncestorOf(_history) || !_toolbarPanel.IsAncestorOf(_mapFoodButton))
            fail("scenario/save controls are not inside their toolbar windows.");

        _mapFoodButton.EmitSignal(BaseButton.SignalName.Pressed);
        var week = _world.LatestWeek;
        if (_hexMap.MapMode != DemoHexMap.Mode.Food || week is null
            || _hexMap.FoodStatuses.Count != week.Settlements.Count
            || week.Settlements.Any(l => _hexMap.FoodStatuses[l.SettlementId] != MapFoodStatus.Classify(l)))
            fail("food map mode does not show Core's latest weekly ledger.");
        // 第 08-10a 章 V2：家系模式＝Core 家系地圖（每個未成遺跡的聚落本格都有歸屬，家系依開局聚落）。
        _mapLineageButton.EmitSignal(BaseButton.SignalName.Pressed);
        var lineage = DemoLineageMap.Compute(_world.Map, _world.Sites);
        if (_hexMap.MapMode != DemoHexMap.Mode.Lineage || _hexMap.Lineage.Count != lineage.Count
            || lineage.Any(kv => !_hexMap.Lineage.TryGetValue(kv.Key, out var shown) || shown != kv.Value)
            || !_hexMap.LineageRoots.SequenceEqual(DemoLineageMap.Roots(_world.Sites))
            || _world.Sites.Settlements.Any(s => !s.IsRuin && !_hexMap.Lineage.ContainsKey(new DemoCellRef(s.Column, s.Row))))
            fail("lineage map mode does not show Core's lineage map.");
        // 第 08-10a 章 V4：知識模式＝Core 各聚落已習得的技術數，圖例換成知識。
        _mapKnowledgeButton.EmitSignal(BaseButton.SignalName.Pressed);
        if (_hexMap.MapMode != DemoHexMap.Mode.Knowledge
            || _world.Sites.Settlements.Any(s => _hexMap.KnowledgeCounts.GetValueOrDefault(s.Id) != _world.Knowledge.KnownBy(s.Id).Count)
            || _world.Sites.Settlements.Any(s => _hexMap.KnowledgeDomain.GetValueOrDefault(s.Id) != _world.Knowledge.LeadingDomain(s.Id))
            || !_foodLegend.Text.Contains("尚無技術", StringComparison.Ordinal))
            fail("knowledge map mode does not show Core's knowledge.");
        // 第 08-8 章 B1：文化模式＝Core 各聚落的主要文化。
        _mapCultureButton.EmitSignal(BaseButton.SignalName.Pressed);
        if (_hexMap.MapMode != DemoHexMap.Mode.Culture
            || _world.Sites.Settlements.Any(s => _world.Culture.MainCultureOf(s.Id) is { } c && _hexMap.CultureOf.GetValueOrDefault(s.Id) != c))
            fail("culture map mode does not show Core's culture.");
        // 第 08-8 章 B3：信仰模式＝Core 各聚落的主要信仰與聖地。
        _mapFaithButton.EmitSignal(BaseButton.SignalName.Pressed);
        if (_hexMap.MapMode != DemoHexMap.Mode.Faith
            || _world.Sites.Settlements.Any(s => _hexMap.FaithOf.GetValueOrDefault(s.Id) != (_world.Culture.Faith.MainFaithOf(s.Id) ?? 0))
            || _world.Culture.Faith.Faiths.Any(f => f.ExtinctWeek == 0 && !_hexMap.HolySites.Contains(f.HolySite)))
            fail("faith map mode does not show Core's faith.");
        _mapTerrainButton.EmitSignal(BaseButton.SignalName.Pressed);
        if (_hexMap.MapMode != DemoHexMap.Mode.Terrain)
            fail("terrain map mode did not come back.");

        if (new[] { _toolScenario, _toolSave, _toolHelp, _mapTerrainButton, _mapFoodButton }.Any(b => b.Icon is null)
            || _toolbarPanel.GetThemeStylebox("panel") is not StyleBoxTexture)
            fail("toolbar / map mode art was not applied.");
        return $"Toolbar=1 MapMode=6 Modal={modals}";
    }
}
