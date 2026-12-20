using Godot;
using System.Collections.Generic;
using System.Linq;

public partial class DisplayCaseUI : CanvasLayer
{
    // Верхний край панели (доля высоты экрана). Меньше число = выше панель.
    // 0.075 даст почти полноэкранную панель, как у инвентаря.
    private const float SheetTop = 0.36f;

    private Label _titleLabel;
    private ScrollContainer _scroll;
    private VBoxContainer _slotsContainer;
    private VBoxContainer _inventoryListContainer;
    private Button _moveBtn;
    private Button _sellBtn;

    private ConfirmOverlay _sellConfirm;

    private Room _currentRoom;
    private PlacedFurniture _currentPlacedFurniture;

    /// <summary>Панель витрины в текущей сцене музея (для обучения).</summary>
    public static DisplayCaseUI Current { get; private set; }

    public override void _ExitTree()
    {
        if (Current == this) Current = null;
    }

    public void ForceClose() => Visible = false;

    public override void _Ready()
    {
        Current = this;
        Layer = 101; // выше нижней панели (100), как у инвентаря
        Visible = false;

        MobileUI.CreateBottomSheet(this, SheetTop, out var content);

        // Заголовок
        _titleLabel = MobileUI.CreateLabel("", MobileUI.TitleFontSize, MobileUI.TitleColor, center: true);
        content.AddChild(_titleLabel);

        // Прокручиваемая часть: содержимое витрины + экспонаты из инвентаря
        _scroll = MobileUI.CreateScroll(out var list);
        content.AddChild(_scroll);

        list.AddChild(MobileUI.CreateLabel(
            LocalizationManager.Tr("ui.case.contents"), MobileUI.BodyFontSize, MobileUI.MutedColor));

        _slotsContainer = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _slotsContainer.AddThemeConstantOverride("separation", 10);
        list.AddChild(_slotsContainer);

        list.AddChild(MobileUI.CreateLabel(
            LocalizationManager.Tr("ui.case.available"), MobileUI.BodyFontSize, MobileUI.MutedColor));

        _inventoryListContainer = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _inventoryListContainer.AddThemeConstantOverride("separation", 10);
        list.AddChild(_inventoryListContainer);

        // Кнопки действий
        var actions = new HBoxContainer();
        actions.AddThemeConstantOverride("separation", 12);
        content.AddChild(actions);

        _moveBtn = MobileUI.CreateButton(LocalizationManager.Tr("ui.case.move"), MobileUI.PrimaryColor);
        _moveBtn.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _moveBtn.Pressed += OnMovePressed;
        actions.AddChild(_moveBtn);

        _sellBtn = MobileUI.CreateButton(LocalizationManager.Tr("ui.case.sell"), MobileUI.WarningColor);
        _sellBtn.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _sellBtn.Pressed += OnSellPressed;
        actions.AddChild(_sellBtn);

        // Красный крестик внизу, как в инвентаре
        content.AddChild(MobileUI.CreateCloseRow(OnClosePressed));

        // Подтверждение продажи (поверх всего, добавляется последним)
        _sellConfirm = new ConfirmOverlay(this,
            LocalizationManager.Tr("ui.case.sell"), MobileUI.DangerColor);
    }

    public void Open(Room room, PlacedFurniture placed)
    {
        _currentRoom = room;
        _currentPlacedFurniture = placed;

        _titleLabel.Text = placed.Furniture.DisplayName;
        _pickResourceId = null;
        _pickSlotIndex = -1;

        RenderSlots();
        RenderInventory();
        _scroll.ScrollVertical = 0;

        Visible = true;

        MobileUI.FocusCameraOnFurniture(this, room, placed, SheetTop);
    }

    // Выбор картинки: null — обычный список «тип экспоната», иначе — сетка картинок
    private string _pickResourceId;
    private int _pickSlotIndex = -1;   // -1 — добавляем новый экспонат; >= 0 — меняем картинку в слоте

    private const float SlotIconSize = 56f;
    private const float PickIconSize = 96f;

