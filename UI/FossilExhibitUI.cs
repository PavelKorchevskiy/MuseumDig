using Godot;

/// <summary>
/// Панель окаменелости из осколков в зале: Переместить, Разобрать (осколки
/// возвращаются на склад) и Дополнить (следующая стадия за осколки со склада;
/// у собранного до конца экспоната кнопки нет).
/// </summary>
public partial class FossilExhibitUI : CanvasLayer
{
    private const float SheetTop = 0.50f;

    private Label _titleLabel;
    private Label _descLabel;
    private Label _stageLabel;
    private Label _needLabel;
    private Button _moveBtn;
    private Button _disassembleBtn;
    private Button _upgradeBtn;

    private ConfirmOverlay _disassembleConfirm;

    private Room _currentRoom;
    private PlacedFurniture _currentPlaced;

    public static FossilExhibitUI Current { get; private set; }

    public override void _Ready()
    {
        Layer = 101;
        Visible = false;
        Current = this;

        MobileUI.CreateBottomSheet(this, SheetTop, out var content);

        _titleLabel = MobileUI.CreateLabel("", MobileUI.TitleFontSize, MobileUI.TitleColor, center: true);
        content.AddChild(_titleLabel);

        _descLabel = MobileUI.CreateLabel("", MobileUI.SmallFontSize, MobileUI.MutedColor, center: true, wrap: true);
        content.AddChild(_descLabel);

        _stageLabel = MobileUI.CreateLabel("", MobileUI.BodyFontSize, Colors.White, center: true);
        content.AddChild(_stageLabel);

        _needLabel = MobileUI.CreateLabel("", MobileUI.SmallFontSize, new Color(1f, 0.9f, 0.5f), center: true, wrap: true);
        content.AddChild(_needLabel);

        content.AddChild(new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill });

        // «Дополнить» — отдельной широкой кнопкой: это главное действие панели
        _upgradeBtn = MobileUI.CreateButton(LocalizationManager.Tr("ui.fossil.upgrade"), new Color(0.25f, 0.55f, 0.3f));
        _upgradeBtn.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _upgradeBtn.SetMeta("sfx", "none"); // звук даёт сама анимация
        _upgradeBtn.Pressed += OnUpgradePressed;
        content.AddChild(_upgradeBtn);
        TutorialTargets.Register("fossil.upgrade", _upgradeBtn);

        var actions = new HBoxContainer();
        actions.AddThemeConstantOverride("separation", 12);
        content.AddChild(actions);

        _moveBtn = MobileUI.CreateButton(LocalizationManager.Tr("ui.exhibit.move"), MobileUI.PrimaryColor);
        _moveBtn.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _moveBtn.Pressed += OnMovePressed;
        actions.AddChild(_moveBtn);

        _disassembleBtn = MobileUI.CreateButton(LocalizationManager.Tr("ui.fossil.disassemble"), MobileUI.WarningColor);
        _disassembleBtn.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _disassembleBtn.Pressed += OnDisassemblePressed;
        actions.AddChild(_disassembleBtn);

        content.AddChild(MobileUI.CreateCloseRow(OnClosePressed));

        _disassembleConfirm = new ConfirmOverlay(this,
            LocalizationManager.Tr("ui.fossil.disassemble"), MobileUI.WarningColor);
    }

    public override void _ExitTree()
    {
        if (Current == this) Current = null;
    }

    public void Open(Room room, PlacedFurniture placed)
    {
        if (placed?.Furniture is not FossilExhibit) return;
        _currentRoom = room;
        _currentPlaced = placed;
        Refresh();
        Visible = true;

        MobileUI.FocusCameraOnFurniture(this, room, placed, SheetTop);
    }

    private void Refresh()
    {
        if (_currentPlaced?.Furniture is not FossilExhibit exhibit) return;
        var def = exhibit.Definition;
        if (def == null) return;

        _titleLabel.Text = def.LocalizedName;
        _descLabel.Text = LocalizationManager.Tr(def.DescriptionKey);

        int percent = exhibit.Stage * 100 / def.Stages;
        int inExhibit = exhibit.Stage * def.ShardsPerStage;
        _stageLabel.Text = string.Format(LocalizationManager.Tr("ui.fossil.stage"), percent, inExhibit, def.TotalShards);

        int inStorage = FossilExhibitSystem.GetShardsInStorage(def);
        if (exhibit.IsComplete)
        {
            _upgradeBtn.Visible = false;
            _needLabel.Text = LocalizationManager.Tr("ui.fossil.complete");
        }
        else
        {
            _upgradeBtn.Visible = true;
            _upgradeBtn.Disabled = !FossilExhibitSystem.CanUpgrade(_currentPlaced);
            _upgradeBtn.Text = string.Format(LocalizationManager.Tr("ui.fossil.upgrade_cost"), def.ShardsPerStage);
            _needLabel.Text = string.Format(LocalizationManager.Tr("ui.fossil.in_storage"), inStorage, def.ShardsPerStage);
        }
    }

    private void OnUpgradePressed()
    {
        if (_currentPlaced == null) return;
        var placed = _currentPlaced;
        OnClosePressed();
        // Новая стадия появится после анимации; пока она идёт, экспонат не нажимается
        FossilExhibitSystem.Upgrade(placed, GetTree());
    }

    private void OnMovePressed()
    {
        var room = _currentRoom;
        var placed = _currentPlaced;
        room.RemoveFurniture(placed);

        var museum = GetTree().CurrentScene as Museum;
        museum?.RefreshRoomView();

        OnClosePressed();

        museum?.StartMovingFurniture(room.Id, placed);
    }

    private void OnDisassemblePressed()
    {
        if (_currentPlaced?.Furniture is not FossilExhibit exhibit || exhibit.Definition == null) return;
        int shards = exhibit.Stage * exhibit.Definition.ShardsPerStage;
        _disassembleConfirm.Show(
            string.Format(LocalizationManager.Tr("ui.fossil.disassemble_confirm"), shards),
            ConfirmDisassemble);
    }

    private void ConfirmDisassemble()
    {
        FossilExhibitSystem.Disassemble(_currentRoom, _currentPlaced);
        (GetTree().CurrentScene as Museum)?.RefreshRoomView();
        InventoryUI.Instance?.RequestRefresh();
        OnClosePressed();
    }

    private void OnClosePressed()
    {
        Visible = false;
        _disassembleConfirm.Hide();
        MobileUI.ResetCamera(this);
    }
}
