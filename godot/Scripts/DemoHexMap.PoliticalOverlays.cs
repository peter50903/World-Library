using Godot;
using WorldSimulation.Core.World.Demo;

namespace WorldSimulation.GodotClient;

/// <summary>
/// 第 08-21 章：政治地圖上面疊的東西——河流、勢力名（CK3 式沿長軸排開的大字）、聚落徽章與名牌、怪物巢穴。
/// 依遠近分三層【TEMP】：遠看（每格不到 30 像素）只有勢力名與大勢力的首都；中距離加城鎮以上的名牌；
/// 拉近（60 像素以上）每個聚落都有名牌、勢力名淡出。名牌互相擋到時，層級高、人口多的優先。
/// </summary>
public partial class DemoHexMap
{
    /// <summary>【TEMP】三層的分界（每格像素）。</summary>
    private const float TempMidCellPx = 30f, TempCloseCellPx = 60f;

    /// <summary>【TEMP】勢力名最大字級（像素）與最小（太小就不畫）。第 08-41 章：72→56，大勢力的名字不再壓滿整片。</summary>
    private const float TempLabelMaxPx = 56f, TempLabelMinPx = 11f;

    private static readonly Color TempPlateFill = new(0.09f, 0.11f, 0.20f, 0.93f);
    private static readonly Color TempPlateGold = new(0.80f, 0.66f, 0.36f);
    private static readonly Color TempPlateText = new(0.96f, 0.92f, 0.80f);
    private static readonly Color TempLairFill = new(0.24f, 0.04f, 0.05f, 0.95f);

    // ── 字型 ──────────────────────────────────────────────────────────────

    private static Font? _mapFont;
    private static bool _mapFontTried;

    /// <summary>地圖用的襯線字（Noto Serif CJK TC Bold 的子集，只含地名用字；缺的字退回系統字型）。</summary>
    private static Font MapFont()
    {
        if (_mapFontTried)
            return _mapFont ?? ThemeDB.FallbackFont;
        _mapFontTried = true;
        const string path = "res://assets/fonts/map_serif_bold.otf";
        if (ResourceLoader.Exists(path) && ResourceLoader.Load<FontFile>(path) is { } font)
        {
            font.Fallbacks = new Godot.Collections.Array<Font> { ThemeDB.FallbackFont };
            _mapFont = font;
        }
        return _mapFont ?? ThemeDB.FallbackFont;
    }

    /// <summary>以 <paramref name="center"/> 為中心畫一個字（直立）。</summary>
    private void DrawGlyphCentered(Font font, Vector2 center, string text, int size, Color color, Color outline, int outlineSize)
    {
        var width = font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X;
        var baseline = center + new Vector2(-width / 2f, (font.GetAscent(size) - font.GetDescent(size)) / 2f);
        if (outlineSize > 0)
            DrawStringOutline(font, baseline, text, HorizontalAlignment.Left, -1, size, outlineSize, outline);
        DrawString(font, baseline, text, HorizontalAlignment.Left, -1, size, color);
    }

    // ── 河流 ──────────────────────────────────────────────────────────────

    /// <summary>
    /// 第 08-56 章：河流是平滑的曲線。第 08-65 章（使用者 2026-11-29：河流還是很醜，粗細一樣、像水管、接縫看得到、河口切一截；
    /// 同意提案，動手前再看 CK3 與文明帝國的做法）：照世界資料裡每條河往下游的順序（<see cref="DemoHexCell.Downstream"/>）串成河，
    /// 不再從「哪些格是河」去猜誰接誰——
    /// <list type="bullet">
    /// <item>每條主流從源頭一路串到海（匯流處水量大的那條是主流），支流接到主流的河道上；</item>
    /// <item>寬度依水量（上游有幾格河，含支流）：源頭細、越往下游越寬，河口張開融進海；</item>
    /// <item>畫成一整條三角形帶（不是一段段折線），沒有外框與中間亮線；兩岸一條濕土色帶，水色跟海同一組；</item>
    /// <item>沿河道依走過的長度加蜿蜒（兩端不動，不跑出河格）；遠看（紙地圖）是細的藍墨線。</item>
    /// </list>
    /// CK3：河流資料標明源頭、匯流與每段寬度，引擎沿河生成河道；文明帝國 6：河沿著格邊、流進海或湖才結束。換世界才重算。
    /// </summary>
    private List<RiverLine>? _rivers;

    /// <summary>一條畫好的河：中心線（格座標）、每點的寬度比例（0～1.6）、最後一點是不是河口（流進海或湖）。</summary>
    private sealed record RiverLine(Vector2[] Points, float[] Widths, bool Mouth);

    /// <summary>
    /// 【TEMP】第 08-65 章河流：最細（源頭）的寬度比例、上游幾格河時到最寬、河口張開倍率、蜿蜒幅度（格）、蜿蜒的波長（格）、切圓次數。
    /// </summary>
    private const float TempRiverNarrow = 0.22f, TempRiverFullFlow = 40f, TempRiverMouth = 1.7f, TempRiverMeander = 0.2f, TempRiverWave = 1.6f;
    private const int TempRiverSmooth = 3;

    private static float RiverNoise(float x, int seed)
    {
        static float H(int i, int s) => ((i * 374761393 + s * 668265263) & 0x7fffffff) % 10007 / 10007f;
        var i0 = (int)MathF.Floor(x);
        var f = x - i0;
        var u = f * f * (3f - 2f * f);
        return Mathf.Lerp(H(i0, seed), H(i0 + 1, seed), u) - 0.5f;
    }

