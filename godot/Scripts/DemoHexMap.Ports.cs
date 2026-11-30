using Godot;
using WorldSimulation.Core.World.Demo;

namespace WorldSimulation.GodotClient;

/// <summary>
/// 第 08-67 章（使用者 2026-11-29：地圖上的港口跟船可以顯示出來，更直觀看出該領地有沒有海上航行能力）：
/// 參考文明帝國 6（港口是岸邊的一個港區圖示、船艦是看得到的單位、海上商路有船在走）與 CK3（軍隊過海時變成船）——
/// <list type="bullet">
/// <item>有港口的聚落：靠海那一側的海面一個錨的徽章，旁邊停一艘船（船帆的小旗是勢力色）；</item>
/// <item>沒有港口但會造船的靠海聚落：岸邊停一艘船；</item>
/// <item>暢通的航線上有船來回航行；被封鎖的航線上沒有船（照舊畫紅線與叉）；</item>
/// <item>遠征隔海時，行軍的棋子換成船（<see cref="DrawShip"/>）。</item>
/// </list>
/// 中距離以上、勢力與地形模式才畫。第 08-99 章起用船的素材（MAP_SHIP），小旗染勢力色；素材缺少時畫簡單的帆船剪影。只改畫面。
/// </summary>
public partial class DemoHexMap
{
    /// <summary>有完好港口的聚落（觀察者介面每次刷新時給）。</summary>
    public IReadOnlySet<int> PortSites { get; set; } = new HashSet<int>();

    /// <summary>出得了海的聚落（有港口，或靠海又會造船）。</summary>
    public IReadOnlySet<int> SailSites { get; set; } = new HashSet<int>();

    /// <summary>這一次重畫時航線的畫面折線（<see cref="DrawSeaLanes"/> 算好，船沿著走）。</summary>
    private readonly List<(Vector2[] Points, bool Blocked, int From)> _laneLines = new();

    /// <summary>【TEMP】第 08-67 章：船的高度（像素）、航線上的船走完一趟幾毫秒。</summary>
    private const float TempShipHeight = 26f;

    /// <summary>【TEMP】第 08-99 章：船的素材上小旗的位置（占圖寬高的比例：旗桿 x、上緣 y、旗尖 x、旗尖 y、下緣 y）。</summary>
    private static readonly float[] TempShipFlag = { 0.461f, 0.08f, 0.585f, 0.105f, 0.128f };
    private const ulong TempShipVoyageMs = 9000;

    private Color FlagOf(int settlementId)
        => Territory.Realm.ContainsKey(settlementId) ? PoliticalRealmColor(Territory.RealmOf(settlementId)) : TempTroopColor;

    private void DrawPorts(Vector2 origin, float cellPx)
    {
        if (World is null || Sites is null || cellPx < TempMidCellPx || _mode is not (Mode.Realm or Mode.Terrain))
            return;
        var view = new Rect2(Vector2.Zero, Size).Grow(cellPx);
        var icon = PixelParts.Texture("b12_ic_cat_transport");
        var badge = Mathf.Clamp(cellPx * 0.13f, 8f, 13f);
        var sailing = _laneLines.Where(l => !l.Blocked).Select(l => l.From).ToHashSet();
        var any = false;
        foreach (var id in SailSites)
        {
            if (SiteOf(id) is not { IsRuin: false } site)
                continue;
            Vector2? toSea = null;
            foreach (var (dc, dr) in new[] { (0, 1), (1, 0), (-1, 0), (0, -1) })
                if (World.Contains(site.Column + dc, site.Row + dr) && World.GetCell(site.Column + dc, site.Row + dr) is { Sea: true })
                {
                    toSea = new Vector2(dc, dr);
                    break;
                }
            if (toSea is not { } d)
                continue;
            var dock = PoliticalCenter(origin, cellPx, site.Column, site.Row) + d * cellPx * 0.62f;
            if (!view.HasPoint(dock))
                continue;
            any = true;
            var side = new Vector2(-d.Y, d.X);
            // 停在港邊的船（有開出去的航線時，船在航線上走）。
            if (!sailing.Contains(id))
                DrawShip(dock + side * badge * 1.9f + d * badge * 0.4f, FlagOf(id), d.X < 0f, 0.7f);
            if (PortSites.Contains(id))
            {
                DrawCircle(dock + new Vector2(0f, 1.5f), badge + 1.5f, new Color(0f, 0f, 0f, 0.35f));
                DrawCircle(dock, badge + 1.2f, TempPlateGold);
                DrawCircle(dock, badge, TempPlateFill);
                if (icon is not null)
                    DrawTextureRect(icon, new Rect2(dock - Vector2.One * badge * 0.75f, Vector2.One * badge * 1.5f), false);
            }
        }
        // 航線上的船：來回航行（每條錯開起點）；被封鎖的航線沒有船。
        var now = AnimMs; // 第 08-73 章：暫停時船停住
        foreach (var (points, blocked, from) in _laneLines)
        {
            if (blocked || points.Length < 2)
                continue;
            var period = TempShipVoyageMs + (ulong)(points.Length * 40);
            var phase = (now + (ulong)Math.Abs(from * 7919)) % (period * 2);
            var t = phase < period ? phase / (float)period : 2f - phase / (float)period;
            var (at, index) = Along(points, t);
            if (!view.HasPoint(at))
                continue;
            any = true;
            var ahead = points[Math.Min(index + 1, points.Length - 1)] - points[index];
            var goingBack = phase >= period;
            DrawShip(at, FlagOf(from), goingBack ? ahead.X > 0f : ahead.X < 0f, 0.75f);
        }
        if (any)
            _animatedOnScreen = true;
    }

