using Godot;
using System.Collections.Generic;

/// <summary>
/// Итоги раскопок: открывается, когда всё поле раскопано и все находки
/// собраны. Сверху кости, ниже остальные находки; впервые полученные
/// помечены NEW. Кнопка "В музей" ведёт сразу на вкладку билетов.
///
/// Окно занимает нижнюю половину экрана: сверху камера показывает лагерь,
/// где идёт праздник (см. DigCamp, DigSite.FocusCameraOnCamp).
/// </summary>
public partial class DigCompleteUI : CanvasLayer
{
    public class Entry
    {
        public string ResourceId;
        public int Amount;
        public bool IsBone;
        public bool IsNew;
    }

    private const float WindowTopAnchor = 0.5f; // сверху — лагерь с праздником
    private const int Columns = 4;
    private const float CellWidth = 100f;
    private const float CellHeight = 118f;
    private const float IconSize = 72f;

    private static readonly Color NewBadgeColor = new Color(0.90f, 0.22f, 0.22f);
    private static readonly Color NewCellBorder = new Color(1f, 0.82f, 0.3f);
    private static readonly Color ToMuseumColor = new Color(0.25f, 0.62f, 0.30f);

    private ColorRect _dim;
    private PanelContainer _panel;
    private readonly List<Control> _cells = new();
    private readonly List<Control> _badges = new();
    private bool _leaving;

    public override void _Ready()
    {
        Layer = 60; // над верхней панелью (50) и инструментами (10), под обучением
    }

    public void Open(List<Entry> entries)
    {
        BuildUI(entries);
        PlayAppear();
    }

    // ===== ПОСТРОЕНИЕ =====

    private void BuildUI(List<Entry> entries)
    {
        _dim = new ColorRect { Color = new Color(0, 0, 0, 0) };
        _dim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _dim.MouseFilter = Control.MouseFilterEnum.Stop; // поле под окном не трогается
        AddChild(_dim);

        _panel = new PanelContainer();
        _panel.AnchorLeft = 0.05f;
        _panel.AnchorRight = 0.95f;
        _panel.AnchorTop = WindowTopAnchor;
        _panel.AnchorBottom = 0.97f;
        _panel.MouseFilter = Control.MouseFilterEnum.Stop;
        var style = MobileUI.MakeStyle(MobileUI.PanelColor, 20, 3, MobileUI.TitleColor.Darkened(0.25f));
        style.ContentMarginLeft = MobileUI.PanelPadding;
        style.ContentMarginRight = MobileUI.PanelPadding;
        style.ContentMarginTop = MobileUI.PanelPadding;
        style.ContentMarginBottom = MobileUI.PanelPadding;
        _panel.AddThemeStyleboxOverride("panel", style);
        AddChild(_panel);

        var content = new VBoxContainer();
        content.AddThemeConstantOverride("separation", 14);
        _panel.AddChild(content);

        // --- Заголовок ---
        var title = MobileUI.CreateLabel(LocalizationManager.Tr("ui.dig_complete.title"),
            MobileUI.TitleFontSize + 6, MobileUI.TitleColor, center: true, wrap: true);
        content.AddChild(title);

        var location = LocationSystem.Instance.GetActiveLocation();
        if (location != null)
        {
            content.AddChild(MobileUI.CreateLabel($"📍 {location.DisplayName}",
                MobileUI.SmallFontSize, MobileUI.MutedColor, center: true));
        }

        // --- Находки ---
        var scroll = MobileUI.CreateScroll(out var list);
        list.AddThemeConstantOverride("separation", 12);
        content.AddChild(scroll);

        var bones = entries.FindAll(e => e.IsBone);
        var others = entries.FindAll(e => !e.IsBone);

        if (entries.Count == 0)
        {
            var empty = MobileUI.CreateLabel(LocalizationManager.Tr("ui.dig_complete.nothing"),
                MobileUI.BodyFontSize, MobileUI.MutedColor, center: true, wrap: true);
            empty.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
            empty.VerticalAlignment = VerticalAlignment.Center;
            list.AddChild(empty);
        }
        if (bones.Count > 0) AddSection(list, "ui.dig_complete.bones", bones);
        if (others.Count > 0) AddSection(list, "ui.dig_complete.findings", others);

        // --- Кнопка ---
        var toMuseum = MobileUI.CreateButton(LocalizationManager.Tr("ui.dig_complete.to_museum"), ToMuseumColor);
        toMuseum.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        toMuseum.Pressed += OnToMuseumPressed;
        content.AddChild(toMuseum);
    }