    private void EnsureRivers()
    {
        if (_rivers is not null || World is null)
            return;
        var world = World;
        _rivers = new List<RiverLine>();
        Vector2 At(Vector2I c) => Unwarp(new Vector2(c.X + 0.5f, c.Y + 0.5f));
        var down = new Dictionary<Vector2I, Vector2I>();
        foreach (var cell in world.Cells.Where(DemoProvinceMap.IsRiver))
            if (cell.Downstream is { } next)
                down[new Vector2I(cell.Column, cell.Row)] = new Vector2I(next.Column, next.Row);
        if (down.Count == 0)
            return;
        var inflow = new Dictionary<Vector2I, List<Vector2I>>();
        foreach (var (from, to) in down)
            if (down.ContainsKey(to))
                (inflow.TryGetValue(to, out var list) ? list : inflow[to] = new List<Vector2I>()).Add(from);
        // 水量＝上游有幾格河（含自己與支流）。
        var flow = new Dictionary<Vector2I, int>();
        int Flow(Vector2I cell)
        {
            if (flow.TryGetValue(cell, out var known))
                return known;
            flow[cell] = 1; // 防繞圈（資料保證沒有，測試檢查）
            var total = 1 + (inflow.TryGetValue(cell, out var ups) ? ups.Sum(Flow) : 0);
            flow[cell] = total;
            return total;
        }
        foreach (var cell in down.Keys)
            Flow(cell);
        // 匯流處水量最大的上游是主流，主流一路串下去；其他上游在這裡結束（接到主流上）。
        Vector2I? MainParent(Vector2I cell) => inflow.TryGetValue(cell, out var ups) && ups.Count > 0
            ? ups.OrderByDescending(u => flow[u]).ThenBy(u => u.Y).ThenBy(u => u.X).First() : null;
        float WidthOf(int f) => Mathf.Lerp(TempRiverNarrow, 1f, Mathf.Clamp(MathF.Sqrt(f / TempRiverFullFlow), 0f, 1f));
        var chains = new List<(List<Vector2> Points, List<float> Widths, bool Mouth, Vector2I? JoinCell)>();
        var chainOf = new Dictionary<Vector2I, int>();
        foreach (var source in down.Keys.Where(c => !inflow.ContainsKey(c)).OrderBy(c => c.Y).ThenBy(c => c.X))
        {
            var points = new List<Vector2>();
            var widths = new List<float>();
            var cell = source;
            var mouth = false;
            Vector2I? join = null;
            for (var guard = 0; guard < down.Count + 1; guard++)
            {
                chainOf[cell] = chains.Count;
                points.Add(At(cell));
                widths.Add(WidthOf(flow[cell]));
                var next = down[cell];
                if (!down.ContainsKey(next))
                {
                    // 河口：伸進海（湖）那一格一半，張開。
                    points.Add(At(cell).Lerp(At(next), 0.62f));
                    widths.Add(WidthOf(flow[cell]) * TempRiverMouth);
                    mouth = true;
                    break;
                }
                if (MainParent(next) != cell)
                {
                    join = next; // 支流：接到主流（畫好主流之後對齊到主流的河道上）
                    points.Add(At(next));
                    widths.Add(WidthOf(flow[cell]));
                    break;
                }
                cell = next;
            }
            chains.Add((points, widths, mouth, join));
        }
        var lines = new RiverLine?[chains.Count];
        for (var k = 0; k < chains.Count; k++)
        {
            var (points, widths, mouth, join) = chains[k];
            if (points.Count < 2)
                continue;
            // 角切圓（端點不動）。
            for (var n = 0; n < TempRiverSmooth; n++)
            {
                var p2 = new List<Vector2> { points[0] };
                var w2 = new List<float> { widths[0] };
                for (var i = 0; i + 1 < points.Count; i++)
                {
                    p2.Add(points[i].Lerp(points[i + 1], 0.25f));
                    p2.Add(points[i].Lerp(points[i + 1], 0.75f));
                    w2.Add(Mathf.Lerp(widths[i], widths[i + 1], 0.25f));
                    w2.Add(Mathf.Lerp(widths[i], widths[i + 1], 0.75f));
                }
                p2.Add(points[^1]);
                w2.Add(widths[^1]);
                (points, widths) = (p2, w2);
            }
            // 蜿蜒：沿河道走過的長度取雜訊，往法線方向偏（兩端不動，最多 TempRiverMeander 格，不跑出河格）。
            var walked = 0f;
            var bent = new Vector2[points.Count];
            for (var i = 0; i < points.Count; i++)
            {
                if (i > 0)
                    walked += points[i].DistanceTo(points[i - 1]);
                var dir = (points[Math.Min(i + 1, points.Count - 1)] - points[Math.Max(i - 1, 0)]).Normalized();
                var normal = new Vector2(-dir.Y, dir.X);
                var fade = Mathf.Min(1f, Mathf.Min(i, points.Count - 1 - i) / 8f);
                bent[i] = points[i] + normal * RiverNoise(walked / TempRiverWave, k + 1) * 2f * TempRiverMeander * fade;
            }
            lines[k] = new RiverLine(bent, widths.ToArray(), mouth);
        }
        // 支流的最後一點對齊到主流河道上最近的一點（主流蜿蜒過，原本的格中心可能偏在岸上）。
        for (var k = 0; k < chains.Count; k++)
        {
            if (lines[k] is not { } line || chains[k].JoinCell is not { } target || !chainOf.TryGetValue(target, out var main) || lines[main] is not { } stem)
                continue;
            var end = line.Points[^1];
            var best = stem.Points.OrderBy(p => p.DistanceSquaredTo(end)).First();
            line.Points[^1] = best;
        }
        _rivers.AddRange(lines.OfType<RiverLine>());
    }

