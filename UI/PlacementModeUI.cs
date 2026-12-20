using Godot;
using System.Collections.Generic;

/// <summary>
/// Режим размещения мебели/скелетов под палец:
///   1. Игрок тапает клетку внутри комнаты — туда переносится подсветка и призрак.
///      Выбор клетки приходит от CameraController.OnWorldTap (не от hover мыши,
///      которого на тач-экране не существует).
///   2. Крупная кнопка "Поставить" подтверждает установку в выбранной клетке.
///   3. Крупная кнопка "Отмена" закрывает режим. Если мы ПЕРЕМЕЩАЛИ существующую
///      мебель — она возвращается на прежнее место (раньше при отмене пропадала).
/// </summary>
public partial class PlacementModeUI : Node2D
{
    private ColorRect[,] _gridCells;
    private Room _currentRoom;
    private Furniture _furnitureToPlace;
    private PlacedFurniture _placedToMove = null;
    private Vector2I _hoveredLocalCell = new(-1, -1);

    private TextureRect _ghostSprite;

    private CanvasLayer _uiLayer;
    private Label _titleLabel;
    private Label _hintLabel;
    private Button _cancelBtn;
    private Button _confirmBtn;

    // ===== Для обучения =====

    public static PlacementModeUI Current { get; private set; }

    public override void _ExitTree()
    {
        if (Current == this) Current = null;
    }

    public bool IsPlacing => Visible;
    public bool HasValidSelection => Visible && _confirmBtn != null && !_confirmBtn.Disabled;

    /// <summary>
    /// Область на экране для клетки, куда обучение предлагает поставить
    /// объект: ближайшая к центру комнаты свободная клетка.
    /// </summary>
    public Rect2? GetSuggestedCellScreenRect()
    {
        if (!Visible || _currentRoom == null || _furnitureToPlace == null) return null;

        var center = new Vector2I(_currentRoom.Width / 2, _currentRoom.Height / 2);
        Vector2I? best = null;
        int bestDistance = int.MaxValue;

        for (int x = 0; x < _currentRoom.Width; x++)
        {
            for (int y = 0; y < _currentRoom.Height; y++)
            {
                var cell = new Vector2I(x, y);
                if (!_currentRoom.CanPlaceFurniture(cell, _furnitureToPlace.Size)) continue;

                int distance = Mathf.Abs(x - center.X) + Mathf.Abs(y - center.Y);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = cell;
                }
            }
        }
        if (best == null) return null;

        // Центр прямоугольника, который займёт объект
        float gx = _currentRoom.GlobalOffset.X + best.Value.X + (_furnitureToPlace.Size.X - 1) / 2f;
        float gy = _currentRoom.GlobalOffset.Y + best.Value.Y + (_furnitureToPlace.Size.Y - 1) / 2f;

