using System.Globalization;
using Godot;
using WorldSimulation.Core.World.Demo;

namespace WorldSimulation.GodotClient;

/// <summary>
/// 第 08-80 章（使用者 2026-11-29：無法看出有哪些地方宣戰、討伐，也看不出戰況；提案後「你直接做」）：
/// 地圖左上角常駐「進行中的衝突」卡片（參考 CK3 左上角的戰爭圖示）——征服戰爭、獨立戰爭與內戰、遠征地下城、獸潮，
/// 每張一行雙方、一條優劣條（攻方色往右＝攻方佔上風）、一行戰況；點一下地圖移過去並打開戰況。最多 <see cref="TempConflictCards"/> 張。
/// 左側詳情打開時排在詳情右邊；疊加視窗打開時被遮罩蓋住（同通知）。只改介面。
/// </summary>
public partial class ObserverRoot
{
    /// <summary>【TEMP】最多幾張卡片、卡片寬度。</summary>
    private const int TempConflictCards = 6;
    private const float TempConflictWidth = 232f;

    private VBoxContainer? _conflicts;
    private string? _conflictSignature;

    private void BuildConflictCards()
    {
        _conflicts = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _conflicts.AddThemeConstantOverride("separation", 3);
        _hud.AddChild(_conflicts);
        if (_modalBackdrop is not null)
            _hud.MoveChild(_conflicts, _modalBackdrop.GetIndex());
    }

    /// <summary>由 <see cref="ApplyHudLayout"/> 呼叫：頂部列下面、靠左（詳情打開時在詳情右邊）。</summary>
    private void PlaceConflictCards(HudFrame frame)
    {
        if (_conflicts is null)
            return;
        var left = _detailOpen ? frame.Detail.Right + 8 : 8;
        _conflicts.Position = new Vector2(left, frame.TopBar.Bottom + 8);
        _conflicts.Size = new Vector2(TempConflictWidth, 10);
    }

    /// <summary>
    /// 第 08-84 章（截圖：卡片疊到聚落詳情上）：每幀依詳情面板的實際寬度排——面板會被內容撐寬，版面算的寬度不準。
    /// </summary>
    private void FollowDetailPanel()
    {
        if (_conflicts is null)
            return;
        var left = _detailOpen && _detailPanel.Visible ? _detailPanel.Position.X + _detailPanel.Size.X + 8f : 8f;
        if (!Mathf.IsEqualApprox(_conflicts.Position.X, left))
            _conflicts.Position = new Vector2(left, _conflicts.Position.Y);
    }

    private sealed record ConflictCard(string Icon, string Title, Color Left, Color Right, float? Share, string Status, Action Open);

    /// <summary>由 <see cref="Refresh"/> 呼叫：依目前的戰線與地下城重排卡片。</summary>
    private void RefreshConflictCards()
    {
        if (_conflicts is null)
            return;
        var cards = ConflictCards();
        // 播放時每天都會刷新：內容沒變就不重建。
        var signature = string.Join("|", cards.Select(c => $"{c.Title}/{c.Status}/{c.Share:0.00}"));
        if (signature == _conflictSignature)
            return;
        _conflictSignature = signature;
        foreach (var child in _conflicts.GetChildren())
            child.QueueFree();
        foreach (var card in cards.Take(TempConflictCards))
            _conflicts.AddChild(ConflictCardControl(card));
        if (cards.Count > TempConflictCards)
            _conflicts.AddChild(ConflictMore(cards.Count - TempConflictCards));
    }