    /// <summary>
    /// 一艘船（站在 <paramref name="foot"/> 的水線上）：有素材（MAP_SHIP）用素材，沒有就畫帆船剪影——木殼、桅杆、兩面米色帆、頂上一面勢力色小旗。
    /// <paramref name="faceLeft"/>＝船頭朝左。
    /// </summary>
    private void DrawShip(Vector2 foot, Color flag, bool faceLeft, float scale = 1f)
    {
        var h = TempShipHeight * scale;
        DrawSetTransform(foot + new Vector2(1f, 1f), 0f, new Vector2(1f, 0.28f));
        DrawCircle(Vector2.Zero, h * 0.55f, new Color(0f, 0f, 0f, 0.30f));
        DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
        if (ArtAssets.Texture(ArtAssets.MapShip) is { } art)
        {
            var size = new Vector2(h * art.GetWidth() / Math.Max(1, art.GetHeight()), h);
            DrawSetTransform(foot, 0f, new Vector2(faceLeft ? -1f : 1f, 1f));
            var corner = new Vector2(-size.X / 2f, -size.Y);
            DrawTextureRect(art, new Rect2(corner, size), false);
            // 第 08-99 章：桅杆頂的小旗染勢力色（素材的旗是白的；位置照素材量的）。
            Vector2 A(float x, float y) => corner + new Vector2(x * size.X, y * size.Y);
            DrawColoredPolygon(new[] { A(TempShipFlag[0], TempShipFlag[1]), A(TempShipFlag[2], TempShipFlag[3]), A(TempShipFlag[0], TempShipFlag[4]) },
                new Color(flag, 0.92f));
            DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
            return;
        }
        var f = faceLeft ? -1f : 1f;
        Vector2 P(float x, float y) => foot + new Vector2(x * h * f, y * h);
        // 船尾的水花。
        DrawLine(P(-0.62f, -0.02f), P(-0.95f, 0.04f), new Color(0.92f, 0.96f, 0.96f, 0.55f), Math.Max(1f, h * 0.05f), true);
        DrawColoredPolygon(new[] { P(-0.55f, -0.20f), P(0.60f, -0.20f), P(0.40f, 0.03f), P(-0.42f, 0.03f) }, new Color(0.33f, 0.21f, 0.12f));
        DrawLine(P(-0.52f, -0.17f), P(0.56f, -0.17f), new Color(0.55f, 0.38f, 0.22f), Math.Max(1f, h * 0.04f), true);
        DrawLine(P(0f, -0.20f), P(0f, -1.0f), new Color(0.22f, 0.14f, 0.08f), Math.Max(1f, h * 0.05f), true);
        DrawColoredPolygon(new[] { P(0.04f, -0.92f), P(0.46f, -0.30f), P(0.04f, -0.28f) }, new Color(0.95f, 0.92f, 0.82f));
        DrawColoredPolygon(new[] { P(-0.04f, -0.78f), P(-0.04f, -0.30f), P(-0.34f, -0.30f) }, new Color(0.88f, 0.84f, 0.72f));
        DrawColoredPolygon(new[] { P(0f, -1.0f), P(0.26f, -0.93f), P(0f, -0.86f) }, flag);
    }
}
