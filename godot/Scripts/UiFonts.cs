using Godot;

namespace WorldSimulation.GodotClient;

/// <summary>
/// 第 08-74 章（使用者 2026-11-29：調整粗體字的使用，目前難以辨識）：介面的粗體字。
/// Godot 預設的粗體是把一般字「描粗」（加粗 1.2），中文筆畫多會糊成一團；改用系統裡真正的粗體中文字型
/// （Windows 微軟正黑體、macOS 蘋方、Linux 思源黑體），找不到時才退回輕微描粗。
/// </summary>
public static class UiFonts
{
    /// <summary>【TEMP】找不到粗體字型時的描粗程度（Godot 預設 1.2，太糊）。</summary>
    private const float TempFallbackEmbolden = 0.35f;

    private static Font? _bold;

    public static Font Bold => _bold ??= Create();

    private static Font Create()
    {
        var fallback = new FontVariation { BaseFont = ThemeDB.FallbackFont, VariationEmbolden = TempFallbackEmbolden };
        return new SystemFont
        {
            FontNames = new[] { "Microsoft JhengHei UI", "Microsoft JhengHei", "PingFang TC", "Noto Sans CJK TC", "Noto Sans TC", "Source Han Sans TC" },
            FontWeight = 700,
            Fallbacks = new Godot.Collections.Array<Font> { fallback }
        };
    }
}
