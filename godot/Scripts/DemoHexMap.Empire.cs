using Godot;

namespace WorldSimulation.GodotClient;

/// <summary>
/// 第 08-102 章：帝國的地圖樣式（參考 CK3：帝國頭銜的名字在地圖上最大，王冠依頭銜等級不同；帝國用閉合的拱頂冠）。
/// <list type="bullet">
/// <item>帝國的名字寫成金色大字、深褐粗邊（其他勢力是墨色字），字的上限放大；</item>
/// <item>首都的徽章大一號，頭上一頂帝冠：金冠圈、兩道拱、頂上寶球十字，紅藍寶石，冠裡是深紅絨布；</item>
/// <item>首都旁邊一面帝國旗：金頂旗桿、勢力色的長旗、金邊、尖尾，旗中一頂小金冠。</item>
/// </list>
/// 只改畫面，不改世界。
/// </summary>
public partial class DemoHexMap
{
    /// <summary>【TEMP】帝國國名的字色與外框、字的上限倍率、首都徽章倍率；帝冠的絨布與寶石顏色。</summary>
    private static readonly Color TempEmpireText = new(0.98f, 0.82f, 0.34f), TempEmpireOutline = new(0.22f, 0.12f, 0.03f),
        TempEmpireVelvet = new(0.56f, 0.08f, 0.13f), TempEmpireRuby = new(0.86f, 0.14f, 0.18f), TempEmpireSapphire = new(0.22f, 0.40f, 0.86f),
        TempEmpireGold = new(0.96f, 0.79f, 0.30f);

    private const float TempEmpireLabelScale = 1.45f, TempEmpireMedallionScale = 1.3f;

    /// <summary>這個勢力名是不是帝國（勢力、地形模式）。</summary>
    private bool IsEmpireLabel(GroupLabel label) => _mode is Mode.Realm or Mode.Terrain && Empire is { } head && head == label.Group;

    /// <summary>帝冠：<paramref name="top"/> 是冠圈底邊的中點，<paramref name="r"/> 約是半寬。</summary>
    private void DrawEmpireCrown(Vector2 top, float r)
    {
        var w = r;
        var band = w * 0.34f;
        var dome = new List<Vector2>();
        for (var i = 0; i <= 16; i++)
        {
            var a = Mathf.Pi * i / 16f;
            dome.Add(top + new Vector2(-Mathf.Cos(a) * w * 0.88f, -band - Mathf.Sin(a) * w * 0.95f));
        }
        // 冠裡的絨布、兩道拱（外緣與中間一道）。
        DrawColoredPolygon(dome.ToArray(), TempEmpireVelvet);
        DrawPolyline(dome.ToArray(), TempEmpireOutline, Math.Max(2.2f, w * 0.22f), true);
        DrawPolyline(dome.ToArray(), TempEmpireGold, Math.Max(1.2f, w * 0.13f), true);
        var apex = top + new Vector2(0f, -band - w * 0.95f);
        DrawLine(top + new Vector2(0f, -band), apex, TempEmpireOutline, Math.Max(2.2f, w * 0.2f));
        DrawLine(top + new Vector2(0f, -band), apex, TempEmpireGold, Math.Max(1.2f, w * 0.12f));
        // 冠圈與寶石。
        var rim = new Rect2(top + new Vector2(-w, -band), new Vector2(w * 2f, band));
        DrawRect(rim.Grow(1f), TempEmpireOutline);
        DrawRect(rim, TempEmpireGold);
        var gem = Math.Max(1.2f, w * 0.13f);
        DrawCircle(top + new Vector2(0f, -band / 2f), gem * 1.15f, TempEmpireRuby);
        DrawCircle(top + new Vector2(-w * 0.58f, -band / 2f), gem, TempEmpireSapphire);
        DrawCircle(top + new Vector2(w * 0.58f, -band / 2f), gem, TempEmpireSapphire);
        // 頂上的寶球十字。
        var orb = apex - new Vector2(0f, w * 0.18f);
        DrawCircle(orb, w * 0.2f + 1f, TempEmpireOutline);
        DrawCircle(orb, w * 0.2f, TempEmpireGold);
        var cross = orb - new Vector2(0f, w * 0.2f);
        DrawLine(cross, cross - new Vector2(0f, w * 0.38f), TempEmpireOutline, Math.Max(2f, w * 0.16f));
        DrawLine(cross, cross - new Vector2(0f, w * 0.38f), TempEmpireGold, Math.Max(1f, w * 0.09f));
        DrawLine(cross - new Vector2(w * 0.14f, w * 0.24f), cross - new Vector2(-w * 0.14f, w * 0.24f), TempEmpireGold, Math.Max(1f, w * 0.09f));
    }

