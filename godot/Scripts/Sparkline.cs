using Godot;

namespace WorldSimulation.GodotClient;

/// <summary>第 08-84 章：小趨勢線（維多利亞 3 總覽數字卡片底下的那條線）——最後一點畫一個小圓點。</summary>
public partial class Sparkline : Control
{
    private float[] _values = System.Array.Empty<float>();

    public float[] Values
    {
        get => _values;
        set
        {
            _values = value;
            QueueRedraw();
        }
    }

    public Color LineColor { get; set; } = new(0.45f, 0.30f, 0.12f);

    public Sparkline()
    {
        CustomMinimumSize = new Vector2(0, 16);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Draw()
    {
        if (_values.Length < 2)
            return;
        var min = Mathf.Inf;
        var max = -Mathf.Inf;
        foreach (var v in _values)
        {
            min = Mathf.Min(min, v);
            max = Mathf.Max(max, v);
        }
        var span = Mathf.Max(max - min, Mathf.Max(1f, Mathf.Abs(max) * 0.05f));
        var points = new Vector2[_values.Length];
        for (var i = 0; i < _values.Length; i++)
            points[i] = new Vector2(Size.X * i / (_values.Length - 1), Size.Y - 2f - (Size.Y - 4f) * (_values[i] - min) / span);
        DrawPolyline(points, LineColor, 1.5f, true);
        DrawCircle(points[^1], 2.2f, LineColor);
    }
}
