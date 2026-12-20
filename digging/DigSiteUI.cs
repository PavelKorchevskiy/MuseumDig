using Godot;
using System;

public partial class DigSiteUI : CanvasLayer
{
    private Label _coinsLabel;
    private Label _locationLabel;
    private HBoxContainer _mainHBox; // Верхняя строка (локация + монеты)
    private Control _spacer;
    private VBoxContainer _topColumn;  // Верхняя панель и под ней — плашка находок
    private PanelContainer _topPanel;
    private PanelContainer _lootPanel;
    private ScrollContainer _lootScroll;
    private LootSummaryBar _lootBar;
    private int _lastCoins = -1;

    public override void _Ready()
    {
        this.Layer = 50;
        CreateTopBar();
        CreateReturnButton();
    }

    public override void _Process(double delta)
    {
        if (Wallet.Instance != null && _coinsLabel != null)
        {
            int currentCoins = Wallet.Instance.GetCoins();

            // Обновляем текст ТОЛЬКО при изменении
            if (currentCoins != _lastCoins)
            {
                _lastCoins = currentCoins;
                _coinsLabel.Text = $"{currentCoins} 🪙";
            }
        }

        // Плашка находок видна, только когда что-то уже найдено
        if (_lootPanel != null && _lootBar != null)
        {
            bool hasLoot = _lootBar.HasItems;
            if (_lootPanel.Visible != hasLoot) _lootPanel.Visible = hasLoot;
        }
    }

    private void CreateTopBar()
    {
        // Колонка у верхнего края: сама панель, под ней плашка находок
        _topColumn = new VBoxContainer();
        _topColumn.AnchorLeft = 0;
        _topColumn.AnchorRight = 1;
        _topColumn.AnchorTop = 0;
        _topColumn.OffsetBottom = 0;
        _topColumn.AddThemeConstantOverride("separation", 0);
        _topColumn.MouseFilter = Control.MouseFilterEnum.Ignore;
        AddChild(_topColumn);

        var topPanel = new PanelContainer();
        _topPanel = topPanel;

        var style = MobileUI.MakeStyle(MobileUI.PanelColor);
        style.CornerRadiusTopLeft = 0;
        style.CornerRadiusTopRight = 0;
        style.CornerRadiusBottomLeft = 0;
        style.CornerRadiusBottomRight = 0;
        style.ContentMarginLeft = 16;
        style.ContentMarginRight = 16;
        style.ContentMarginTop = 10;
        style.ContentMarginBottom = 10;
        topPanel.AddThemeStyleboxOverride("panel", style);
        _topColumn.AddChild(topPanel);

        var rows = new VBoxContainer();
        rows.AddThemeConstantOverride("separation", 8);
        topPanel.AddChild(rows);

        // === Строка 1: локация + монеты ===
        _mainHBox = new HBoxContainer();
        _mainHBox.AddThemeConstantOverride("separation", 10);
        rows.AddChild(_mainHBox);

        var location = LocationSystem.Instance.GetActiveLocation();
        _locationLabel = MobileUI.CreateLabel(
            location != null ? $"📍 {location.DisplayName}" : LocalizationManager.Tr("ui.digging.title"),
            MobileUI.BodyFontSize, MobileUI.TitleColor);
        _mainHBox.AddChild(_locationLabel);

        // Распорка между локацией и монетами
        _spacer = new Control();
        _spacer.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _mainHBox.AddChild(_spacer);

        _coinsLabel = MobileUI.CreateLabel("0 🪙", MobileUI.BodyFontSize, Colors.Gold);
        _mainHBox.AddChild(_coinsLabel);
    }

    // ===== КНОПКА ВОЗВРАТА В МУЗЕЙ =====
    // Отдельная квадратная кнопка со стрелкой в правом нижнем углу, над
    // панелью инструментов (DiggingUI, слой ниже) — под большой палец.

    private const float ReturnButtonSize = 76f;
    private const float ReturnButtonMargin = 14f;
    private const float ToolsPanelHeight = 114f; // см. bottomContainer в DigSite._Ready
    private const string ReturnIconPath = "res://assets/ui/icons/return.png";

