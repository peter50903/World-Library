using Godot;
using WorldSimulation.Core.World.Demo;

namespace WorldSimulation.GodotClient;

/// <summary>
/// 第 08-96 章：魔王國畫在政治地圖上（參考 CK3 的蒙古入侵：一整片看得到的強權，有國名與旗幟）。
/// <list type="bullet">
/// <item>領地＝聽命於魔王的地下城的地盤＋巢穴＋魔物佔領地，著色器整片塗深紅、黑紅粗邊（怪物地盤的斜紋照舊在上面）；</item>
/// <item>王座的地下城頭上一頂黑王冠、旁邊插一面暗紅魔王旗；</item>
/// <item>國名「某某魔王國」寫在領地中央（遠看也寫，跟勢力名同樣大）；魔物佔領地的遺跡上畫一個暗紅叉。</item>
/// </list>
/// 只改畫面，不改世界。
/// </summary>
public partial class DemoHexMap
{
    /// <summary>目前的魔王國（ObserverRoot 刷新時注入；沒有＝null）。</summary>
    public DemoDemonRealm? DemonRealm { get; set; }

    private (object? Realm, object? Nests, object? Sites) _demonKey;
    private HashSet<DemoCellRef> _demonCells = new();

    /// <summary>【TEMP】魔王國的國名顏色、外框、王冠顏色。</summary>
    private static readonly Color TempDemonText = new(1.00f, 0.62f, 0.56f), TempDemonOutline = new(0.12f, 0.01f, 0.02f, 0.95f),
        TempDemonCrown = new(0.16f, 0.12f, 0.14f), TempDemonFlag = new(0.55f, 0.05f, 0.09f);

    /// <summary>魔王國的領地（成員地下城的地盤與巢穴、魔物佔領地）。</summary>
    public IReadOnlySet<DemoCellRef> DemonCells()
    {
        var key = ((object?)DemonRealm, (object?)MonsterNests, (object?)Sites);
        if (key.Equals(_demonKey))
            return _demonCells;
        _demonKey = key;
        var cells = new HashSet<DemoCellRef>();
        if (DemonRealm is { } realm)
        {
            var members = realm.Members.ToHashSet();
            foreach (var nest in MonsterNests.Where(n => members.Contains(n.CellId)))
            {
                cells.Add(nest.Dungeon.Cell);
                cells.UnionWith(nest.Cells);
            }
            if (Sites is not null)
                foreach (var lost in Sites.Settlements.Where(s => realm.Occupied.Contains(s.Id)))
                    cells.Add(new DemoCellRef(lost.Column, lost.Row));
        }
        _demonCells = cells;
        return cells;
    }

    /// <summary>王座的地下城（沒有魔王國＝null）。</summary>
    private DemoMonsterNest? DemonThrone()
        => DemonRealm is { } realm ? MonsterNests.FirstOrDefault(n => n.CellId == realm.ThroneCellId && !n.Dormant) : null;