    /// <summary>
    /// 第 08-65 章：河流畫成一整條三角形帶（每點左右各幾個頂點、頂點帶顏色，接縫看不出來）：先畫全部的濕土河岸、再畫全部的河水
    /// （支流的岸不會蓋到主流的水）。河水中央深、兩側淺，邊緣一像素淡出；遠看（紙地圖）是細的藍墨線、沒有河岸。
    /// </summary>
    private void DrawRivers(Vector2 origin, float cellPx)
    {
        EnsureRivers();
        if (_rivers is null || _rivers.Count == 0)
            return;
        // 第 08-66 章：有寫實材質、還沒有紙地圖素材時，遠看也是寫實地形，河照寫實的畫法。
        var paper = GroundTexturesReady ? 0f : 1f - Mathf.SmoothStep(22f, 34f, cellPx);
        var full = Mathf.Clamp(cellPx * 0.2f, 1.4f, 40f) * Mathf.Lerp(1f, 0.55f, paper);
        var view = new Rect2(Vector2.Zero, Size).Grow(cellPx * 2f);
        var bankColor = new Color(0.19f, 0.21f, 0.12f);
        var edgeColor = new Color(0.25f, 0.50f, 0.52f).Lerp(new Color(0.36f, 0.50f, 0.58f), paper);
        var deepColor = new Color(0.15f, 0.36f, 0.43f).Lerp(new Color(0.30f, 0.44f, 0.54f), paper);
        var bankPoints = new List<Vector2>();
        var bankColors = new List<Color>();
        var bankIndex = new List<int>();
        var waterPoints = new List<Vector2>();
        var waterColors = new List<Color>();
        var waterIndex = new List<int>();
        // 一條帶：每個中心點在法線上幾個位置（offsets，像素）各一個頂點，相鄰兩點之間兩兩連成三角形。
        void Strip(List<Vector2> pts, List<Color> cols, List<int> idx, Vector2[] screen, Vector2[] normals, Func<int, (float Offset, Color Color)[]> section)
        {
            var baseIndex = pts.Count;
            var width = 0;
            for (var i = 0; i < screen.Length; i++)
            {
                var ring = section(i);
                width = ring.Length;
                foreach (var (offset, color) in ring)
                {
                    pts.Add(screen[i] + normals[i] * offset);
                    cols.Add(color);
                }
            }
            for (var i = 0; i + 1 < screen.Length; i++)
                for (var j = 0; j + 1 < width; j++)
                {
                    var a = baseIndex + i * width + j;
                    var b = a + width;
                    idx.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
                }
        }
        foreach (var line in _rivers)
        {
            var n = line.Points.Length;
            var screen = new Vector2[n];
            var any = false;
            for (var i = 0; i < n; i++)
            {
                screen[i] = origin + line.Points[i] * cellPx;
                any |= view.HasPoint(screen[i]);
            }
            if (!any)
                continue;
            var normals = new Vector2[n];
            for (var i = 0; i < n; i++)
            {
                var dir = (screen[Math.Min(i + 1, n - 1)] - screen[Math.Max(i - 1, 0)]).Normalized();
                normals[i] = new Vector2(-dir.Y, dir.X);
            }
            float Half(int i) => Math.Max(0.6f, full * line.Widths[i] * 0.5f);
            // 河口最後兩點淡出，融進海。
            float Fade(int i) => line.Mouth && i >= n - 2 ? (i == n - 1 ? 0.15f : 0.75f) : 1f;
            if (paper < 0.99f)
            {
                var bankAlpha = 0.55f * (1f - paper);
                Strip(bankPoints, bankColors, bankIndex, screen, normals, i =>
                {
                    var h = Half(i);
                    var bank = h * 0.9f + Mathf.Clamp(cellPx * 0.05f, 1f, 7f);
                    var c = new Color(bankColor, bankAlpha * Fade(i));
                    var clear = new Color(bankColor, 0f);
                    return new[] { (-h - bank, clear), (-h * 0.7f, c), (h * 0.7f, c), (h + bank, clear) };
                });
            }
            Strip(waterPoints, waterColors, waterIndex, screen, normals, i =>
            {
                var h = Half(i);
                var a = Fade(i);
                var edge = new Color(edgeColor, a);
                var deep = new Color(deepColor, a);
                var soft = new Color(edgeColor, 0f);
                return new[] { (-h - 1f, soft), (-h, edge), (0f, deep), (h, edge), (h + 1f, soft) };
            });
        }
        var item = GetCanvasItem();
        if (bankIndex.Count > 0)
            RenderingServer.CanvasItemAddTriangleArray(item, bankIndex.ToArray(), bankPoints.ToArray(), bankColors.ToArray());
        if (waterIndex.Count > 0)
            RenderingServer.CanvasItemAddTriangleArray(item, waterIndex.ToArray(), waterPoints.ToArray(), waterColors.ToArray());
    }

    // ── 勢力名（文化、信仰模式是文化名、信仰名） ───────────────────────────────

    /// <summary>一個分組的名字：每個字在格座標上的位置與字的大小（格）。</summary>
    private sealed record GroupLabel(long Group, string Text, Vector2[] Positions, float Size, int Cells);

    private List<GroupLabel> _labels = new();

    private string? GroupName(long group) => _mode switch
    {
        // 第 08-24 章：王國寫「某某王國」；第 08-77 章（使用者 2026-11-29：除了王國之外看不出是村、鎮還是城）：
        // 其他勢力寫帶層級的名字「某某城」「某某鎮」（CK3 的伯國、公國名也帶頭銜等級）。
        Mode.Realm or Mode.Terrain => Sites?.Settlements.FirstOrDefault(s => s.Id == group) is { } head
            ? (Kingdoms.Contains((int)group) ? head.Name + "王國"
                : SettlementScale.TryGetValue(head.Id, out var headScale) ? DemoSettlementHistory.TitledName(head, headScale.Tier) : head.Name)
            : null,
        // 第 08-71 章（使用者 2026-11-29：家系模式應該像勢力模式那樣看得到家系名稱）：寫「某某家系」（祖先聚落的名字）。
        Mode.Lineage => Sites?.Settlements.FirstOrDefault(s => s.Id == group)?.Name is { } root ? root + "家系" : null,
        Mode.Culture => CultureNames.TryGetValue((int)group, out var c) ? c : null,
        Mode.Faith => FaithNames.TryGetValue((int)group, out var f) ? f : null,
        _ => null
    };

    private void BuildGroupLabels()
    {
        _labels = new List<GroupLabel>();
        // 第 08-70 章（使用者 2026-11-29：地形模式就不用顯示國家名稱）：地形模式只看山川，不寫勢力名。
        if (_provinces is null || World is null || _mode is not (Mode.Realm or Mode.Lineage or Mode.Culture or Mode.Faith))
            return;
        var byGroup = new Dictionary<long, HashSet<Vector2I>>();
        var provincesOf = new Dictionary<long, HashSet<int>>();
        for (var r = 0; r < World.Rows; r++)
            for (var c = 0; c < World.Columns; c++)
            {
                var p = _provinces.ProvinceAt(c, r);
                if (p == DemoProvinceMap.Wild)
                    continue;
                var g = _provinceGroup.GetValueOrDefault(p);
                if (g == 0)
                    continue;
                (byGroup.TryGetValue(g, out var set) ? set : byGroup[g] = new HashSet<Vector2I>()).Add(new Vector2I(c, r));
                (provincesOf.TryGetValue(g, out var ps) ? ps : provincesOf[g] = new HashSet<int>()).Add(p);
            }
        foreach (var (group, cells) in byGroup.OrderBy(kv => kv.Key))
        {
            var name = GroupName(group);
            // 只有一個省份的（獨立的小聚落）不寫勢力名：拉近時名牌就有名字，遠看不會滿地都是小字。
            if (string.IsNullOrEmpty(name) || cells.Count < 2 || provincesOf[group].Count < 2)
                continue;
            if (LayoutLabel(group, name.Replace("·", string.Empty, StringComparison.Ordinal), cells) is { } label)
                _labels.Add(label);
        }
    }

