using Godot;

namespace WorldSimulation.GodotClient;

/// <summary>
/// 第 08-92 章（使用者 2026-11-30：盡量視覺化）：開新世界時的地圖大小示意（文明 VI 開局選地圖大小的示意圖）——
/// 幾種大小的地圖照比例畫成從左上角疊起來的框，選到的那個塗成海藍、寫名字與格數。
/// </summary>
public partial class MapSizePreview : Control
{
    public IReadOnlyList<(string Name, int Columns, int Rows)> Sizes { get; set; } = Array.Empty<(string, int, int)>();

    private int _selected;

    public int Selected
    {
        get => _selected;
        set
        {
            _selected = value;
            QueueRedraw();
        }
    }

    public MapSizePreview()
    {
        CustomMinimumSize = new Vector2(0, 120);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Draw()
    {
        if (Sizes.Count == 0)
            return;
        var font = ThemeDB.FallbackFont;
        var maxColumns = Sizes.Max(s => s.Columns);
        var maxRows = Sizes.Max(s => s.Rows);
        var scale = Mathf.Min((Size.X - 8f) / maxColumns, (Size.Y - 8f) / maxRows);
        var origin = new Vector2(4f, 4f);
        var ink = new Color(0.35f, 0.26f, 0.15f);
        for (var i = Sizes.Count - 1; i >= 0; i--)
        {
            var (name, columns, rows) = Sizes[i];
            var rect = new Rect2(origin, new Vector2(columns, rows) * scale);
            if (i == _selected)
            {
                DrawRect(rect, new Color(0.24f, 0.50f, 0.56f, 0.85f));
                // 示意的陸塊。
                DrawCircle(rect.Position + rect.Size * new Vector2(0.32f, 0.45f), rect.Size.Y * 0.22f, new Color(0.55f, 0.62f, 0.35f));
                DrawCircle(rect.Position + rect.Size * new Vector2(0.68f, 0.55f), rect.Size.Y * 0.18f, new Color(0.60f, 0.58f, 0.36f));
            }
            DrawRect(rect, ink, false, i == _selected ? 2.5f : 1f);
            var label = $"{name} {columns}×{rows}";
            var at = rect.End - new Vector2(font.GetStringSize(label, HorizontalAlignment.Left, -1, 12).X + 4f, 4f);
            DrawString(font, at, label, HorizontalAlignment.Left, -1, 12, i == _selected ? Colors.White : ink);
        }
    }
}