    private void RenderSlots()
    {
        MobileUI.ClearChildren(_slotsContainer);

        int capacity = _currentPlacedFurniture.GetMaxCapacity();
        for (int i = 0; i < capacity; i++)
        {
            var row = MobileUI.CreateRow(out var hbox);

            bool filled = _currentPlacedFurniture.Items != null && i < _currentPlacedFurniture.Items.Count;
            if (filled)
            {
                var item = _currentPlacedFurniture.Items[i];
                var res = GameData.GetResource(item.ResourceId);
                int slot = i;

                // Картинка экспоната; если вариантов несколько — нажатием её можно сменить
                bool canChange = ExhibitSprites.CountVariants(item.ResourceId) > 1;
                var iconBtn = CreatePictureButton(ExhibitSprites.GetTexture(item.ResourceId, item.Variant), SlotIconSize);
                iconBtn.Disabled = !canChange;
                if (canChange) iconBtn.Pressed += () => OpenPicker(item.ResourceId, slot);
                hbox.AddChild(iconBtn);

                var info = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
                info.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
                info.AddChild(MobileUI.CreateLabel(res?.DisplayName ?? item.ResourceId,
                    MobileUI.BodyFontSize, Colors.White, wrap: true));
                if (canChange)
                {
                    info.AddChild(MobileUI.CreateLabel(LocalizationManager.Tr("ui.case.tap_to_change"),
                        MobileUI.SmallFontSize - 4, MobileUI.MutedColor, wrap: true));
                }
                hbox.AddChild(info);

                var removeBtn = MobileUI.CreateButton(LocalizationManager.Tr("ui.case.remove"),
                    MobileUI.DangerColor, MobileUI.RowButtonHeight, 130f);
                removeBtn.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
                removeBtn.Pressed += () => RemoveItemAt(slot);
                hbox.AddChild(removeBtn);
            }
            else
            {
                var emptyLabel = MobileUI.CreateLabel(LocalizationManager.Tr("ui.case.empty"),
                    MobileUI.BodyFontSize, MobileUI.MutedColor);
                emptyLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                emptyLabel.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
                hbox.AddChild(emptyLabel);
            }

            _slotsContainer.AddChild(row);
        }
    }

    private void RenderInventory()
    {
        MobileUI.ClearChildren(_inventoryListContainer);

        if (_pickResourceId != null)
        {
            RenderPicker();
            return;
        }

        var allItems = InventorySystem.Instance.GetAllItems();
        bool hasExhibits = false;
        bool isFull = _currentPlacedFurniture.Items.Count >= _currentPlacedFurniture.GetMaxCapacity();

        foreach (var invItem in allItems)
        {
            var res = GameData.GetResource(invItem.ResourceId);
            if (res is FossilDefinition fossil && fossil.CanExhibitAlone && !fossil.IsCollection)
            {
                hasExhibits = true;

                var row = MobileUI.CreateRow(out var hbox);

                var icon = new TextureRect
                {
                    Texture = ExhibitSprites.GetTexture(invItem.ResourceId, 1),
                    CustomMinimumSize = new Vector2(SlotIconSize, SlotIconSize),
                    ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                    StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                    TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                    SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
                    MouseFilter = Control.MouseFilterEnum.Ignore
                };
                hbox.AddChild(icon);

                var infoLabel = MobileUI.CreateLabel($"{res.DisplayName} (x{invItem.Amount})",
                    MobileUI.BodyFontSize, Colors.White, wrap: true);
                infoLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                infoLabel.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
                hbox.AddChild(infoLabel);

                Button addBtn;
                if (isFull)
                {
                    addBtn = MobileUI.CreateButton(LocalizationManager.Tr("ui.case.no_space"),
                        MobileUI.NeutralColor, MobileUI.RowButtonHeight, 150f);
                    addBtn.Disabled = true;
                }
                else
                {
                    addBtn = MobileUI.CreateButton(LocalizationManager.Tr("ui.case.add"),
                        MobileUI.PrimaryColor, MobileUI.RowButtonHeight, 150f);
                    string resId = invItem.ResourceId;
                    addBtn.Pressed += () => OnAddPressed(resId);
                    TutorialTargets.Register($"case.add.{resId}", addBtn);
                }
                addBtn.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
                hbox.AddChild(addBtn);

                _inventoryListContainer.AddChild(row);
            }
        }

        if (!hasExhibits)
        {
            _inventoryListContainer.AddChild(MobileUI.CreateLabel(
                LocalizationManager.Tr("ui.case.no_items"),
                MobileUI.BodyFontSize, MobileUI.MutedColor, center: true, wrap: true));
        }
    }