    /// <summary>
    /// 名字的排法（參考 CK3）：主軸＝各格位置的主成分方向（偏圓的取水平；偏直的由上往下），
    /// 中心＝離邊界最遠的格，沿主軸往兩邊量到邊界為止，字平均排開；字的大小取不超出寬度與每字分到的長度。
    /// </summary>
    private static GroupLabel? LayoutLabel(long group, string text, HashSet<Vector2I> cells)
    {
        var n = text.Length;
        if (n == 0)
            return null;
        double mx = 0, my = 0;
        foreach (var c in cells)
        {
            mx += c.X + 0.5;
            my += c.Y + 0.5;
        }
        mx /= cells.Count;
        my /= cells.Count;
        double sxx = 0, syy = 0, sxy = 0;
        foreach (var c in cells)
        {
            var dx = c.X + 0.5 - mx;
            var dy = c.Y + 0.5 - my;
            sxx += dx * dx;
            syy += dy * dy;
            sxy += dx * dy;
        }
        var trace = sxx + syy;
        var det = sxx * syy - sxy * sxy;
        var gap = Math.Sqrt(Math.Max(0, trace * trace / 4 - det));
        var l1 = trace / 2 + gap;
        var l2 = trace / 2 - gap;
        var angle = 0.5 * Math.Atan2(2 * sxy, sxx - syy);
        var axis = l1 < l2 * 1.4 ? new Vector2(1f, 0f) : new Vector2((float)Math.Cos(angle), (float)Math.Sin(angle));
        if (Math.Abs(axis.Y) > Math.Abs(axis.X) ? axis.Y < 0 : axis.X < 0)
            axis = -axis;
        var normal = new Vector2(-axis.Y, axis.X);

        // 離邊界最遠的格（四鄰有一格不是自己的就是邊界）。
        var depth = new Dictionary<Vector2I, int>();
        var queue = new Queue<Vector2I>();
        foreach (var c in cells)
            if (!cells.Contains(c + Vector2I.Right) || !cells.Contains(c + Vector2I.Left) || !cells.Contains(c + Vector2I.Up) || !cells.Contains(c + Vector2I.Down))
            {
                depth[c] = 1;
                queue.Enqueue(c);
            }
        while (queue.Count > 0)
        {
            var c = queue.Dequeue();
            foreach (var d in new[] { Vector2I.Right, Vector2I.Left, Vector2I.Up, Vector2I.Down })
                if (cells.Contains(c + d) && !depth.ContainsKey(c + d))
                {
                    depth[c + d] = depth[c] + 1;
                    queue.Enqueue(c + d);
                }
        }
        var centroid = new Vector2((float)mx, (float)my);
        var anchorCell = cells.OrderByDescending(c => depth.GetValueOrDefault(c))
            .ThenBy(c => (new Vector2(c.X + 0.5f, c.Y + 0.5f) - centroid).LengthSquared()).ThenBy(c => c.Y).ThenBy(c => c.X).First();
        var anchor = new Vector2(anchorCell.X + 0.5f, anchorCell.Y + 0.5f);
        // 往主軸兩邊量（容許一步出界，才跨得過細小的缺口）。
        float Extent(Vector2 dir)
        {
            float t = 0f, last = 0f;
            var misses = 0;
            while (t < 200f)
            {
                t += 0.25f;
                var p = anchor + dir * t;
                if (cells.Contains(new Vector2I(Mathf.FloorToInt(p.X), Mathf.FloorToInt(p.Y))))
                {
                    last = t;
                    misses = 0;
                }
                else if (++misses > 4)
                    break;
            }
            return last + 0.4f;
        }
        var ahead = Extent(axis);
        var behind = Extent(-axis);
        var width = Extent(normal) + Extent(-normal);
        var length = (ahead + behind) * 0.86f; // 兩端留一點邊
        var spacing = length / n;
        var size = Math.Min(width * 0.62f, spacing * 0.92f);
        if (spacing > size * 2.4f)
            spacing = size * 2.4f;
        var middle = anchor + axis * ((ahead - behind) / 2f);
        var positions = new Vector2[n];
        for (var i = 0; i < n; i++)
            positions[i] = middle + axis * ((i - (n - 1) / 2f) * spacing);
        return new GroupLabel(group, text, positions, size, cells.Count);
    }

    private void DrawGroupLabels(Vector2 origin, float cellPx)
    {
        if (_labels.Count == 0)
            return;
        // 遠看最清楚，拉近淡出（中距離改看名牌）。
        var fade = 1f - Mathf.SmoothStep(TempMidCellPx * 1.1f, TempCloseCellPx * 1.15f, cellPx);
        if (fade <= 0.02f)
            return;
        var font = MapFont();
        var view = new Rect2(Vector2.Zero, Size);
        foreach (var label in _labels)
        {
            var px = Math.Min(label.Size * cellPx, TempLabelMaxPx);
            if (px < TempLabelMinPx)
                continue;
            var size = (int)px;
            var fill = _mode is Mode.Realm or Mode.Terrain ? PoliticalRealmColor((int)label.Group)
                : _mode == Mode.Lineage ? LineageColor((int)label.Group)
                : _mode == Mode.Culture ? CultureColor((int)label.Group) : FaithColor((int)label.Group);
            // 第 08-41 章：紙地圖的墨色字＋淡淡的紙色暈邊（CK3 遠看的地名），不再用勢力色的亮邊。
            var ink = new Color(0.17f, 0.11f, 0.08f, 0.88f * fade);
            var glow = new Color(new Color(0.94f, 0.89f, 0.76f).Lerp(fill, 0.25f), 0.42f * fade);
            var outline = Math.Max(2, size / 12);
            for (var i = 0; i < label.Positions.Length; i++)
            {
                var at = origin + label.Positions[i] * cellPx;
                if (!view.Grow(px).HasPoint(at))
                    continue;
                DrawGlyphCentered(font, at, label.Text[i].ToString(), size, ink, glow, outline);
            }
        }
    }

    // ── 聚落徽章與名牌 ─────────────────────────────────────────────────────

