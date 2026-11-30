using System.Globalization;
using Godot;
using WorldSimulation.Core.World.Demo;

namespace WorldSimulation.GodotClient;

/// <summary>
/// 第 08-87 章（使用者 2026-11-30：比對大戰略遊戲、盡量視覺化）：頂部列——
/// ① 時代徽章（文明 VI 的時代：圖示＋名字，底色依時代）；② 人口、聚落、勢力改成「圖示＋數字＋一年增減箭頭」
/// （EU4／CK3 的資源列：滑鼠移上去看去年此時與增減）。原本的純文字列留著給冒煙測試，畫面上不顯示。
/// </summary>
public partial class ObserverRoot
{
    /// <summary>【TEMP】增減跟幾週前比（一年）。</summary>
    private const int TempTopDeltaWeeks = 52;

    private PanelContainer? _eraBadge;
    private DemoAge? _eraBadgeAge;
    private readonly Dictionary<string, (Label Number, Label Delta, Control Box)> _topParts = new();
    private readonly Dictionary<string, SortedDictionary<int, long>> _topHistory = new();

    private static Color AgeColor(DemoAge age) => age switch
    {
        DemoAge.Hope => new Color(0.62f, 0.50f, 0.18f),
        DemoAge.Sun => new Color(0.72f, 0.36f, 0.10f),
        DemoAge.Dark => new Color(0.30f, 0.22f, 0.36f),
        DemoAge.Chaos => new Color(0.55f, 0.12f, 0.10f),
        DemoAge.Frost => new Color(0.25f, 0.42f, 0.60f),
        DemoAge.Miracle => new Color(0.20f, 0.52f, 0.48f),
        DemoAge.Monster => new Color(0.42f, 0.06f, 0.12f), // 第 08-95 章：魔物時代暗紅
        DemoAge.Conquest => new Color(0.40f, 0.22f, 0.48f), // 第 08-98 章：征服時代帝王紫
        _ => new Color(0.45f, 0.35f, 0.20f)
    };

    /// <summary>把時代文字包成徽章、在純文字統計旁加三個圖示數字（由 <see cref="BuildTopBar"/> 呼叫）。</summary>
    private void BuildTopBarVisual(HBoxContainer row)
    {
        var at = _topWorld.GetIndex();
        row.RemoveChild(_topWorld);
        _eraBadge = new PanelContainer { SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Pass };
        var inner = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        inner.AddThemeConstantOverride("separation", 4);
        if (PixelParts.Texture("ic_stat_34") is { } icon)
            inner.AddChild(new TextureRect
            {
                Texture = icon, CustomMinimumSize = new Vector2(20, 20), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = MouseFilterEnum.Ignore
            });
        _topWorld.AddThemeColorOverride("font_color", new Color(1f, 0.95f, 0.82f));
        _topWorld.MouseFilter = MouseFilterEnum.Ignore;
        inner.AddChild(_topWorld);
        _eraBadge.AddChild(inner);
        row.AddChild(_eraBadge);
        row.MoveChild(_eraBadge, at);

        _topStats.Visible = false; // 純文字留給冒煙測試
        var stats = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, Alignment = BoxContainer.AlignmentMode.Center };
        stats.AddThemeConstantOverride("separation", 18);
        foreach (var (key, iconName, tip) in new[]
                 {
                     ("people", "ic_stat_01", "世界人口"), ("sites", "ic_stat_12", "有人的聚落"), ("realms", "ic_stat_13", "勢力（獨立的最上層聚落）")
                 })
        {
            var box = new HBoxContainer { MouseFilter = MouseFilterEnum.Pass, TooltipText = tip };
            box.AddThemeConstantOverride("separation", 4);
            if (PixelParts.Texture(iconName) is { } texture)
                box.AddChild(new TextureRect
                {
                    Texture = texture, CustomMinimumSize = new Vector2(22, 22), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkCenter
                });
            var number = new Label { VerticalAlignment = VerticalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
            number.AddThemeColorOverride("font_color", new Color(0.98f, 0.93f, 0.80f));
            number.AddThemeFontSizeOverride("font_size", 17);
            box.AddChild(number);
            var delta = new Label { VerticalAlignment = VerticalAlignment.Center, MouseFilter = MouseFilterEnum.Ignore };
            delta.AddThemeFontSizeOverride("font_size", 12);
            box.AddChild(delta);
            stats.AddChild(box);
            _topParts[key] = (number, delta, box);
        }
        row.AddChild(stats);
        row.MoveChild(stats, _topStats.GetIndex() + 1);
    }

    /// <summary>每次刷新頂部列：時代徽章的底色與說明、三個數字與一年增減。</summary>
    private void RefreshTopBarVisual(int realms)
    {
        if (_eraBadge is null)
            return;
        var age = _world.Age;
        if (_eraBadgeAge != age)
        {
            _eraBadgeAge = age;
            _eraBadge.AddThemeStyleboxOverride("panel", ArtAssets.Track(new StyleBoxFlat
        {
            BgColor = AgeColor(age), BorderColor = new Color(0.95f, 0.80f, 0.40f),
            BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
            CornerRadiusTopLeft = 10, CornerRadiusTopRight = 10, CornerRadiusBottomLeft = 10, CornerRadiusBottomRight = 10,
            ContentMarginLeft = 8, ContentMarginRight = 10, ContentMarginTop = 2, ContentMarginBottom = 2
            }));
        }
        _eraBadge.TooltipText = _eraBar.TooltipText.Length > 0 ? $"{DemoAges.Name(age)}\n{_eraBar.TooltipText}" : DemoAges.Name(age);
        var week = _world.CommittedWeeks;
        var values = new Dictionary<string, long>
        {
            ["people"] = _world.WorldPopulation,
            ["sites"] = _world.Sites.Settlements.Count(x => !x.IsRuin),
            ["realms"] = realms
        };
        foreach (var (key, value) in values)
        {
            var history = _topHistory.TryGetValue(key, out var known) ? known : _topHistory[key] = new SortedDictionary<int, long>();
            if (history.Count > 0 && history.Keys.Last() > week)
                history.Clear(); // 換世界、讀檔
            history[week] = value;
            while (history.Count > 0 && history.Keys.First() < week - TempTopDeltaWeeks * 2)
                history.Remove(history.Keys.First());
            var (number, delta, box) = _topParts[key];
            number.Text = value.ToString("N0", CultureInfo.InvariantCulture);
            var past = history.Where(kv => kv.Key <= week - TempTopDeltaWeeks).Select(kv => (long?)kv.Value).LastOrDefault();
            if (past is { } then && then != value)
            {
                var change = value - then;
                delta.Text = change > 0 ? $"▲{change:N0}" : $"▼{-change:N0}";
                delta.AddThemeColorOverride("font_color", change > 0 ? new Color(0.55f, 0.90f, 0.45f) : new Color(1f, 0.50f, 0.40f));
                box.TooltipText = $"{number.Text}（一年前 {then:N0}，{(change > 0 ? "多了" : "少了")} {Math.Abs(change):N0}）";
            }
            else
            {
                delta.Text = "";
                box.TooltipText = past is null ? $"{number.Text}（滿一年後顯示增減）" : $"{number.Text}（跟一年前一樣）";
            }
        }
    }
}