    /// <summary>Шаг 1 — выбран тип. Если картинок несколько, шаг 2 — выбор картинки.</summary>
    private void OnAddPressed(string resourceId)
    {
        // Во время обучения экран выбора не показываем: подсказка ждёт одну кнопку «Добавить»
        bool inTutorial = TutorialSystem.Instance?.IsActive == true;
        if (ExhibitSprites.CountVariants(resourceId) <= 1 || inTutorial)
        {
            AddItem(resourceId, 1);
            return;
        }
        OpenPicker(resourceId, -1);
    }

    private void OpenPicker(string resourceId, int slotIndex)
    {
        _pickResourceId = resourceId;
        _pickSlotIndex = slotIndex;
        RenderInventory();
        // Сетка картинок — в нижней части списка: прокручиваем к ней
        _scroll.CallDeferred(ScrollContainer.MethodName.EnsureControlVisible, _inventoryListContainer);
    }

    private void ClosePicker()
    {
        _pickResourceId = null;
        _pickSlotIndex = -1;
        RenderInventory();
    }

    /// <summary>Шаг 2: сетка всех картинок выбранного типа.</summary>
    private void RenderPicker()
    {
        var res = GameData.GetResource(_pickResourceId);
        string titleKey = _pickSlotIndex >= 0 ? "ui.case.change_picture" : "ui.case.choose_picture";
        _inventoryListContainer.AddChild(MobileUI.CreateLabel(
            string.Format(LocalizationManager.Tr(titleKey), res?.DisplayName ?? _pickResourceId),
            MobileUI.BodyFontSize, MobileUI.TitleColor, center: true, wrap: true));

        var grid = new GridContainer { Columns = 4, SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter };
        grid.AddThemeConstantOverride("h_separation", 10);
        grid.AddThemeConstantOverride("v_separation", 10);
        _inventoryListContainer.AddChild(grid);

        int current = _pickSlotIndex >= 0 && _pickSlotIndex < _currentPlacedFurniture.Items.Count
            ? Mathf.Max(1, _currentPlacedFurniture.Items[_pickSlotIndex].Variant)
            : 0;

        int count = ExhibitSprites.CountVariants(_pickResourceId);
        for (int v = 1; v <= count; v++)
        {
            int variant = v;
            var btn = CreatePictureButton(ExhibitSprites.GetTexture(_pickResourceId, v), PickIconSize, selected: v == current);
            btn.Pressed += () => OnPicturePicked(variant);
            grid.AddChild(btn);
        }

        var backBtn = MobileUI.CreateButton("←  " + LocalizationManager.Tr("ui.case.back"),
            MobileUI.NeutralColor, MobileUI.RowButtonHeight, 200f);
        backBtn.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        backBtn.Pressed += ClosePicker;
        _inventoryListContainer.AddChild(backBtn);
    }

    private void OnPicturePicked(int variant)
    {
        string resourceId = _pickResourceId;
        int slot = _pickSlotIndex;
        _pickResourceId = null;
        _pickSlotIndex = -1;

        if (slot >= 0)
        {
            // Меняем картинку уже выставленного экспоната
            if (slot < _currentPlacedFurniture.Items.Count)
            {
                _currentPlacedFurniture.Items[slot].Variant = variant;
                AudioManager.Instance?.Play("place", -3f);
                SaveSystem.Instance?.MarkDirty();
                (GetTree().CurrentScene as Museum)?.RefreshRoomView();
            }
            RenderSlots();
            RenderInventory();
            return;
        }

        AddItem(resourceId, variant);
    }