    private void DrawHoldings(Vector2 origin, float cellPx)
    {
        if (World is null || Sites is null || _provinces is null)
            return;
        var mapFont = MapFont();
        var view = new Rect2(Vector2.Zero, Size).Grow(40f);
        // 勢力有幾個省份（大勢力的首都遠看也畫）。
        var realmSize = new Dictionary<int, int>();
        foreach (var id in _provinceIndex.Keys)
        {
            var realm = Territory.RealmOf(id);
            realmSize[realm] = realmSize.GetValueOrDefault(realm) + 1;
        }
        var sites = Sites.Settlements
            .Where(s => !s.IsRuin && !FadedRuins.Contains(s.Id) && SettlementScale.ContainsKey(s.Id))
            .Select(s => (Site: s, Scale: SettlementScale[s.Id], Capital: Territory.RealmOf(s.Id) == s.Id && realmSize.GetValueOrDefault(s.Id) >= 2))
            .OrderByDescending(x => x.Capital).ThenByDescending(x => x.Scale.Tier).ThenByDescending(x => x.Scale.Population).ThenBy(x => x.Site.Id)
            .ToList();
        var placed = new List<Rect2>();
        foreach (var (site, scale, capital) in sites)
        {
            var tier = scale.Tier;
            var far = cellPx < TempMidCellPx;
            var close = cellPx >= TempCloseCellPx;
            // 遠看：只畫有兩個以上省份的勢力首都；中距離：城鎮以上；拉近：全部。
            if (far && !(capital && realmSize.GetValueOrDefault(site.Id) >= 3))
                continue;
            var major = capital || tier >= DemoSettlementTier.Town;
            var center = PoliticalCenter(origin, cellPx, site.Column, site.Row);
            if (!view.HasPoint(center))
                continue;
            var radius = far ? 7f : Mathf.Clamp(cellPx * (major ? 0.2f : 0.15f), major ? 8f : 5f, major ? 15f : 11f);
            if (!far && !close && !major)
            {
                // 中距離的小村：只畫小圓點。
                DrawCircle(center, 3.2f, TempPlateGold.Darkened(0.2f));
                DrawCircle(center, 2.1f, TempPlateFill);
                continue;
            }
            DrawMedallion(center, radius, tier, capital, Kingdoms.Contains(site.Id));
            _plateHits.Add((new Rect2(center - new Vector2(radius, radius), new Vector2(radius, radius) * 2f).Grow(3f), site.Id));
            if (far)
                continue;
            var name = DemoSettlementHistory.TitledName(site, tier);
            var fontSize = tier >= DemoSettlementTier.City || capital ? 15 : tier == DemoSettlementTier.Town ? 13 : 12;
            if (close)
                fontSize += 1;
            var textWidth = mapFont.GetStringSize(name, HorizontalAlignment.Left, -1, fontSize).X;
            var plate = new Rect2(center.X - textWidth / 2f - 7f, center.Y + radius + 2f, textWidth + 14f, fontSize + 8f);
            if (placed.Any(r => r.Intersects(plate)))
                continue; // 擋到更重要的名牌就不畫（徽章照畫）
            placed.Add(plate);
            _plateHits.Add((plate.Grow(2f), site.Id));
            var hover = _hoverPlate == site.Id;
            DrawNamePlate(plate, TempPlateFill, capital || hover); // 左右兩端的金色小菱形（CK3 名牌的收尾）
            if (hover)
                DrawRect(plate, new Color(1f, 0.92f, 0.55f), false, 2f);
            DrawString(mapFont, new Vector2(plate.Position.X + 7f, plate.Position.Y + 4f + mapFont.GetAscent(fontSize)), name,
                HorizontalAlignment.Left, -1, fontSize, TempPlateText);
        }
    }

    /// <summary>聚落徽章：深藍圓底、金邊，中間是層級的圖形（帳篷、房子、塔、城堡）；勢力首都頭上一頂王冠。</summary>
    private void DrawMedallion(Vector2 c, float r, DemoSettlementTier tier, bool capital, bool kingdom = true)
    {
        DrawCircle(c + new Vector2(0f, 1.5f), r + 1.5f, new Color(0f, 0f, 0f, 0.35f));
        DrawCircle(c, r + 1.2f, TempPlateGold);
        DrawCircle(c, r, TempPlateFill);
        var ink = TempPlateText;
        var s = r * 0.62f;
        switch (tier)
        {
            case DemoSettlementTier.Camp:
                DrawColoredPolygon(new[] { c + new Vector2(-s, s * 0.7f), c + new Vector2(s, s * 0.7f), c + new Vector2(0f, -s * 0.85f) }, ink);
                DrawLine(c + new Vector2(0f, s * 0.7f), c + new Vector2(0f, 0f), TempPlateFill, Math.Max(1f, s * 0.22f));
                break;
            case DemoSettlementTier.Village:
                DrawRect(new Rect2(c + new Vector2(-s * 0.7f, -s * 0.05f), new Vector2(s * 1.4f, s * 0.8f)), ink);
                DrawColoredPolygon(new[] { c + new Vector2(-s * 0.95f, 0f), c + new Vector2(s * 0.95f, 0f), c + new Vector2(0f, -s * 0.85f) }, ink);
                break;
            case DemoSettlementTier.Town:
                DrawRect(new Rect2(c + new Vector2(-s * 0.45f, -s * 0.6f), new Vector2(s * 0.9f, s * 1.4f)), ink);
                for (var i = 0; i < 3; i++)
                    DrawRect(new Rect2(c + new Vector2(-s * 0.6f + i * s * 0.45f, -s * 0.9f), new Vector2(s * 0.3f, s * 0.35f)), ink);
                break;
            default:
                // 城市、首都：兩座塔夾一道牆。
                DrawRect(new Rect2(c + new Vector2(-s * 0.95f, -s * 0.55f), new Vector2(s * 0.55f, s * 1.35f)), ink);
                DrawRect(new Rect2(c + new Vector2(s * 0.4f, -s * 0.55f), new Vector2(s * 0.55f, s * 1.35f)), ink);
                DrawRect(new Rect2(c + new Vector2(-s * 0.45f, -s * 0.1f), new Vector2(s * 0.9f, s * 0.9f)), ink);
                foreach (var x in new[] { -s * 0.95f, -s * 0.62f, s * 0.4f, s * 0.73f })
                    DrawRect(new Rect2(c + new Vector2(x, -s * 0.8f), new Vector2(s * 0.22f, s * 0.3f)), ink);
                DrawRect(new Rect2(c + new Vector2(-s * 0.15f, s * 0.35f), new Vector2(s * 0.3f, s * 0.45f)), TempPlateFill);
                break;
        }
        if (!capital)
            return;
        var top = c - new Vector2(0f, r + 2f);
        if (!kingdom)
        {
            // 第 08-77 章：不是王國的勢力之首頭上插一面小旗（王冠只給王國，CK3 的頭銜等級一眼分得出）。
            var h = r * 1.15f;
            var gold = new Color(0.95f, 0.78f, 0.30f);
            var edge = new Color(0.35f, 0.22f, 0.06f);
            DrawLine(top + new Vector2(-r * 0.2f, 0f), top + new Vector2(-r * 0.2f, -h), edge, 2.2f);
            DrawLine(top + new Vector2(-r * 0.2f, 0f), top + new Vector2(-r * 0.2f, -h), gold, 1.2f);
            var flag = new[] { top + new Vector2(-r * 0.2f, -h), top + new Vector2(r * 0.75f, -h * 0.78f), top + new Vector2(-r * 0.2f, -h * 0.52f) };
            DrawColoredPolygon(flag, gold);
            DrawPolyline(new[] { flag[0], flag[1], flag[2], flag[0] }, edge, 1f);
            return;
        }
        // 王冠。
        var w = r * 0.9f;
        DrawColoredPolygon(new[]
        {
            top + new Vector2(-w, 0f), top + new Vector2(w, 0f), top + new Vector2(w, -w * 0.75f), top + new Vector2(w * 0.5f, -w * 0.35f),
            top + new Vector2(0f, -w * 0.9f), top + new Vector2(-w * 0.5f, -w * 0.35f), top + new Vector2(-w, -w * 0.75f)
        }, new Color(0.95f, 0.78f, 0.30f));
        DrawPolyline(new[]
        {
            top + new Vector2(-w, 0f), top + new Vector2(w, 0f), top + new Vector2(w, -w * 0.75f), top + new Vector2(w * 0.5f, -w * 0.35f),
            top + new Vector2(0f, -w * 0.9f), top + new Vector2(-w * 0.5f, -w * 0.35f), top + new Vector2(-w, -w * 0.75f), top + new Vector2(-w, 0f)
        }, new Color(0.35f, 0.22f, 0.06f), 1f);
    }

