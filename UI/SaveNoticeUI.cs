using Godot;

/// <summary>
/// Сообщение о сохранении: «восстановлено из резервной копии», «сохранение не читается»,
/// «сохранение от более новой версии». Одна кнопка «Понятно».
/// Обычный C#-класс (не нод), как OfflineIncomeUI.
/// </summary>
public class SaveNoticeUI
{
    private readonly ColorRect _root;
    private readonly Label _message;

    public SaveNoticeUI(CanvasLayer parent)
    {
        _root = new ColorRect { Color = new Color(0, 0, 0, 0.65f), Visible = false };
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.MouseFilter = Control.MouseFilterEnum.Stop;
        parent.AddChild(_root);

        var panel = new PanelContainer
        {
            AnchorLeft = 0.08f, AnchorRight = 0.92f,
            AnchorTop = 0.5f, AnchorBottom = 0.5f,
            GrowVertical = Control.GrowDirection.Both
        };
        var style = MobileUI.MakeStyle(MobileUI.PanelColor, 20);
        style.ContentMarginLeft = MobileUI.PanelPadding;
        style.ContentMarginRight = MobileUI.PanelPadding;
        style.ContentMarginTop = MobileUI.PanelPadding;
        style.ContentMarginBottom = MobileUI.PanelPadding;
        panel.AddThemeStyleboxOverride("panel", style);
        _root.AddChild(panel);

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 20);
        panel.AddChild(vbox);

        vbox.AddChild(MobileUI.CreateLabel(LocalizationManager.Tr("ui.save.notice_title"),
            MobileUI.TitleFontSize, MobileUI.TitleColor, center: true));

        _message = MobileUI.CreateLabel("", MobileUI.BodyFontSize, Colors.White, center: true, wrap: true);
        vbox.AddChild(_message);

        var ok = MobileUI.CreateButton(LocalizationManager.Tr("ui.common.ok"), MobileUI.PrimaryColor);
        ok.Pressed += () => _root.Visible = false;
        vbox.AddChild(ok);
    }

    public void Show(string message)
    {
        _message.Text = message;
        _root.Visible = true;
    }
}