    private void CreateReturnButton()
    {
        var button = new Button();
        button.FocusMode = Control.FocusModeEnum.None;
        button.TooltipText = LocalizationManager.Tr("ui.digging.return_to_museum");

        button.AnchorLeft = 1;
        button.AnchorRight = 1;
        button.AnchorTop = 1;
        button.AnchorBottom = 1;
        button.OffsetRight = -ReturnButtonMargin;
        button.OffsetLeft = -ReturnButtonMargin - ReturnButtonSize;
        button.OffsetBottom = -ToolsPanelHeight - ReturnButtonMargin;
        button.OffsetTop = -ToolsPanelHeight - ReturnButtonMargin - ReturnButtonSize;
        button.PivotOffset = new Vector2(ReturnButtonSize / 2f, ReturnButtonSize / 2f);

        var normal = MobileUI.MakeStyle(MobileUI.PrimaryColor, 20, 2, MobileUI.PrimaryColor.Lightened(0.35f));
        var pressed = MobileUI.MakeStyle(MobileUI.PrimaryColor.Lightened(0.2f), 20, 2, MobileUI.PrimaryColor.Lightened(0.5f));
        button.AddThemeStyleboxOverride("normal", normal);
        button.AddThemeStyleboxOverride("hover", normal);
        button.AddThemeStyleboxOverride("pressed", pressed);
        button.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());

        // Иконка: своя картинка, если она есть в проекте, иначе стрелка рисуется кодом
        Control icon;
        if (ResourceLoader.Exists(ReturnIconPath))
        {
            icon = new TextureRect
            {
                Texture = GD.Load<Texture2D>(ReturnIconPath),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered
            };
        }
        else
        {
            icon = new ReturnArrowIcon();
        }
        icon.MouseFilter = Control.MouseFilterEnum.Ignore;
        icon.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        icon.OffsetLeft = 14;
        icon.OffsetTop = 14;
        icon.OffsetRight = -14;
        icon.OffsetBottom = -14;
        button.AddChild(icon);