    // ── 怪物巢穴 ─────────────────────────────────────────────────────────────

    /// <summary>
    /// 地下城：有怪物的畫暗紅圓底的骷髏與數量（遠看也畫，威脅要看得到）；沉寂的只在拉近時畫灰色。
    /// 地盤本身由著色器塗成暗紅斜紋。
    /// </summary>
    /// <summary>
    /// 第 08-23 章：商路——賣糧的村莊到市集。第 08-63 章（使用者 2026-11-29：連在一起的線看不出是什麼，像在開戰）：平常不畫
    /// （CK3 地圖上沒有商路線）；滑鼠移到聚落、或選到聚落時，才畫出它買賣糧的路線：淺褐細點線，上面一個商隊徽章
    /// （交易圖示）從賣糧的村莊走向市集（文明帝國的商隊是地圖上看得到的單位）；滑鼠移到線上說明誰賣糧給誰。
    /// </summary>
    private void DrawTradeLinks(Vector2 origin, float cellPx)
    {
        _tradeHits.Clear();
        if (TradeLinks.Count == 0 || cellPx < TempMidCellPx || _mode is not (Mode.Realm or Mode.Terrain) || Sites is null)
            return;
        var focus = new HashSet<DemoCellRef>();
        if (_hoverPlate is { } hovered && SiteOf(hovered) is { } site)
            focus.Add(new DemoCellRef(site.Column, site.Row));
        if (Highlight is { } marked)
            focus.Add(new DemoCellRef(marked.Column, marked.Row));
        var links = TradeLinks.Where(l => focus.Contains(l.From) || focus.Contains(l.To)).ToList();
        if (links.Count == 0)
            return;
        var dot = Mathf.Clamp(cellPx * 0.03f, 1.2f, 2.4f);
        var gap = Mathf.Clamp(cellPx * 0.12f, 6f, 12f);
        var ink = new Color(0.88f, 0.77f, 0.55f, 0.95f);
        var shadow = new Color(0.10f, 0.07f, 0.03f, 0.55f);
        var badge = Mathf.Clamp(cellPx * 0.16f, 9f, 15f);
        var icon = PixelParts.Texture("b12_ic_cat_trade");
        var now = AnimMs; // 第 08-73 章：暫停時商隊停住
        foreach (var (from, to) in links)
        {
            var a = PoliticalCenter(origin, cellPx, from.Column, from.Row);
            var b = PoliticalCenter(origin, cellPx, to.Column, to.Row);
            var length = a.DistanceTo(b);
            if (length < 1f)
                continue;
            var dir = (b - a) / length;
            // 兩端各留一點空（不壓到聚落徽章）。
            var start = a + dir * Mathf.Min(length * 0.25f, cellPx * 0.3f);
            var end = b - dir * Mathf.Min(length * 0.25f, cellPx * 0.35f);
            var span = start.DistanceTo(end);
            for (var t = 0f; t <= span; t += gap)
            {
                var p = start + dir * t;
                DrawCircle(p + new Vector2(0.8f, 1.2f), dot + 0.6f, shadow);
                DrawCircle(p, dot, ink);
            }
            // 商隊：每條路錯開起點，TempCaravanMs 走完一趟（從村莊走向市集）。
            var phase = (ulong)Math.Abs(from.Column * 7919 + from.Row * 104729) % TempCaravanMs;
            var at = start.Lerp(end, (now + phase) % TempCaravanMs / (float)TempCaravanMs);
            DrawCircle(at + new Vector2(0f, 1.5f), badge + 1.5f, new Color(0f, 0f, 0f, 0.35f));
            DrawCircle(at, badge + 1.2f, TempPlateGold);
            DrawCircle(at, badge, TempPlateFill);
            if (icon is not null)
                DrawTextureRect(icon, new Rect2(at - Vector2.One * badge * 0.72f, Vector2.One * badge * 1.44f), false);
            _tradeHits.Add((start, end, from, to));
        }
        _animatedOnScreen = true;
    }

    /// <summary>【TEMP】第 08-63 章：商隊徽章走完一趟幾毫秒。</summary>
    private const ulong TempCaravanMs = 4200;

    /// <summary>第 08-63 章：這一次重畫時畫出來的商路（滑鼠提示用）。</summary>
    private readonly List<(Vector2 A, Vector2 B, DemoCellRef From, DemoCellRef To)> _tradeHits = new();

    /// <summary>第 08-63 章：滑鼠在商路線上時的說明（沒有＝null）。</summary>
    private string? TradeTip(Vector2 position)
    {
        foreach (var (a, b, from, to) in _tradeHits)
        {
            var ab = b - a;
            var k = Mathf.Clamp((position - a).Dot(ab) / Math.Max(ab.LengthSquared(), 1f), 0f, 1f);
            if (position.DistanceTo(a + ab * k) > 7f)
                continue;
            var seller = Sites?.SettlementAt(from.Column, from.Row)?.Name ?? "村莊";
            var buyer = Sites?.SettlementAt(to.Column, to.Row)?.Name ?? "市集";
            _tipRows.Clear();
            _tipTitle = "糧食貿易";
            _tipRows.Add((IcFood, $"{seller}把多的糧賣給{buyer}"));
            return $"糧食貿易：{seller}把多的糧賣給{buyer}";
        }
        return null;
    }