    /// <summary>帝國旗：<paramref name="foot"/> 是旗桿底，<paramref name="h"/> 是旗桿高；長旗用勢力色。</summary>
    private void DrawEmpireBanner(Vector2 foot, float h, Color field)
    {
        var top = foot - new Vector2(0f, h);
        DrawLine(foot, top, TempEmpireOutline, 3.2f);
        DrawLine(foot, top, TempEmpireGold.Darkened(0.15f), 1.6f);
        DrawCircle(top, 2.6f, TempEmpireOutline);
        DrawCircle(top, 1.8f, TempEmpireGold);
        var w = h * 0.46f;
        var y0 = h * 0.08f;
        var flag = new[]
        {
            top + new Vector2(0f, y0), top + new Vector2(w, y0), top + new Vector2(w, h * 0.56f), top + new Vector2(w * 0.5f, h * 0.7f),
            top + new Vector2(0f, h * 0.56f)
        };
        DrawColoredPolygon(flag, field.Darkened(0.12f));
        DrawPolyline(flag.Append(flag[0]).ToArray(), TempEmpireOutline, 2.6f, true);
        DrawPolyline(flag.Append(flag[0]).ToArray(), TempEmpireGold, 1.4f, true);
        // 旗中的小金冠（三尖）。
        var c = top + new Vector2(w * 0.5f, h * 0.36f);
        var s = w * 0.3f;
        var crown = new[]
        {
            c + new Vector2(-s, s * 0.5f), c + new Vector2(s, s * 0.5f), c + new Vector2(s, -s * 0.45f), c + new Vector2(s * 0.5f, -s * 0.05f),
            c + new Vector2(0f, -s * 0.65f), c + new Vector2(-s * 0.5f, -s * 0.05f), c + new Vector2(-s, -s * 0.45f)
        };
        DrawColoredPolygon(crown, TempEmpireGold);
        DrawPolyline(crown.Append(crown[0]).ToArray(), TempEmpireOutline, 1f, true);
    }

    // ── 第 08-109 章：帝國的金邊與國運 ─────────────────────────────────────

    /// <summary>【TEMP】第 08-109 章：國運說法的金邊顏色（鼎盛、穩固、動搖、衰微）與國名下國運字的大小（國名的幾倍）。</summary>
    private static readonly Color TempEmpirePeak = new(0.99f, 0.85f, 0.36f, 0.95f), TempEmpireSteady = new(0.93f, 0.75f, 0.30f, 0.9f),
        TempEmpireShaken = new(0.72f, 0.52f, 0.28f, 0.8f), TempEmpireWaning = new(0.52f, 0.43f, 0.36f, 0.7f);

    private const float TempEmpireMottoScale = 0.36f;

    /// <summary>帝國在省份圖的勢力編號（勢力、地形模式；沒有帝國＝−1）。</summary>
    private int EmpireGroupIndex()
        => _mode is Mode.Realm or Mode.Terrain && Empire is { } head && _groupIndex.TryGetValue(head, out var i) ? i : -1;

    /// <summary>金邊的顏色：照國運的說法（鼎盛 75、穩固 50、動搖 25）。</summary>
    private static Color EmpireBorderColor(int fortune)
        => fortune >= 75 ? TempEmpirePeak : fortune >= 50 ? TempEmpireSteady : fortune >= 25 ? TempEmpireShaken : TempEmpireWaning;

    /// <summary>國名正下方一行小字「國運鼎盛」（顏色同金邊）。</summary>
    private void DrawEmpireMotto(Font font, Vector2 origin, float cellPx, GroupLabel label, float px, float fade)
    {
        if (label.Positions.Length == 0)
            return;
        var center = label.Positions.Aggregate(Vector2.Zero, (a, b) => a + b) / label.Positions.Length;
        var bottom = label.Positions.Max(p => p.Y);
        var at = origin + new Vector2(center.X, bottom) * cellPx + new Vector2(0f, px * 0.95f);
        var size = Math.Max(12, (int)(px * TempEmpireMottoScale));
        var text = $"國運{WorldSimulation.Core.World.Demo.DemoUnification.FortuneTier(EmpireFortune)}";
        var width = font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X;
        var color = EmpireBorderColor(EmpireFortune);
        var pos = at - new Vector2(width / 2f, -size * 0.35f);
        DrawStringOutline(font, pos, text, HorizontalAlignment.Left, -1, size, Math.Max(2, size / 5), new Color(TempEmpireOutline, 0.9f * fade));
        DrawString(font, pos, text, HorizontalAlignment.Left, -1, size, new Color(color, fade));
    }
}
