using Godot;

namespace WorldSimulation.GodotClient;

/// <summary>
/// 第 08-81 章（使用者 2026-11-29：戰爭視窗都是文字，需要更多視覺化）：戰爭分數量尺（參考 CK3 戰爭視窗中間的大分數條）——
/// −100～+100 的橫條，左半守方色、右半攻方色淡底；−60（敗退）、+50（議和）、+100（征服）畫刻度與小字；指針指在目前分數。
/// </summary>
public partial class WarGauge : Control
{
    public int Score { get; set; }
    public Color Attacker { get; set; } = Colors.SteelBlue;
    public Color Defender { get; set; } = Colors.IndianRed;
    public int LoseScore { get; set; } = -60;
    public int TermsScore { get; set; } = 50;

    public WarGauge()
    {
        CustomMinimumSize = new Vector2(0, 40);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Draw()
    {
        var font = ThemeDB.FallbackFont;
        var left = 10f;
        var width = Mathf.Max(40f, Size.X - 20f);
        var y = 14f;
        float X(int score) => left + width * (Mathf.Clamp(score, -100, 100) + 100) / 200f;
        var ink = new Color(0.30f, 0.20f, 0.10f);
        DrawRect(new Rect2(left - 2f, y - 2f, width + 4f, 14f), new Color(0.15f, 0.10f, 0.06f, 0.9f));
        DrawRect(new Rect2(left, y, width / 2f, 10f), new Color(Defender, 0.55f));
        DrawRect(new Rect2(left + width / 2f, y, width / 2f, 10f), new Color(Attacker, 0.55f));
        // 目前分數：從 0 塗到指針（佔上風的一方顏色加深）。
        var zero = X(0);
        var at = X(Score);
        DrawRect(new Rect2(Mathf.Min(zero, at), y, Mathf.Abs(at - zero), 10f), Score >= 0 ? Attacker : Defender);
        foreach (var (mark, text) in new[] { (LoseScore, "敗退"), (0, "0"), (TermsScore, "議和"), (100, "征服") })
        {
            var x = X(mark);
            DrawLine(new Vector2(x, y - 3f), new Vector2(x, y + 13f), new Color(1f, 1f, 1f, 0.9f), 1.5f);
            var w = font.GetStringSize(text, HorizontalAlignment.Left, -1, 11).X;
            DrawString(font, new Vector2(Mathf.Clamp(x - w / 2f, 0f, Size.X - w), y + 26f), text, HorizontalAlignment.Left, -1, 11, ink);
        }
        // 指針：金色三角＋分數。
        DrawColoredPolygon(new[] { new Vector2(at, y - 1f), new Vector2(at - 6f, y - 10f), new Vector2(at + 6f, y - 10f) }, new Color(0.95f, 0.78f, 0.30f));
        DrawPolyline(new[] { new Vector2(at, y - 1f), new Vector2(at - 6f, y - 10f), new Vector2(at + 6f, y - 10f), new Vector2(at, y - 1f) }, ink, 1f);
    }
}