    /// <summary>
    /// 第 08-42 章：航線——沿海路畫的虛線（暢通＝淡色、慢慢流動；封鎖＝暗紅，在第一格被怪物佔的海畫一個叉）。
    /// 路徑用兩次切角（Chaikin）磨圓，不是一格一格的折線。
    /// </summary>
    private void DrawSeaLanes(Vector2 origin, float cellPx)
    {
        _laneLines.Clear(); // 第 08-67 章：船沿著這些折線走
        if (SeaLanes.Count == 0 || _mode is not (Mode.Realm or Mode.Terrain) || Sites is null)
            return;
        var view = new Rect2(Vector2.Zero, Size).Grow(60f);
        var width = Mathf.Clamp(cellPx * 0.045f, 1.2f, 3f);
        var dash = Mathf.Clamp(cellPx * 0.22f, 4f, 14f);
        var flow = (AnimMs / 1400f) % 1f; // 第 08-73 章：暫停時航線不流動
        var open = new Color(0.96f, 0.94f, 0.86f, 0.85f);
        var closed = new Color(0.78f, 0.16f, 0.12f, 0.9f);
        var shadow = new Color(0.05f, 0.08f, 0.12f, 0.45f);
        var byId = Sites.Settlements.ToDictionary(s => s.Id);
        foreach (var lane in SeaLanes)
        {
            if (!byId.TryGetValue(lane.From, out var a) || !byId.TryGetValue(lane.To, out var b) || lane.Path.Count == 0)
                continue;
            var points = new List<Vector2> { PoliticalCenter(origin, cellPx, a.Column, a.Row) };
            points.AddRange(lane.Path.Select(c => PoliticalCenter(origin, cellPx, c.Column, c.Row)));
            points.Add(PoliticalCenter(origin, cellPx, b.Column, b.Row));
            var box = new Rect2(points[0], Vector2.Zero);
            foreach (var p in points)
                box = box.Expand(p);
            if (!view.Intersects(box))
                continue;
            for (var pass = 0; pass < 2; pass++)
            {
                var smooth = new List<Vector2> { points[0] };
                for (var i = 0; i + 1 < points.Count; i++)
                {
                    smooth.Add(points[i].Lerp(points[i + 1], 0.25f));
                    smooth.Add(points[i].Lerp(points[i + 1], 0.75f));
                }
                smooth.Add(points[^1]);
                points = smooth;
            }
            _laneLines.Add((points.ToArray(), lane.Blocked, lane.From));
            var color = lane.Blocked ? closed : open;
            // 兩端留一點空（不壓到港口的徽章），沿路依長度畫虛線。
            var total = 0f;
            for (var i = 0; i + 1 < points.Count; i++)
                total += points[i].DistanceTo(points[i + 1]);
            var skip = Mathf.Min(total * 0.2f, cellPx * 0.45f);
            var phase = lane.Blocked ? 0f : flow * dash * 2f;
            var walked = 0f;
            for (var i = 0; i + 1 < points.Count; i++)
            {
                var p0 = points[i];
                var p1 = points[i + 1];
                var len = p0.DistanceTo(p1);
                if (len < 0.01f)
                    continue;
                // 這一小段落在第幾個虛線週期：只畫「實」的那一半。
                for (var t = 0f; t < len; )
                {
                    var at = walked + t;
                    var cycle = (at - phase) % (dash * 2f);
                    if (cycle < 0f)
                        cycle += dash * 2f;
                    var step = cycle < dash ? Mathf.Min(dash - cycle, len - t) : Mathf.Min(dash * 2f - cycle, len - t);
                    if (cycle < dash && at > skip && at < total - skip)
                    {
                        var q0 = p0.Lerp(p1, t / len);
                        var q1 = p0.Lerp(p1, (t + step) / len);
                        DrawLine(q0 + new Vector2(0f, 1.2f), q1 + new Vector2(0f, 1.2f), shadow, width + 1f, true);
                        DrawLine(q0, q1, color, width, true);
                    }
                    t += Mathf.Max(step, 0.5f);
                }
                walked += len;
            }
            if (lane.Blocked && lane.BlockedAt >= 0 && lane.BlockedAt < lane.Path.Count)
            {
                var c = PoliticalCenter(origin, cellPx, lane.Path[lane.BlockedAt].Column, lane.Path[lane.BlockedAt].Row);
                var r = Mathf.Clamp(cellPx * 0.22f, 4f, 10f);
                DrawCircle(c, r * 1.25f, new Color(0.10f, 0.02f, 0.02f, 0.75f));
                DrawLine(c - new Vector2(r, r) * 0.7f, c + new Vector2(r, r) * 0.7f, closed.Lightened(0.25f), Mathf.Max(1.5f, width * 1.2f), true);
                DrawLine(c + new Vector2(-r, r) * 0.7f, c + new Vector2(r, -r) * 0.7f, closed.Lightened(0.25f), Mathf.Max(1.5f, width * 1.2f), true);
            }
        }
        _animatedOnScreen = true;
    }