    private void AddSection(VBoxContainer list, string titleKey, List<Entry> items)
    {
        list.AddChild(MobileUI.CreateLabel(LocalizationManager.Tr(titleKey), MobileUI.BodyFontSize, Colors.White));

        var grid = new GridContainer { Columns = Columns };
        grid.AddThemeConstantOverride("h_separation", 10);
        grid.AddThemeConstantOverride("v_separation", 10);
        grid.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        list.AddChild(grid);

        // Новые — первыми
        items.Sort((a, b) => b.IsNew.CompareTo(a.IsNew));
        foreach (var entry in items)
        {
            var cell = CreateCell(entry);
            grid.AddChild(cell);
            _cells.Add(cell);
        }
    }

    private Control CreateCell(Entry entry)
    {
        var cell = new Control
        {
            CustomMinimumSize = new Vector2(CellWidth, CellHeight),
            MouseFilter = Control.MouseFilterEnum.Pass // прокрутка списка пальцем
        };

        var bg = new Panel { MouseFilter = Control.MouseFilterEnum.Ignore };
        bg.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        bg.AddThemeStyleboxOverride("panel", entry.IsNew
            ? MobileUI.MakeStyle(MobileUI.RowColor, 14, 2, NewCellBorder)
            : MobileUI.MakeStyle(MobileUI.RowColor, 14, 1, MobileUI.RowBorderColor));
        cell.AddChild(bg);

        var icon = new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Position = new Vector2((CellWidth - IconSize) / 2f, 10f),
            Size = new Vector2(IconSize, IconSize)
        };
        string path = LootSummaryBar.GetIconPath(entry.ResourceId);
        icon.Texture = ResourceLoader.Exists(path) ? GD.Load<Texture2D>(path) : GD.Load<Texture2D>("res://icon.svg");
        cell.AddChild(icon);

        var amount = MobileUI.CreateLabel($"x{entry.Amount}", MobileUI.SmallFontSize, new Color(1f, 0.9f, 0.5f), center: true);
        amount.MouseFilter = Control.MouseFilterEnum.Ignore;
        amount.Position = new Vector2(0, IconSize + 12f);
        amount.Size = new Vector2(CellWidth, 26f);
        cell.AddChild(amount);

        if (entry.IsNew)
        {
            var badge = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
            var badgeStyle = MobileUI.MakeStyle(NewBadgeColor, 8, 2, Colors.White);
            badgeStyle.ContentMarginLeft = 6;
            badgeStyle.ContentMarginRight = 6;
            badgeStyle.ContentMarginTop = 0;
            badgeStyle.ContentMarginBottom = 0;
            badge.AddThemeStyleboxOverride("panel", badgeStyle);
            var badgeLabel = MobileUI.CreateLabel(LocalizationManager.Tr("ui.badge.new"), 14, Colors.White);
            badgeLabel.MouseFilter = Control.MouseFilterEnum.Ignore;
            badge.AddChild(badgeLabel);
            badge.Position = new Vector2(CellWidth - 50f, -8f);
            badge.Rotation = 0.12f;
            cell.AddChild(badge);
            _badges.Add(badge);
        }

        return cell;
    }

    // ===== АНИМАЦИЯ =====

    private void PlayAppear()
    {
        var dimTween = _dim.CreateTween();
        // Верх экрана не затемняем — там праздник в лагере; затемнение только
        // перехватывает касания, чтобы поле под окном не трогалось
        dimTween.TweenProperty(_dim, "color:a", 0f, 0.3f);

        // Окно выезжает снизу
        _panel.Modulate = new Color(1, 1, 1, 0);
        float shift = 120f;
        _panel.OffsetTop += shift;
        _panel.OffsetBottom += shift;
        var panelTween = _panel.CreateTween().SetParallel();
        panelTween.TweenProperty(_panel, "modulate:a", 1f, 0.25f);
        panelTween.TweenProperty(_panel, "offset_top", _panel.OffsetTop - shift, 0.4f)
                  .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        panelTween.TweenProperty(_panel, "offset_bottom", _panel.OffsetBottom - shift, 0.4f)
                  .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);

        // Ячейки появляются по одной
        for (int i = 0; i < _cells.Count; i++)
        {
            var cell = _cells[i];
            cell.Modulate = new Color(1, 1, 1, 0);
            var t = cell.CreateTween();
            t.TweenInterval(0.35f + i * 0.06f);
            t.TweenProperty(cell, "modulate:a", 1f, 0.2f);
        }

        // Плашки NEW пульсируют
        foreach (var badge in _badges)
        {
            badge.PivotOffset = new Vector2(22f, 10f);
            var t = badge.CreateTween().SetLoops();
            t.TweenProperty(badge, "scale", new Vector2(1.15f, 1.15f), 0.45f).SetTrans(Tween.TransitionType.Sine);
            t.TweenProperty(badge, "scale", Vector2.One, 0.45f).SetTrans(Tween.TransitionType.Sine);
        }
    }

    // ===== КНОПКА =====

    private void OnToMuseumPressed()
    {
        if (_leaving) return;
        _leaving = true;
        Museum.OpenTicketsOnEnter = true;
        GetTree().ChangeSceneToFile("res://Museum.tscn");
    }
}