    private void DrawDemonRealm(Vector2 origin, float cellPx)
    {
        if (DemonRealm is not { } realm || World is null)
            return;
        var cells = DemonCells();
        if (cells.Count == 0)
            return;
        var font = MapFont();
        var far = cellPx < TempMidCellPx;
        // 魔物佔領地：遺跡上一個暗紅叉（拉近才畫）。
        if (!far && Sites is not null)
            foreach (var lost in Sites.Settlements.Where(s => realm.Occupied.Contains(s.Id)))
            {
                var at = PoliticalCenter(origin, cellPx, lost.Column, lost.Row);
                var k = Mathf.Clamp(cellPx * 0.16f, 5f, 10f);
                foreach (var (a, b) in new[] { (new Vector2(-k, -k), new Vector2(k, k)), (new Vector2(k, -k), new Vector2(-k, k)) })
                {
                    DrawLine(at + a, at + b, TempDemonOutline, 4f, true);
                    DrawLine(at + a, at + b, new Color(0.85f, 0.18f, 0.16f), 2f, true);
                }
            }
        // 王座：黑王冠＋魔王旗。
        if (DemonThrone() is { } throne)
        {
            var center = PoliticalCenter(origin, cellPx, throne.Dungeon.Cell.Column, throne.Dungeon.Cell.Row);
            var r = far ? 7f : Mathf.Clamp(cellPx * 0.2f, 8f, 15f);
            DrawDemonCrown(center - new Vector2(0f, r + (far ? 2f : 7f)), r);
            DrawDemonBanner(center + new Vector2(r + 3f, -r * 0.2f), r * 2.1f);
        }
        // 國名：領地中央（遠看也寫）。
        var sum = Vector2.Zero;
        foreach (var c in cells)
            sum += PoliticalCenter(origin, cellPx, c.Column, c.Row);
        var mid = sum / cells.Count;
        var size = far ? Mathf.Clamp((int)(cellPx * 1.1f), 14, 22) : Mathf.Clamp((int)(cellPx * 0.35f), 16, 26);
        var text = realm.Name;
        var width = font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X;
        var baseline = mid + new Vector2(-width / 2f, -cellPx * (far ? 0.9f : 0.6f));
        if (!new Rect2(Vector2.Zero, Size).Grow(60f).HasPoint(baseline))
            return;
        DrawStringOutline(font, baseline, text, HorizontalAlignment.Left, -1, size, 6, TempDemonOutline);
        DrawString(font, baseline, text, HorizontalAlignment.Left, -1, size, TempDemonText);
    }

    /// <summary>黑王冠（尖角，紅寶石）。</summary>
    private void DrawDemonCrown(Vector2 top, float r)
    {
        var w = r * 0.95f;
        var shape = new[]
        {
            top + new Vector2(-w, 0f), top + new Vector2(w, 0f), top + new Vector2(w * 1.05f, -w * 0.95f), top + new Vector2(w * 0.45f, -w * 0.35f),
            top + new Vector2(0f, -w * 1.15f), top + new Vector2(-w * 0.45f, -w * 0.35f), top + new Vector2(-w * 1.05f, -w * 0.95f)
        };
        DrawColoredPolygon(shape, TempDemonCrown);
        DrawPolyline(shape.Append(shape[0]).ToArray(), new Color(0.85f, 0.20f, 0.18f), 1.2f, true);
        DrawCircle(top + new Vector2(0f, -w * 0.32f), Math.Max(1.5f, w * 0.18f), new Color(0.95f, 0.22f, 0.20f));
    }

    /// <summary>魔王旗：黑旗桿、燕尾暗紅旗，中間一對白色獸角。</summary>
    private void DrawDemonBanner(Vector2 foot, float h)
    {
        var top = foot - new Vector2(0f, h);
        DrawLine(foot, top, TempDemonOutline, 3f);
        DrawLine(foot, top, new Color(0.45f, 0.40f, 0.38f), 1.4f);
        var w = h * 0.62f;
        var flag = new[]
        {
            top, top + new Vector2(w, 0f), top + new Vector2(w * 0.78f, h * 0.24f), top + new Vector2(w, h * 0.48f), top + new Vector2(0f, h * 0.48f)
        };
        DrawColoredPolygon(flag, TempDemonFlag);
        DrawPolyline(flag.Append(flag[0]).ToArray(), TempDemonOutline, 1.2f, true);
        var c = top + new Vector2(w * 0.4f, h * 0.24f);
        var s = h * 0.13f;
        DrawColoredPolygon(new[] { c + new Vector2(-s * 0.3f, s * 0.2f), c + new Vector2(-s * 1.1f, -s * 1.2f), c + new Vector2(-s * 0.05f, -s * 0.2f) },
            new Color(0.95f, 0.90f, 0.84f));
        DrawColoredPolygon(new[] { c + new Vector2(s * 0.3f, s * 0.2f), c + new Vector2(s * 1.1f, -s * 1.2f), c + new Vector2(s * 0.05f, -s * 0.2f) },
            new Color(0.95f, 0.90f, 0.84f));
        DrawCircle(c + new Vector2(0f, s * 0.35f), s * 0.45f, new Color(0.95f, 0.90f, 0.84f));
    }
}