        button.Pressed += OnReturnPressed;
        TutorialTargets.Register("dig.return", button);
        MobileUI.AttachPressAnimation(button);
        AddChild(button);
    }

    private const float LootStripHeight = 64f;

    /// <summary>
    /// Отдельная плашка находок сразу под верхней панелью. Если находок больше,
    /// чем влезает по ширине, её можно прокручивать пальцем по горизонтали.
    /// </summary>
    public void AddLootSummaryBar(LootSummaryBar lootBar)
    {
        if (_topColumn == null) return;
        _lootBar = lootBar;

        _lootPanel = new PanelContainer();
        _lootPanel.Visible = false;
        _lootPanel.MouseFilter = Control.MouseFilterEnum.Stop; // тапы не уходят в поле раскопок
        var style = MobileUI.MakeStyle(new Color(MobileUI.PanelColor.R * 0.8f, MobileUI.PanelColor.G * 0.8f,
            MobileUI.PanelColor.B * 0.8f, Mathf.Min(1f, MobileUI.PanelColor.A)));
        style.CornerRadiusTopLeft = 0;
        style.CornerRadiusTopRight = 0;
        style.ContentMarginLeft = 8;
        style.ContentMarginRight = 8;
        style.ContentMarginTop = 2;
        style.ContentMarginBottom = 2;
        _lootPanel.AddThemeStyleboxOverride("panel", style);
        _topColumn.AddChild(_lootPanel);

        _lootScroll = new ScrollContainer();
        _lootScroll.CustomMinimumSize = new Vector2(0, LootStripHeight);
        _lootScroll.HorizontalScrollMode = ScrollContainer.ScrollMode.ShowNever; // крутится, но без полосы
        _lootScroll.VerticalScrollMode = ScrollContainer.ScrollMode.Disabled;
        _lootScroll.MouseFilter = Control.MouseFilterEnum.Pass;
        _lootPanel.AddChild(_lootScroll);

        // Растянута на ширину прокрутки: пока находок мало, они по центру
        lootBar.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        lootBar.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        lootBar.MouseFilter = Control.MouseFilterEnum.Pass;
        _lootScroll.AddChild(lootBar);
    }

    /// <summary>
    /// Куда на экране лететь собранной находке. Ячейка за краем прокрутки —
    /// прокручиваем к ней; плашка ещё скрыта (первая находка) — летим туда,
    /// где она появится.
    /// </summary>
    public Vector2 GetLootFlyTarget(string resourceId)
    {
        float width = GetViewport().GetVisibleRect().Size.X;
        float stripTop = _topPanel != null ? _topPanel.Size.Y : 0f;
        var fallback = new Vector2(width / 2f, stripTop + LootStripHeight / 2f + 2f);

        if (_lootBar == null || _lootPanel == null || !_lootPanel.Visible) return fallback;

        var slot = _lootBar.GetSlot(resourceId);
        if (slot != null)
        {
            _lootScroll.EnsureControlVisible(slot);
        }
        else
        {
            // Новая ячейка встанет в конец — прокручиваем до конца
            _lootScroll.ScrollHorizontal = (int)Mathf.Max(0f, _lootBar.Size.X);
        }

        // Позиции после прокрутки обновятся только к следующему кадру, поэтому
        // точку на всякий случай зажимаем в видимую часть плашки
        Vector2 target = _lootBar.GetSlotScreenCenter(resourceId);
        Rect2 visible = _lootScroll.GetGlobalRect();
        target.X = Mathf.Clamp(target.X, visible.Position.X + 26f, visible.End.X - 26f);
        target.Y = visible.Position.Y + visible.Size.Y / 2f;
        return target;
    }

    /// <summary>
    /// Анимация сбора: картинка находки подпрыгивает на месте и летит в
    /// плашку находок, уменьшаясь до размера ячейки. Рисуется на этом же
    /// CanvasLayer, поэтому координаты — экранные, камера на неё не влияет.
    /// </summary>
    /// <param name="slow">Последняя находка поля: дольше висит в воздухе, сильнее
    /// увеличивается, светится и медленно летит — момент завершения раскопок.</param>
    public void FlyToLootBar(Texture2D texture, Vector2 from, float startSize, Vector2 to, Action onArrive,
        bool slow = false)
    {
        if (slow)
        {
            FlyToLootBarSlow(texture, from, startSize, to, onArrive);
            return;
        }

        const float endSize = 44f;
        startSize = Mathf.Clamp(startSize, 40f, 110f);

        var icon = new TextureRect
        {
            Texture = texture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = new Vector2(startSize, startSize),
            PivotOffset = new Vector2(startSize, startSize) / 2f,
            ZIndex = 100
        };
        icon.Position = from - icon.Size / 2f;
        AddChild(icon);

        float endScale = endSize / startSize;
        Vector2 endPosition = to - icon.Size / 2f;

        var tween = icon.CreateTween();

        // 1. Подпрыгнуть и чуть увеличиться — "взяли в руку"
        tween.TweenProperty(icon, "scale", new Vector2(1.3f, 1.3f), 0.12f)
             .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        tween.Parallel().TweenProperty(icon, "position", icon.Position + new Vector2(0, -18f), 0.12f);

        // 2. Полёт в плашку
        tween.TweenProperty(icon, "position", endPosition, 0.45f)
             .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);
        tween.Parallel().TweenProperty(icon, "scale", new Vector2(endScale, endScale), 0.45f)
             .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.In);

        tween.TweenCallback(Callable.From(() =>
        {
            icon.QueueFree();
            onArrive?.Invoke();
        }));
    }

    private void FlyToLootBarSlow(Texture2D texture, Vector2 from, float startSize, Vector2 to, Action onArrive)
    {
        const float endSize = 44f;
        startSize = Mathf.Clamp(startSize, 48f, 110f);

        // Мягкий золотой ореол за находкой: круглое пятно с размытым краем
        var halo = new TextureRect
        {
            Texture = GetHaloTexture(),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = new Vector2(startSize, startSize) * 2.2f,
            Modulate = new Color(1f, 1f, 1f, 0f),
            Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add },
            ZIndex = 99
        };
        halo.PivotOffset = halo.Size / 2f;
        halo.Position = from - halo.Size / 2f;
        AddChild(halo);

        var icon = new TextureRect
        {
            Texture = texture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Size = new Vector2(startSize, startSize),
            PivotOffset = new Vector2(startSize, startSize) / 2f,
            ZIndex = 100
        };
        icon.Position = from - icon.Size / 2f;
        AddChild(icon);

        float endScale = endSize / startSize;
        Vector2 liftPosition = icon.Position + new Vector2(0, -60f);
        Vector2 endPosition = to - icon.Size / 2f;

        var tween = icon.CreateTween();

        // 1. Медленно поднимается и растёт, ореол разгорается
        tween.TweenProperty(icon, "position", liftPosition, 0.55f)
             .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        tween.Parallel().TweenProperty(icon, "scale", new Vector2(1.9f, 1.9f), 0.55f)
             .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        tween.Parallel().TweenProperty(halo, "position", liftPosition + icon.Size / 2f - halo.Size / 2f, 0.55f)
             .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        tween.Parallel().TweenProperty(halo, "modulate:a", 0.9f, 0.55f);
        tween.Parallel().TweenProperty(halo, "scale", new Vector2(1.5f, 1.5f), 0.55f);

        // 2. Зависает и покачивается, ореол «дышит»
        tween.TweenProperty(icon, "rotation", 0.12f, 0.2f).SetTrans(Tween.TransitionType.Sine);
        tween.Parallel().TweenProperty(halo, "scale", new Vector2(1.7f, 1.7f), 0.3f).SetTrans(Tween.TransitionType.Sine);
        tween.TweenProperty(icon, "rotation", -0.12f, 0.2f).SetTrans(Tween.TransitionType.Sine);
        tween.Parallel().TweenProperty(halo, "scale", new Vector2(1.5f, 1.5f), 0.3f).SetTrans(Tween.TransitionType.Sine);
        tween.TweenProperty(icon, "rotation", 0f, 0.2f).SetTrans(Tween.TransitionType.Sine);

        // 3. Медленный полёт в плашку
        tween.TweenProperty(icon, "position", endPosition, 1.0f)
             .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);
        tween.Parallel().TweenProperty(icon, "scale", new Vector2(endScale, endScale), 1.0f)
             .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.In);
        tween.Parallel().TweenProperty(halo, "modulate:a", 0f, 0.4f);

        tween.TweenCallback(Callable.From(() =>
        {
            icon.QueueFree();
            halo.QueueFree();
            onArrive?.Invoke();
        }));
    }

    private static Texture2D _haloTexture;

    /// <summary>Круглое золотое свечение, плавно гаснущее к краю (один раз на игру).</summary>
    private static Texture2D GetHaloTexture()
    {
        if (_haloTexture != null) return _haloTexture;
        var gradient = new Gradient
        {
            Offsets = new float[] { 0f, 0.3f, 0.65f, 1f },
            Colors = new Color[]
            {
                new Color(1.0f, 0.95f, 0.70f, 0.85f),
                new Color(1.0f, 0.82f, 0.30f, 0.55f),
                new Color(1.0f, 0.72f, 0.15f, 0.18f),
                new Color(1.0f, 0.70f, 0.10f, 0.0f),
            }
        };
        _haloTexture = new GradientTexture2D
        {
            Gradient = gradient,
            Width = 128,
            Height = 128,
            Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new Vector2(0.5f, 0.5f),
            FillTo = new Vector2(1.0f, 0.5f),
        };
        return _haloTexture;
    }

    private void OnReturnPressed()
    {
        GetTree().ChangeSceneToFile("res://Museum.tscn");
    }
}

