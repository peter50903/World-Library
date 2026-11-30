using Godot;

namespace WorldSimulation.GodotClient;

/// <summary>第 08-84 章：清單列尾端的小長條（人口、聚落數、怪物數的比例；淡底＋實色）。</summary>
public partial class MiniBar : Control
{
    private float _value;

    public float Value
    {
        get => _value;
        set
        {
            if (Mathf.IsEqualApprox(_value, value))
                return;
            _value = value;
            QueueRedraw();
        }
    }

    public Color BarColor { get; set; } = new(0.45f, 0.30f, 0.12f);

    public MiniBar()
    {
        CustomMinimumSize = new Vector2(56, 10);
        SizeFlagsVertical = SizeFlags.ShrinkCenter;
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), new Color(0f, 0f, 0f, 0.12f));
        DrawRect(new Rect2(Vector2.Zero, new Vector2(Size.X * Mathf.Clamp(_value, 0f, 1f), Size.Y)), BarColor);
    }
}