        // "Окно" берём с запасом в клетку вокруг: по одной клетке 64x32 пальцем
        // попасть трудно, а любая соседняя свободная клетка тоже подходит.
        return MuseumWorldToScreenRect(this, gx, gy, _furnitureToPlace.Size.X + 2, _furnitureToPlace.Size.Y + 2, 0f);
    }

    /// <summary>
    /// Экранная область вокруг клетки музея (gx, gy — координаты сетки,
    /// могут быть дробными). extraTop — запас вверх в мировых пикселях под
    /// высокий спрайт (витрина, скелет).
    /// </summary>
    public static Rect2 MuseumWorldToScreenRect(Node context, float gx, float gy, int sizeX, int sizeY, float extraTop)
    {
        // Те же формулы, что IsoUtils.GridToIso, но для дробных координат
        float isoX = (gx - gy) * (IsoUtils.TileWidth / 2f);
        float isoY = (gx + gy) * (IsoUtils.TileHeight / 2f);

        var world = new Vector2(
            MuseumConstants.GridOffsetX + isoX + IsoUtils.TileWidth / 2f,
            MuseumConstants.GridOffsetY + isoY + IsoUtils.TileHeight / 2f);

        Transform2D canvas = context.GetViewport().GetCanvasTransform();
        Vector2 screen = canvas * world;
        float zoom = canvas.Scale.X;

        float span = (sizeX + sizeY) / 2f;
        float halfW = IsoUtils.TileWidth / 2f * span * zoom;
        float halfH = IsoUtils.TileHeight / 2f * span * zoom;

        return new Rect2(
            screen.X - halfW,
            screen.Y - halfH - extraTop * zoom,
            halfW * 2f,
            halfH * 2f + extraTop * zoom);
    }

    public override void _Ready()
    {
        Current = this;

        _uiLayer = new CanvasLayer { Layer = 50 };
        AddChild(_uiLayer);

        CreateOverlay();

        TutorialTargets.RegisterProvider("placement.cell", () =>
            Current != null && GodotObject.IsInstanceValid(Current) ? Current.GetSuggestedCellScreenRect() : null);
        if (_confirmBtn != null) TutorialTargets.Register("placement.confirm", _confirmBtn);

        SetPlacementVisible(false);
    }

    /// <summary>
    /// Скрывает/показывает весь режим размещения. Visible у самого узла
    /// (Node2D) прячет сетку клеток и призрак мебели, но НЕ прячет
    /// _uiLayer — CanvasLayer не наследует видимость от родителя в Godot,
    /// у него своё отдельное свойство Visible. Поэтому панель с кнопками
    /// "Отмена"/"Поставить" раньше оставалась на экране после закрытия
    /// режима — её нужно скрывать отдельно.
    /// </summary>
    private void SetPlacementVisible(bool value)
    {
        Visible = value;
        _uiLayer.Visible = value;
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;

        // Esc удобен при тестировании на ПК, на телефоне используется кнопка "Отмена"
        if (Input.IsActionJustPressed("ui_cancel"))
        {
            CancelPlacement();
        }
    }

    // ===== ВХОДНАЯ ТОЧКА ОТ КАМЕРЫ =====

    /// <summary>
    /// Вызывается CameraController при тапе по миру, пока этот режим открыт.
    /// Просто переносит выбранную клетку — установка подтверждается кнопкой.
    /// </summary>
    public void OnWorldTap(Vector2 worldPos)
    {
        if (!Visible || _currentRoom == null) return;

        UpdateHoveredCellFromWorld(worldPos);
        UpdatePreview();
    }

    // ===== ПОСТРОЕНИЕ ПОСТОЯННОГО UI (кнопки, подсказка) =====

    private void CreateOverlay()
    {
        // === Верхняя плашка: название объекта + подсказка ===
        var topBar = new PanelContainer();
        topBar.AnchorLeft = 0.08f;
        topBar.AnchorRight = 0.92f;
        topBar.AnchorTop = 0.04f;
        topBar.AnchorBottom = 0.04f;
        topBar.GrowVertical = Control.GrowDirection.End;
        topBar.MouseFilter = Control.MouseFilterEnum.Ignore; // не мешает тапам по миру

        var topStyle = MobileUI.MakeStyle(new Color(0f, 0f, 0f, 0.6f), 16);
        topStyle.ContentMarginLeft = 18;
        topStyle.ContentMarginRight = 18;
        topStyle.ContentMarginTop = 12;
        topStyle.ContentMarginBottom = 12;
        topBar.AddThemeStyleboxOverride("panel", topStyle);

        var topContent = new VBoxContainer();
        topContent.AddThemeConstantOverride("separation", 4);
        topBar.AddChild(topContent);

        _titleLabel = MobileUI.CreateLabel("", MobileUI.BodyFontSize + 2, Colors.White, center: true, wrap: true);
        topContent.AddChild(_titleLabel);

        _hintLabel = MobileUI.CreateLabel("", MobileUI.SmallFontSize, MobileUI.MutedColor, center: true, wrap: true);
        topContent.AddChild(_hintLabel);

        _uiLayer.AddChild(topBar);

        // === Нижняя панель с крупными кнопками ===
        var bottomBar = new PanelContainer();
        bottomBar.AnchorLeft = 0;
        bottomBar.AnchorRight = 1;
        bottomBar.AnchorTop = 1;
        bottomBar.AnchorBottom = 1;
        bottomBar.OffsetTop = -170;
        bottomBar.OffsetBottom = -20; // отступ от самого низа (жестовая полоса на телефоне)
        bottomBar.MouseFilter = Control.MouseFilterEnum.Stop;

        var bottomStyle = MobileUI.MakeStyle(MobileUI.PanelColor, 20);
        bottomStyle.ContentMarginLeft = 20;
        bottomStyle.ContentMarginRight = 20;
        bottomStyle.ContentMarginTop = 16;
        bottomStyle.ContentMarginBottom = 16;
        bottomBar.AddThemeStyleboxOverride("panel", bottomStyle);

        var buttonsRow = new HBoxContainer();
        buttonsRow.Alignment = BoxContainer.AlignmentMode.Center;
        buttonsRow.AddThemeConstantOverride("separation", 16);
        bottomBar.AddChild(buttonsRow);

        _cancelBtn = MobileUI.CreateButton(LocalizationManager.Tr("ui.placement.cancel"),
            MobileUI.NeutralColor, MobileUI.ButtonHeight, 220f);
        _cancelBtn.Pressed += CancelPlacement;
        buttonsRow.AddChild(_cancelBtn);

        _confirmBtn = MobileUI.CreateButton(LocalizationManager.Tr("ui.placement.confirm"),
            MobileUI.PrimaryColor, MobileUI.ButtonHeight, 220f);
        _confirmBtn.Disabled = true;
        _confirmBtn.Pressed += ConfirmPlacement;
        buttonsRow.AddChild(_confirmBtn);

        _uiLayer.AddChild(bottomBar);
    }

    private void SetInfo(string title, string hint)
    {
        _titleLabel.Text = title;
        _hintLabel.Text = hint;
    }

    /// <summary>
    /// Нижняя навигационная панель музея (квесты/прогресс/раскопки/магазин/инвентарь)
    /// лежит выше этого UI (CanvasLayer 100 против наших 50) и перекрывает
    /// "Отмена"/"Поставить" внизу экрана — клики по ним не доходят. Прячем её
    /// на время размещения и возвращаем при закрытии режима.
    /// </summary>
    private void SetMuseumBottomBarVisible(bool visible)
    {
        (GetTree().CurrentScene as Museum)?.SetBottomBarVisible(visible);
    }

    // ===== ЗАПУСК РЕЖИМА =====

    public void StartPlacement(Room room, Furniture furniture)
    {
        _currentRoom = room;
        _furnitureToPlace = furniture;

        ClearGrid();
        CreateGrid();

        SetInfo(
            furniture.DisplayName,
            LocalizationManager.Tr("ui.placement.hint_new"));

        ResetSelection();
        SetPlacementVisible(true);
        SetMuseumBottomBarVisible(false);
        GD.Print($"[PlacementMode] Started for {furniture.DisplayName} ({furniture.Size.X}x{furniture.Size.Y})");
    }

    /// <summary>
    /// Запускает режим размещения специально для перемещения существующей мебели
    /// </summary>
    public void StartPlacementForMoving(Room room, Furniture furniture, PlacedFurniture placedToMove)
    {
        _currentRoom = room;
        _furnitureToPlace = furniture;

        // 1. Сначала сохраняем ссылку во временную переменную
        var tempSave = placedToMove;

        // 2. Очищаем старое (это обнулит _placedToMove)
        ClearGrid();

        // 3. Восстанавливаем ссылку на оригинальный объект с его TypeId и Items!
        _placedToMove = tempSave;

        CreateGrid();

        SetInfo(
            furniture.DisplayName,
            LocalizationManager.Tr("ui.placement.hint_move"));

        ResetSelection();
        SetPlacementVisible(true);
        SetMuseumBottomBarVisible(false);
        GD.Print($"[PlacementMode] 📦 Режим перемещения активирован. TypeId: {_placedToMove.FurnitureTypeId}, Экспонатов: {_placedToMove.Items.Count}");
    }

    /// <summary>
    /// Запускает режим размещения специально для собранных коллекций (скелетов) из инвентаря
    /// </summary>
    public void StartPlacementForCollection(Room room, Furniture furniture)
    {
        _currentRoom = room;
        _furnitureToPlace = furniture;
        _placedToMove = null; // Это новая установка, а не перемещение существующей мебели

        ClearGrid();
        CreateGrid();

        SetInfo(
            furniture.DisplayName,
            LocalizationManager.Tr("ui.placement.hint_collection"));

        ResetSelection();
        SetPlacementVisible(true);
        SetMuseumBottomBarVisible(false);
        GD.Print($"[PlacementMode] 🦖 Начато размещение коллекции: {furniture.DisplayName}");
    }

    private void ResetSelection()
    {
        _hoveredLocalCell = new Vector2I(-1, -1);
        _confirmBtn.Disabled = true;
        UpdateGridColors(false);
        if (_ghostSprite != null) _ghostSprite.Visible = false;
    }

    // ===== СОЗДАНИЕ СЕТКИ =====

    private void CreateGrid()
    {
        int startX = _currentRoom.GlobalOffset.X;
        int startY = _currentRoom.GlobalOffset.Y;

        GD.Print($"[PlacementMode] 🛠️ Создание сетки. GlobalOffset комнаты: ({startX}, {startY})");

        _gridCells = new ColorRect[_currentRoom.Width, _currentRoom.Height];

        for (int localX = 0; localX < _currentRoom.Width; localX++)
        {
            for (int localY = 0; localY < _currentRoom.Height; localY++)
            {
                int globalX = startX + localX;
                int globalY = startY + localY;

                var cell = new ColorRect();
                var isoPos = IsoUtils.GridToIso(globalX, globalY);

                cell.Position = new Vector2(
                    MuseumConstants.GridOffsetX + isoPos.X,
                    MuseumConstants.GridOffsetY + isoPos.Y);

                cell.Size = new Vector2(IsoUtils.TileWidth, IsoUtils.TileHeight);
                cell.Color = new Color(0.5f, 0.5f, 0.5f, 0.3f); // Серый по умолчанию
                cell.MouseFilter = Control.MouseFilterEnum.Ignore;
                cell.ZIndex = IsoUtils.GetZOrder(globalX, globalY) + 15;

                AddChild(cell);
                _gridCells[localX, localY] = cell;
            }
        }
        GD.Print($"[PlacementMode] ✅ Сетка создана. Всего клеток: {_currentRoom.Width * _currentRoom.Height}");
    }

    // ===== ВЫБОР КЛЕТКИ ПО ТАПУ =====

    private void UpdateHoveredCellFromWorld(Vector2 worldPos)
    {
        float relativeX = worldPos.X - MuseumConstants.GridOffsetX;
        float relativeY = worldPos.Y - MuseumConstants.GridOffsetY;

        Vector2I globalHoveredCell = IsoUtils.IsoToGrid(relativeX, relativeY);

        int localX = globalHoveredCell.X - _currentRoom.GlobalOffset.X;
        int localY = globalHoveredCell.Y - _currentRoom.GlobalOffset.Y;

        if (localX >= 0 && localX < _currentRoom.Width && localY >= 0 && localY < _currentRoom.Height)
        {
            _hoveredLocalCell = new Vector2I(localX, localY);
        }
        else
        {
            _hoveredLocalCell = new Vector2I(-1, -1);
        }
    }

    private void UpdatePreview()
    {
        if (_hoveredLocalCell.X < 0 || _hoveredLocalCell.Y < 0)
        {
            UpdateGridColors(false);
            if (_ghostSprite != null) _ghostSprite.Visible = false;
            _confirmBtn.Disabled = true;
            return;
        }

        bool canPlace = _currentRoom.CanPlaceFurniture(_hoveredLocalCell, _furnitureToPlace.Size);
        UpdateGridColors(canPlace);
        UpdateGhostSprite(canPlace);

        // Подтвердить можно только валидную клетку — тап рядом не ставит мебель вслепую
        _confirmBtn.Disabled = !canPlace;
    }

    private void UpdateGhostSprite(bool canPlace)
    {
        if (_ghostSprite == null)
        {
            _ghostSprite = new TextureRect();
            _ghostSprite.MouseFilter = Control.MouseFilterEnum.Ignore;
            _ghostSprite.ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize;
            _ghostSprite.StretchMode = TextureRect.StretchModeEnum.KeepAspect;
            AddChild(_ghostSprite);
        }

        string texturePath = GetFurnitureTexturePath(_furnitureToPlace);
        if (ResourceLoader.Exists(texturePath))
        {
            _ghostSprite.Texture = GD.Load<Texture2D>(texturePath);
        }
        else
        {
            GD.PrintErr($"[PlacementMode] Текстура не найдена: {texturePath}");
            _ghostSprite.Visible = false;
            return;
        }

        int globalX = _currentRoom.GlobalOffset.X + _hoveredLocalCell.X;
        int globalY = _currentRoom.GlobalOffset.Y + _hoveredLocalCell.Y;

        // Привязка к нижнему ряду footprint'а
        int anchorGridX = globalX + _furnitureToPlace.Size.X - 1;
        int anchorGridY = globalY + _furnitureToPlace.Size.Y - 1;

        var anchorIsoPos = IsoUtils.GridToIso(anchorGridX, anchorGridY);

        float centerX = MuseumConstants.GridOffsetX + anchorIsoPos.X + IsoUtils.TileWidth / 2f;
        float centerY = MuseumConstants.GridOffsetY + anchorIsoPos.Y + IsoUtils.TileHeight;

        var texture = _ghostSprite.Texture;
        float realWidth = texture.GetWidth();
        float realHeight = texture.GetHeight();
        _ghostSprite.Size = new Vector2(realWidth, realHeight);

        _ghostSprite.Position = new Vector2(
            centerX - realWidth / 2f,
            centerY - realHeight);

        _ghostSprite.Modulate = canPlace ? new Color(1, 1, 1, 0.6f) : new Color(1, 0.3f, 0.3f, 0.6f);
        UpdateGhostFossilLayer(realWidth, realHeight);

        int zAnchorX = globalX + _furnitureToPlace.Size.X / 2;
        int zAnchorY = globalY + _furnitureToPlace.Size.Y / 2;
        _ghostSprite.ZIndex = IsoUtils.GetZOrder(zAnchorX, zAnchorY) + (_furnitureToPlace.Size.X + _furnitureToPlace.Size.Y) / 2;

        _ghostSprite.Visible = true;
    }

    /// <summary>У окаменелости из осколков призрак = подставка + текущая стадия (дочерний слой).</summary>
    private void UpdateGhostFossilLayer(float width, float height)
    {
        var layer = _ghostSprite.GetNodeOrNull<TextureRect>("FossilStage");
        string path = _furnitureToPlace is FossilExhibit fossil && fossil.Definition != null
            ? fossil.Definition.StagePath(fossil.Stage)
            : null;

        if (path == null || !ResourceLoader.Exists(path))
        {
            if (layer != null) layer.Visible = false;
            return;
        }

        if (layer == null)
        {
            layer = new TextureRect
            {
                Name = "FossilStage",
                MouseFilter = Control.MouseFilterEnum.Ignore,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspect
            };
            _ghostSprite.AddChild(layer);
        }
        layer.Texture = GD.Load<Texture2D>(path);
        layer.Position = Vector2.Zero;
        layer.Size = new Vector2(width, height);
        layer.Visible = true;
    }

    private string GetFurnitureTexturePath(Furniture furniture)
    {
        if (furniture is CollectionExhibit)
        {
            return $"res://assets/museum/items/{furniture.TypeId}/full.png";
        }

        if (furniture is FossilExhibit fossil && fossil.Definition != null)
        {
            return fossil.Definition.StandPath; // стадия кладётся сверху (UpdateGhostFossilLayer)
        }

        if (furniture.TypeId == "display_case_1x1")
            return "res://assets/museum/furniture/display_case_small.png";

        if (furniture.TypeId == "display_case_2x2")
            return "res://assets/museum/furniture/display_case_large.png";

        return $"res://assets/museum/furniture/{furniture.TypeId}.png";
    }

    private void UpdateGridColors(bool isValid)
    {
        Color highlightColor = isValid ? new Color(0.2f, 1.0f, 0.2f, 0.5f) : new Color(1.0f, 0.2f, 0.2f, 0.5f);
        Color defaultColor = new Color(0.5f, 0.5f, 0.5f, 0.3f);

        for (int localX = 0; localX < _currentRoom.Width; localX++)
        {
            for (int localY = 0; localY < _currentRoom.Height; localY++)
            {
                bool isUnderFurniture = _hoveredLocalCell.X >= 0 &&
                    localX >= _hoveredLocalCell.X && localX < _hoveredLocalCell.X + _furnitureToPlace.Size.X &&
                    localY >= _hoveredLocalCell.Y && localY < _hoveredLocalCell.Y + _furnitureToPlace.Size.Y;

                if (_gridCells[localX, localY] != null)
                {
                    _gridCells[localX, localY].Color = isUnderFurniture ? highlightColor : defaultColor;
                }
            }
        }
    }

    // ===== ПОДТВЕРЖДЕНИЕ =====

    private void ConfirmPlacement()
    {
        if (_hoveredLocalCell.X < 0 || _hoveredLocalCell.Y < 0) return;
        TryPlaceFurniture();
    }

    private void TryPlaceFurniture()
    {
        bool success = false;

        // === СЦЕНАРИЙ А: Перемещение существующей мебели ===
        if (_placedToMove != null)
        {
            GD.Print($"[PlacementMode] 🔍 Проверка перемещения. В объекте сейчас {_placedToMove.Items.Count} экспонатов.");

            // Временно убираем, чтобы проверка коллизий не считала её препятствием самой для себя
            _currentRoom.RemoveFurniture(_placedToMove);

            if (_currentRoom.CanPlaceFurniture(_hoveredLocalCell, _placedToMove.Size))
            {
                _placedToMove.Position = _hoveredLocalCell;
                _currentRoom.PlaceFurniture(_placedToMove);
                GD.Print($"[PlacementMode] ✅ Витрина перемещена на ({_hoveredLocalCell.X}, {_hoveredLocalCell.Y})");
                success = true;
            }
            else
            {
                // Место занято — возвращаем на старое место
                _currentRoom.PlaceFurniture(_placedToMove);
                GD.Print($"[PlacementMode] ❌ Нельзя переместить сюда: место занято или вне границ!");
            }
        }
        // === СЦЕНАРИЙ Б: Размещение новой мебели из магазина или инвентаря ===
        else
        {
            if (MuseumSystem.Instance.PlaceFurniture(_currentRoom.Id, _furnitureToPlace, _hoveredLocalCell))
            {
                GD.Print($"[PlacementMode] ✅ Размещено: {_furnitureToPlace.DisplayName} на ({_hoveredLocalCell.X}, {_hoveredLocalCell.Y})");
                success = true;
            }
            else
            {
                GD.Print("[PlacementMode] ❌ Нельзя разместить здесь: место занято или вне границ!");
            }
        }

        if (success)
        {
            AudioManager.Instance?.Play("place");
            var museum = GetTree().CurrentScene as Museum;
            museum?.RefreshRoomView();

            // Объект уже поставлен — закрываем режим БЕЗ возврата на прежнее место
            FinishPlacement();
        }
    }

    // ===== ОТМЕНА =====

    private void CancelPlacement()
    {
        SetPlacementVisible(false);
        SetMuseumBottomBarVisible(true);

        if (_placedToMove != null)
        {
            // Раньше при отмене перемещения объект пропадал: он был снят с места
            // ДО открытия этого режима (см. DisplayCaseUI/CollectionExhibitUI.OnMovePressed),
            // а назад никто его не ставил. Возвращаем на прежние координаты.
            _currentRoom.PlaceFurniture(_placedToMove);

            var museum = GetTree().CurrentScene as Museum;
            museum?.RefreshRoomView();

            GD.Print("[PlacementMode] Перемещение отменено, объект возвращён на прежнее место");
        }

        MuseumSystem.Instance.CancelPlacementMode();
        ClearGrid();
        GD.Print("[PlacementMode] Cancelled");
    }

    /// <summary>Закрытие после УСПЕШНОЙ установки — без возврата на прежнее место.</summary>
    private void FinishPlacement()
    {
        SetPlacementVisible(false);
        SetMuseumBottomBarVisible(true);
        MuseumSystem.Instance.CancelPlacementMode();
        ClearGrid();
    }

    private void ClearGrid()
    {
        if (_gridCells != null)
        {
            int w = _gridCells.GetLength(0);
            int h = _gridCells.GetLength(1);
            for (int x = 0; x < w; x++)
            {
                for (int y = 0; y < h; y++)
                {
                    _gridCells[x, y]?.QueueFree();
                }
            }
            _gridCells = null;
        }

        _ghostSprite?.QueueFree();
        _ghostSprite = null;

        _placedToMove = null;
    }
}