    private void DrawLairs(Vector2 origin, float cellPx)
    {
        if (World is null || _provinces is null)
            return;
        var font = MapFont();
        var view = new Rect2(Vector2.Zero, Size).Grow(40f);
        var active = new HashSet<DemoCellRef>();
        var far = cellPx < TempMidCellPx;
        foreach (var nest in _provinces.Nests)
        {
            var cell = nest.Dungeon.Cell;
            active.Add(cell);
            var center = PoliticalCenter(origin, cellPx, cell.Column, cell.Row);
            if (!view.HasPoint(center))
                continue;
            // 第 08-78 章（使用者 2026-11-29：地下城圖示跟城鎮圖示風格不一樣）：跟聚落同一套圓章——同樣大小、金邊，
            // 底色暗紅、中間白色洞口與獠牙；等級＝上方金點（位置同首都的王冠）；怪物數＝右下小圓標（CK3 各種領地同一種框、只換圖形與顏色）。
            var r = far ? 7f : Mathf.Clamp(cellPx * 0.2f, 8f, 15f);
            var full = nest.Monsters >= DemoMonsters.Cap(nest.Dungeon);
            if (full)
            {
                // 第 12-2h 章：滿員的地下城隨時會爆發獸潮——外圈閃紅光（介面提示，照真實時間閃）。
                var pulse = 0.5f + 0.5f * Mathf.Sin(Time.GetTicksMsec() / 260f);
                DrawArc(center, r + 4f + pulse * 3f, 0f, Mathf.Tau, 32, new Color(1f, 0.25f, 0.15f, 0.55f + 0.4f * pulse), 2.5f, true);
                _animatedOnScreen = true;
            }
            DrawLairMedallion(center, r, TempPlateGold, TempLairFill, TempPlateText);
            if (!far)
                DrawLevelPips(center, r, nest.Dungeon.Layers);
            DrawCountChip(center + new Vector2(r * 0.85f, r * 0.75f), Math.Max(6.5f, r * 0.55f), nest.Monsters, full);
            if (far)
                continue;
            var text = nest.Dungeon.Name + (full ? "　獸潮將至" : "");
            var size = cellPx >= TempCloseCellPx ? 14 : 13;
            var width = font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X;
            var plate = new Rect2(center.X - width / 2f - 7f, center.Y + r + 2f, width + 14f, size + 8f);
            DrawNamePlate(plate, TempLairPlate, false);
            DrawString(font, new Vector2(plate.Position.X + 7f, plate.Position.Y + 4f + font.GetAscent(size)), text, HorizontalAlignment.Left, -1, size,
                full ? new Color(1f, 0.72f, 0.62f) : TempPlateText);
        }
        if (cellPx < TempCloseCellPx)
            return;
        foreach (var cell in Dungeons)
        {
            if (active.Contains(cell) || !World.Contains(cell.Column, cell.Row))
                continue;
            var center = PoliticalCenter(origin, cellPx, cell.Column, cell.Row);
            if (!view.HasPoint(center))
                continue;
            // 沉寂的地下城：同一個圓章，灰色半透明。
            DrawLairMedallion(center, Mathf.Clamp(cellPx * 0.16f, 6f, 11f), new Color(0.62f, 0.60f, 0.56f, 0.8f),
                new Color(0.30f, 0.29f, 0.28f, 0.8f), new Color(0.78f, 0.76f, 0.72f, 0.85f));
        }
    }

    /// <summary>【TEMP】第 08-78 章：地下城名牌的底色（暗紅，跟聚落的深藍名牌同一種樣式）。</summary>
    private static readonly Color TempLairPlate = new(0.22f, 0.04f, 0.05f, 0.93f);

    /// <summary>第 08-78 章：名牌——底色、金框、左右兩端金色小菱形（聚落與地下城共用）。</summary>
    private void DrawNamePlate(Rect2 plate, Color fill, bool strong)
    {
        DrawRect(plate, fill);
        DrawRect(plate, TempPlateGold, false, strong ? 2f : 1f);
        foreach (var x in new[] { plate.Position.X, plate.End.X })
        {
            var mid = new Vector2(x, plate.Position.Y + plate.Size.Y / 2f);
            DrawColoredPolygon(new[] { mid + new Vector2(-3f, 0f), mid + new Vector2(0f, -3f), mid + new Vector2(3f, 0f), mid + new Vector2(0f, 3f) }, TempPlateGold);
        }
    }

    /// <summary>第 08-78 章：地下城圓章——跟聚落徽章同樣的圓底金邊，中間是洞口（拱形）與上下獠牙。</summary>
    private void DrawLairMedallion(Vector2 c, float r, Color rim, Color fill, Color ink)
    {
        DrawCircle(c + new Vector2(0f, 1.5f), r + 1.5f, new Color(0f, 0f, 0f, 0.35f));
        DrawCircle(c, r + 1.2f, rim);
        DrawCircle(c, r, fill);
        var s = r * 0.62f;
        // 洞口：半圓拱＋直邊，裡面挖成底色。
        var arch = new List<Vector2> { c + new Vector2(-s, s * 0.75f) };
        for (var i = 0; i <= 12; i++)
        {
            var a = Mathf.Pi + Mathf.Pi * i / 12f;
            arch.Add(c + new Vector2(Mathf.Cos(a) * s, -s * 0.05f + Mathf.Sin(a) * s * 0.9f));
        }
        arch.Add(c + new Vector2(s, s * 0.75f));
        DrawColoredPolygon(arch.ToArray(), ink);
        var inner = arch.Select(p => c + (p - c) * 0.68f + new Vector2(0f, s * 0.24f)).ToArray();
        DrawColoredPolygon(inner, fill);
        // 獠牙：上排兩顆、下排一顆。
        var tooth = s * 0.22f;
        foreach (var x in new[] { -0.28f, 0.28f })
        {
            var root = c + new Vector2(x * s, -s * 0.38f);
            DrawColoredPolygon(new[] { root + new Vector2(-tooth * 0.6f, 0f), root + new Vector2(tooth * 0.6f, 0f), root + new Vector2(0f, tooth * 1.4f) }, ink);
        }
        var low = c + new Vector2(0f, s * 0.68f);
        DrawColoredPolygon(new[] { low + new Vector2(-tooth * 0.6f, 0f), low + new Vector2(tooth * 0.6f, 0f), low + new Vector2(0f, -tooth * 1.3f) }, ink);
    }

    /// <summary>第 08-78 章：地下城等級＝圓章上方的金點（最多畫 5 顆，再多寫數字）。</summary>
    private void DrawLevelPips(Vector2 c, float r, int level)
    {
        var count = Math.Clamp(level, 1, 5);
        var dot = Math.Max(1.8f, r * 0.16f);
        var gap = dot * 2.6f;
        var y = c.Y - r - dot - 3f;
        for (var i = 0; i < count; i++)
        {
            var at = new Vector2(c.X + (i - (count - 1) / 2f) * gap, y);
            DrawCircle(at, dot + 0.8f, new Color(0.35f, 0.22f, 0.06f));
            DrawCircle(at, dot, new Color(0.95f, 0.78f, 0.30f));
        }
        if (level > 5)
            DrawGlyphCentered(MapFont(), new Vector2(c.X + (count / 2f + 0.6f) * gap, y), $"+{level - 5}", 10, new Color(0.95f, 0.78f, 0.30f), new Color(0.1f, 0.06f, 0.02f, 0.9f), 2);
    }

    /// <summary>第 08-78 章：怪物數小圓標（滿員變紅）。</summary>
    private void DrawCountChip(Vector2 c, float r, long count, bool full)
    {
        DrawCircle(c, r + 1f, TempPlateGold);
        DrawCircle(c, r, full ? new Color(0.72f, 0.10f, 0.08f) : new Color(0.16f, 0.05f, 0.05f, 0.95f));
        DrawGlyphCentered(MapFont(), c, count.ToString(System.Globalization.CultureInfo.InvariantCulture), (int)Math.Clamp(r * 1.3f, 9f, 13f),
            TempPlateText, new Color(0f, 0f, 0f, 0f), 0);
    }
}