/// <summary>
/// Стрелка "назад" (разворот влево), нарисованная линиями — запасной вариант
/// на случай, если в проекте нет картинки res://assets/ui/icons/return.png.
/// </summary>
public partial class ReturnArrowIcon : Control
{
    public override void _Draw()
    {
        float s = Mathf.Min(Size.X, Size.Y);
        Vector2 origin = (Size - new Vector2(s, s)) / 2f;
        Vector2 P(float x, float y) => origin + new Vector2(x * s, y * s);

        Color color = Colors.White;
        float width = Mathf.Max(4f, s * 0.11f);

        // Верхняя линия (со стрелкой слева) -> дуга справа -> нижняя линия
        Vector2 arcCenter = P(0.62f, 0.52f);
        float radius = s * 0.22f;

        DrawLine(P(0.16f, 0.30f), P(0.62f, 0.30f), color, width, true);
        DrawArc(arcCenter, radius, -Mathf.Pi / 2f, Mathf.Pi / 2f, 24, color, width, true);
        DrawLine(P(0.62f, 0.74f), P(0.34f, 0.74f), color, width, true);

        // Скругляем стыки и концы линий
        DrawCircle(P(0.62f, 0.30f), width / 2f, color);
        DrawCircle(P(0.62f, 0.74f), width / 2f, color);
        DrawCircle(P(0.34f, 0.74f), width / 2f, color);

        // Наконечник
        DrawColoredPolygon(new[]
        {
            P(0.02f, 0.30f),
            P(0.26f, 0.10f),
            P(0.26f, 0.50f)
        }, color);
    }
}
