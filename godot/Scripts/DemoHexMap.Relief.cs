using Godot;
using WorldSimulation.Core.World.Demo;

namespace WorldSimulation.GodotClient;

/// <summary>
/// 第 08-99a 章（地圖改寫實地形第 2 步）：由地形推的高度圖——丘陵格周圍 <see cref="TempMountainRadius"/> 格內丘陵越多就越高
/// （成片的丘陵中心是山、最高處積雪）；著色器用它決定岩地、山岩、雪的範圍與山的明暗。換世界才重算。只改畫面。
/// </summary>
public partial class DemoHexMap
{
    /// <summary>【TEMP】第 08-99a 章：算山的高度看周圍幾格內的丘陵。</summary>
    private const int TempMountainRadius = 2;

    private object? _reliefWorld;
    private ImageTexture? _reliefTexture;

    /// <summary>高度圖：R＝這一格的高度（丘陵格周圍丘陵的比例，再跟相鄰格平均一次；不是丘陵＝0）。</summary>
    private void BuildRelief()
    {
        if (World is null || _politicalMaterial is null || ReferenceEquals(_reliefWorld, World))
            return;
        _reliefWorld = World;
        var columns = World.Columns;
        var rows = World.Rows;
        bool Hill(int c, int r) => World.Contains(c, r) && World.GetCell(c, r).Terrain == DemoTerrain.Hills;
        var raw = new float[columns * rows];
        for (var r = 0; r < rows; r++)
            for (var c = 0; c < columns; c++)
            {
                if (!Hill(c, r))
                    continue;
                int hills = 0, all = 0;
                for (var dr = -TempMountainRadius; dr <= TempMountainRadius; dr++)
                    for (var dc = -TempMountainRadius; dc <= TempMountainRadius; dc++)
                    {
                        if (!World.Contains(c + dc, r + dr))
                            continue;
                        all++;
                        if (Hill(c + dc, r + dr))
                            hills++;
                    }
                raw[r * columns + c] = all == 0 ? 0f : hills / (float)all;
            }
        var bytes = new byte[columns * rows * 4];
        for (var r = 0; r < rows; r++)
            for (var c = 0; c < columns; c++)
            {
                var at = r * columns + c;
                var value = 0f;
                if (raw[at] > 0f)
                {
                    // 跟相鄰的丘陵格平均一次，山勢連成一片、不會一格一格跳。
                    float sum = 0f;
                    var n = 0;
                    for (var dr = -1; dr <= 1; dr++)
                        for (var dc = -1; dc <= 1; dc++)
                            if (World.Contains(c + dc, r + dr) && raw[(r + dr) * columns + c + dc] > 0f)
                            {
                                sum += raw[(r + dr) * columns + c + dc];
                                n++;
                            }
                    value = n == 0 ? raw[at] : (raw[at] + sum / n) / 2f;
                }
                bytes[at * 4] = (byte)Math.Clamp(value * 255f, 0f, 255f);
                bytes[at * 4 + 3] = 255;
            }
        _reliefTexture = Upload(_reliefTexture, columns, rows, bytes);
        _politicalMaterial.SetShaderParameter("relief", _reliefTexture);
        _politicalMaterial.SetShaderParameter("relief_ready", 1f);
    }
}