    /// <summary>Квадратная кнопка с картинкой находки (selected — подсвеченная рамка).</summary>
    private static Button CreatePictureButton(Texture2D texture, float size, bool selected = false)
    {
        var btn = new Button
        {
            CustomMinimumSize = new Vector2(size, size),
            FocusMode = Control.FocusModeEnum.None,
            SizeFlagsVertical = Control.SizeFlags.ShrinkCenter
        };
        var normal = MobileUI.MakeStyle(new Color(0.08f, 0.08f, 0.12f, 1f), 10,
            selected ? 3 : 2, selected ? MobileUI.TitleColor : MobileUI.RowBorderColor);
        var pressed = MobileUI.MakeStyle(new Color(0.16f, 0.16f, 0.24f, 1f), 10, 3, MobileUI.TitleColor);
        btn.AddThemeStyleboxOverride("normal", normal);
        btn.AddThemeStyleboxOverride("hover", normal);
        btn.AddThemeStyleboxOverride("pressed", pressed);
        btn.AddThemeStyleboxOverride("disabled", normal);
        btn.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());

        var icon = new TextureRect
        {
            Texture = texture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        icon.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        icon.OffsetLeft = 6; icon.OffsetTop = 6; icon.OffsetRight = -6; icon.OffsetBottom = -6;
        btn.AddChild(icon);

        MobileUI.AttachPressAnimation(btn);
        return btn;
    }

    private void AddItem(string resourceId, int variant)
    {
        var newItem = new FoundItem(resourceId, 1) { Variant = variant };

        if (_currentPlacedFurniture.AddItem(newItem))
        {
            InventorySystem.Instance.RemoveItem(resourceId, 1);
            AudioManager.Instance?.Play("place", -3f);
            RenderSlots();
            RenderInventory();
            SaveSystem.Instance?.MarkDirty();

            // Обновляем вид, чтобы появился спрайт экспоната
            var museum = GetTree().CurrentScene as Museum;
            museum?.RefreshRoomView();
        }
    }

    private void RemoveItemAt(int index)
    {
        var items = _currentPlacedFurniture.Items;
        if (index < 0 || index >= items.Count) return;

        var removed = items[index];
        items.RemoveAt(index);
        InventorySystem.Instance.AddItem(removed.ResourceId, removed.Amount);

        // Если как раз меняли картинку в этом слоте — выходим из выбора
        if (_pickSlotIndex >= 0) { _pickResourceId = null; _pickSlotIndex = -1; }

        RenderSlots();
        RenderInventory();
        SaveSystem.Instance?.MarkDirty();

        var museum = GetTree().CurrentScene as Museum;
        museum?.RefreshRoomView();
    }

    private void OnMovePressed()
    {
        GD.Print($"[DisplayCaseUI] 📦 Начинаем перемещение витрины с {_currentPlacedFurniture.Items.Count} экспонатами. TypeId: {_currentPlacedFurniture.FurnitureTypeId}");

        // 1. Удаляем витрину с текущего места (но объект в памяти остается живым!)
        _currentRoom.RemoveFurniture(_currentPlacedFurniture);

        // 2. Сразу перерисовываем, чтобы старая витрина исчезла
        var museum = GetTree().CurrentScene as Museum;
        museum?.RefreshRoomView();

        // 3. Закрываем UI и сбрасываем камеру
        OnClosePressed();

        // 4. Передаем ВЕСЬ объект _currentPlacedFurniture для перемещения
        museum?.StartMovingFurniture(_currentRoom.Id, _currentPlacedFurniture);
    }

    private void OnSellPressed()
    {
        _sellConfirm.Show(
            LocalizationManager.Tr("ui.case.sell_confirm"),
            ConfirmSell);
    }

    private void ConfirmSell()
    {
        var museum = GetTree().CurrentScene as Museum;
        if (museum != null)
        {
            museum.SellCurrentDisplayCase(_currentRoom.Id, _currentPlacedFurniture);
        }
        OnClosePressed();
    }

    private void OnClosePressed()
    {
        Visible = false;
        _sellConfirm.Hide();
        MobileUI.ResetCamera(this);
    }
}
