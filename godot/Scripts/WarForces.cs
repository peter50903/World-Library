using Godot;

namespace WorldSimulation.GodotClient;

/// <summary>
/// 第 08-81 章：雙方兵力對比——左右對向的長條（攻方從中間往左、守方往右），已死傷的部分畫成暗紅，兩端寫兵力與死傷。
/// </summary>
public partial class WarForces : Control
{
    public long AttackArmy { get; set; }
    public long DefendArmy { get; set; }
    public long AttackLosses { get; set; }
    public long DefendLosses { get; set; }
    public Color Attacker { get; set; } = Colors.SteelBlue;
    public Color Defender { get; set; } = Colors.IndianRed;

    public WarForces()
    {
        CustomMinimumSize = new Vector2(0, 34);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Draw()
    {
        var font = ThemeDB.FallbackFont;
        var mid = Size.X / 2f;
        var span = Mathf.Max(20f, mid - 70f);
        var most = Mathf.Max(1f, Mathf.Max(AttackArmy + AttackLosses, DefendArmy + DefendLosses));
        var blood = new Color(0.55f, 0.08f, 0.06f);
        var ink = new Color(0.25f, 0.16f, 0.08f);
        void Side(long army, long lost, Color color, int dir)
        {
            var alive = span * army / most;
            var dead = span * lost / most;
            var x0 = mid + dir * 3f;
            DrawRect(dir < 0 ? new Rect2(x0 - alive, 8f, alive, 12f) : new Rect2(x0, 8f, alive, 12f), color);
            DrawRect(dir < 0 ? new Rect2(x0 - alive - dead, 8f, dead, 12f) : new Rect2(x0 + alive, 8f, dead, 12f), blood);
            var text = $"兵 {DemoHexMap.TokenCount(army)}" + (lost > 0 ? $"  死 {lost}" : "");
            var w = font.GetStringSize(text, HorizontalAlignment.Left, -1, 13).X;
            var tx = dir < 0 ? Mathf.Max(0f, x0 - alive - dead - w - 6f) : Mathf.Min(Size.X - w, x0 + alive + dead + 6f);
            DrawString(font, new Vector2(tx, 19f), text, HorizontalAlignment.Left, -1, 13, ink);
        }
        Side(AttackArmy, AttackLosses, Attacker, -1);
        Side(DefendArmy, DefendLosses, Defender, 1);
        DrawLine(new Vector2(mid, 4f), new Vector2(mid, 24f), ink, 2f);
        DrawString(font, new Vector2(mid - 30f, 33f), "攻方", HorizontalAlignment.Left, -1, 11, ink);
        DrawString(font, new Vector2(mid + 8f, 33f), "守方", HorizontalAlignment.Left, -1, 11, ink);
    }
}