    private List<ConflictCard> ConflictCards()
    {
        var cards = new List<ConflictCard>();
        string Name(int id) => _world.Sites.Settlements.FirstOrDefault(s => s.Id == id)?.Name ?? $"#{id}";
        void Focus(int column, int row)
        {
            if (_world.Map.Contains(column, row))
                _hexMap.FocusCell(_world.Map.GetCell(column, row));
        }
        // 第 08-98 章：征服時代——霸主離一統還差多少（點一下移到霸主的都城）；帝國成立後寫帝國的國土。
        if ((_world.EmpireHead ?? _world.Hegemon()) is { } lord && _world.Sites.Settlements.FirstOrDefault(s => s.Id == lord) is { } seatSite)
        {
            var lands = _world.RealmLands();
            var share = DemoUnification.SharePercent(lands, lord);
            var empire = _world.EmpireHead == lord;
            var years = Math.Max(0, (DemoUnification.Deadline(_world.Ages()[^1]) - _world.CommittedWeeks) / 52);
            // 第 08-107 章：帝國的卡片改看國運（金條＝國運，鼎盛、穩固、動搖、衰微）。
            var fortune = _world.EmpireFortune;
            cards.Add(new ConflictCard("ic_stat_23", empire ? $"{seatSite.Name}帝國" : $"霸主{seatSite.Name}", new Color(0.62f, 0.46f, 0.18f), new Color(0.40f, 0.36f, 0.32f),
                Math.Clamp((empire ? fortune : share) / 100f, 0f, 1f),
                empire ? $"國運 {fortune}（{DemoUnification.FortuneTier(fortune)}）・國土 {share}%" : $"國土 {share}%／一統要 {DemoUnification.TempTargetPercent}%・還有 {years} 年", () =>
                {
                    Focus(seatSite.Column, seatSite.Row);
                    ShowDetailAt(seatSite.Column, seatSite.Row);
                }));
        }
        // 第 08-96 章：魔王國排在所有卡片最前面（點一下移到魔王的巢穴）。
        if (_hexMap.DemonRealm is { } demon && _hexMap.MonsterNests.FirstOrDefault(n => n.CellId == demon.ThroneCellId) is { } throne)
        {
            var members = demon.Members.ToHashSet();
            var army = _hexMap.MonsterNests.Where(n => members.Contains(n.CellId)).Sum(n => n.Monsters);
            var seat = throne.Dungeon.Cell;
            cards.Add(new ConflictCard("ic_stat_33", demon.Name, new Color(0.55f, 0.05f, 0.09f), new Color(0.35f, 0.58f, 0.92f), null,
                $"巢穴 {demon.Members.Count}・魔物 {army}・佔領 {demon.Occupied.Count}", () =>
                {
                    Focus(seat.Column, seat.Row);
                    ShowDetailAt(seat.Column, seat.Row);
                }));
        }
        foreach (var front in _hexMap.WarFronts)
        {
            var key = front.Key;
            var target = front.Target;
            var share = front.Score is { } score ? 0.5f + score / 200f
                : front.AttackerLosses + front.DefenderLosses > 0 ? front.DefenderLosses / (float)(front.AttackerLosses + front.DefenderLosses) : 0.5f;
            var status = front.Score is { } s ? $"{(s > 0 ? "+" : "")}{s}｜{DemoHexMap.Stage(front)}" : $"第 {front.Weeks} 週｜死 {front.AttackerLosses} 對 {front.DefenderLosses}";
            var title = front.Status is null ? front.Label : $"{Name(front.AttackerRealm)} ⚔ {Name(front.DefenderRealm)}";
            cards.Add(new ConflictCard("b11_sym_battle", title, _hexMap.FrontColor(front, true), _hexMap.FrontColor(front, false),
                Mathf.Clamp(share, 0f, 1f), status, () =>
                {
                    Focus(target.Column, target.Row);
                    ShowWarDetail(key);
                }));
        }
        var week = _world.CommittedWeeks;
        foreach (var nest in _hexMap.MonsterNests)
        {
            var lair = nest.Dungeon.Cell;
            if (nest.Expedition is { } trip)
            {
                var left = trip.ArriveWeek - week;
                cards.Add(new ConflictCard("ic_stat_33", $"{Name(trip.SettlementId)}遠征{nest.Dungeon.Name}", new Color(0.35f, 0.58f, 0.92f),
                    new Color(0.55f, 0.10f, 0.12f), null, left > 0 ? $"行軍・還要 {left} 週" : $"攻打中・怪物 {nest.Monsters} 隻", () =>
                    {
                        Focus(lair.Column, lair.Row);
                        ShowDetailAt(lair.Column, lair.Row);
                    }));
            }
            if (nest.Swarm is { } swarm && _world.Sites.Settlements.FirstOrDefault(s => s.Id == swarm.SettlementId) is { } prey)
            {
                var left = swarm.ArriveWeek - week;
                cards.Add(new ConflictCard("ic_stat_31", $"獸潮撲向{prey.Name}", new Color(0.55f, 0.10f, 0.12f), new Color(0.35f, 0.58f, 0.92f), null,
                    left > 0 ? $"還要 {left} 週到・{nest.Monsters} 隻" : "正在攻城", () =>
                    {
                        Focus(prey.Column, prey.Row);
                        ShowDetailAt(prey.Column, prey.Row);
                    }));
            }
        }
        return cards;
    }

    private Control ConflictCardControl(ConflictCard card)
    {
        var panel = new PanelContainer { CustomMinimumSize = new Vector2(TempConflictWidth, 0), MouseFilter = MouseFilterEnum.Stop,
            TooltipText = "點一下：地圖移過去並看戰況", MouseDefaultCursorShape = CursorShape.PointingHand };
        panel.AddThemeStyleboxOverride("panel", ArtAssets.Track(new StyleBoxFlat
        {
            BgColor = new Color(0.10f, 0.08f, 0.06f, 0.88f), BorderColor = new Color(0.62f, 0.50f, 0.30f),
            BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
            CornerRadiusTopLeft = 3, CornerRadiusTopRight = 3, CornerRadiusBottomLeft = 3, CornerRadiusBottomRight = 3,
            ContentMarginLeft = 6, ContentMarginRight = 6, ContentMarginTop = 3, ContentMarginBottom = 4
        }));
        panel.GuiInput += e =>
        {
            if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left })
                card.Open();
        };
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", 6);
        panel.AddChild(row);
        if (PixelParts.Texture(card.Icon) is { } icon)
            row.AddChild(new TextureRect
            {
                Texture = icon, CustomMinimumSize = new Vector2(26, 26), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = MouseFilterEnum.Ignore,
                SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
            });
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", 2);
        row.AddChild(column);
        column.AddChild(ConflictText(card.Title, 13, new Color(0.98f, 0.88f, 0.60f)));
        if (card.Share is { } share)
        {
            var bar = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(0, 5) };
            bar.AddThemeConstantOverride("separation", 0);
            bar.AddChild(new ColorRect { Color = card.Left, MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsStretchRatio = Math.Max(0.02f, share), CustomMinimumSize = new Vector2(0, 5) });
            bar.AddChild(new ColorRect { Color = card.Right, MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsStretchRatio = Math.Max(0.02f, 1f - share), CustomMinimumSize = new Vector2(0, 5) });
            column.AddChild(bar);
        }
        column.AddChild(ConflictText(card.Status, 12, new Color(0.90f, 0.86f, 0.78f)));
        return panel;
    }

    private static Label ConflictText(string text, int size, Color color)
    {
        var label = new Label { Text = text, MouseFilter = MouseFilterEnum.Ignore, ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        return label;
    }

    private Control ConflictMore(int more)
    {
        var button = new Button { Text = $"還有 {more.ToString(CultureInfo.InvariantCulture)} 場…（戰爭視窗）", Flat = false };
        button.Pressed += OpenWar;
        return button;
    }
}
