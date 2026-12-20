using Godot;
using System.Text;

/// <summary>
/// Окно «Об игре» (Настройки → Об игре): иконка, название, версия, копирайт,
/// благодарности и лицензии.
///
/// Что править самому:
///   • название — Project Settings → Application → Config → Name;
///   • версия   — Project Settings → Application → Config → Version (как version/name в экспорте);
///   • копирайт и список ресурсов — ключи ui.about.copyright и ui.about.credits
///     в localization/translations_*.csv.
/// Тексты лицензий Godot и его библиотек берутся из самого движка (Engine.Get*Info),
/// поэтому всегда соответствуют той версии Godot, которой собрана игра.
/// </summary>
public partial class AboutUI : CanvasLayer
{
    private const string IconPath = "res://assets/icon/icon_256.png";

    private ScrollContainer _infoScroll;
    private ScrollContainer _licenseScroll;
    private VBoxContainer _licenseList;
    private Button _backButton;

    /// <summary>Открыть окно поверх текущей сцены.</summary>
    public static void Open(SceneTree tree)
    {
        var scene = tree.CurrentScene;
        if (scene == null || scene.GetNodeOrNull<AboutUI>("AboutUI") != null) return;
        scene.AddChild(new AboutUI { Name = "AboutUI" });
    }

    public override void _Ready()
    {
        Layer = 110;

        // Затемнение на весь экран, перехватывает нажатия
        var dim = new ColorRect { Color = new Color(0, 0, 0, 0.6f), MouseFilter = Control.MouseFilterEnum.Stop };
        dim.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(dim);

        var panel = new PanelContainer
        {
            AnchorLeft = 0.05f, AnchorRight = 0.95f,
            AnchorTop = 0.05f, AnchorBottom = 0.95f
        };
        var style = MobileUI.MakeStyle(MobileUI.PanelColor, 20, 2, MobileUI.RowBorderColor);
        style.ContentMarginLeft = MobileUI.PanelPadding;
        style.ContentMarginRight = MobileUI.PanelPadding;
        style.ContentMarginTop = MobileUI.PanelPadding;
        style.ContentMarginBottom = MobileUI.PanelPadding;
        panel.AddThemeStyleboxOverride("panel", style);
        dim.AddChild(panel);

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 12);
        panel.AddChild(vbox);

        _infoScroll = MobileUI.CreateScroll(out var info);
        vbox.AddChild(_infoScroll);
        FillInfo(info);

        // Лицензии строятся только по кнопке: это сотни строк текста
        _licenseScroll = MobileUI.CreateScroll(out _licenseList);
        _licenseScroll.Visible = false;
        vbox.AddChild(_licenseScroll);

        var bottom = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        bottom.AddThemeConstantOverride("separation", 16);
        vbox.AddChild(bottom);

        _backButton = MobileUI.CreateButton("←  " + LocalizationManager.Tr("ui.about.back"),
            MobileUI.NeutralColor, MobileUI.CloseButtonSize, 180f);
        _backButton.Visible = false;
        _backButton.Pressed += ShowInfo;
        bottom.AddChild(_backButton);

        bottom.AddChild(MobileUI.CreateCloseRow(QueueFree));
    }

    // ===== ГЛАВНАЯ СТРАНИЦА =====

    private void FillInfo(VBoxContainer list)
    {
        list.AddThemeConstantOverride("separation", 14);

        if (ResourceLoader.Exists(IconPath))
        {
            var icon = new TextureRect
            {
                Texture = GD.Load<Texture2D>(IconPath),
                CustomMinimumSize = new Vector2(128, 128),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter
            };
            list.AddChild(icon);
        }

        string title = ProjectSettings.GetSetting("application/config/name").AsString();
        list.AddChild(MobileUI.CreateLabel(title, MobileUI.TitleFontSize, MobileUI.TitleColor, center: true, wrap: true));

        string version = ProjectSettings.GetSetting("application/config/version").AsString();
        if (!string.IsNullOrEmpty(version))
        {
            list.AddChild(MobileUI.CreateLabel(
                string.Format(LocalizationManager.Tr("ui.about.version"), version),
                MobileUI.SmallFontSize, MobileUI.MutedColor, center: true));
        }

        list.AddChild(MobileUI.CreateLabel(LocalizationManager.Tr("ui.about.copyright"),
            MobileUI.SmallFontSize, Colors.White, center: true, wrap: true));

        list.AddChild(new HSeparator());

        list.AddChild(MobileUI.CreateLabel(LocalizationManager.Tr("ui.about.credits_title"),
            MobileUI.BodyFontSize, MobileUI.TitleColor, center: true));
        list.AddChild(MobileUI.CreateLabel(LocalizationManager.Tr("ui.about.credits"),
            MobileUI.SmallFontSize, Colors.White, center: true, wrap: true));

        list.AddChild(new HSeparator());

        var engine = Engine.GetVersionInfo();
        list.AddChild(MobileUI.CreateLabel(
            string.Format(LocalizationManager.Tr("ui.about.made_with"), engine["string"].AsString()),
            MobileUI.SmallFontSize, MobileUI.MutedColor, center: true, wrap: true));

        var licensesBtn = MobileUI.CreateButton(LocalizationManager.Tr("ui.about.licenses"),
            MobileUI.PrimaryColor, MobileUI.RowButtonHeight, 260f);
        licensesBtn.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        licensesBtn.Pressed += ShowLicenses;
        list.AddChild(licensesBtn);
    }

    // ===== ЛИЦЕНЗИИ =====

    private void ShowLicenses()
    {
        if (_licenseList.GetChildCount() == 0) BuildLicenses();
        _infoScroll.Visible = false;
        _licenseScroll.Visible = true;
        _licenseScroll.ScrollVertical = 0;
        _backButton.Visible = true;
    }

    private void ShowInfo()
    {
        _licenseScroll.Visible = false;
        _infoScroll.Visible = true;
        _backButton.Visible = false;
    }

    private void AddText(string text, int size, Color color)
    {
        var label = MobileUI.CreateLabel(text.TrimEnd(), size, color, wrap: true);
        label.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _licenseList.AddChild(label);
    }

    private void BuildLicenses()
    {
        const int body = 14;
        var heading = MobileUI.TitleColor;
        var text = new Color(0.85f, 0.85f, 0.9f);

        // 1. Сам Godot (MIT)
        AddText("Godot Engine", MobileUI.BodyFontSize, heading);
        AddText("This game uses Godot Engine, available under the following license:\n\n"
                + Engine.GetLicenseText(), body, text);

        // 2. .NET — на нём работает C#-код игры (тоже MIT)
        AddText(".NET Runtime", MobileUI.BodyFontSize, heading);
        AddText(DotNetNotice, body, text);

        // 3. Сторонние компоненты движка: авторы и лицензия каждого
        AddText(LocalizationManager.Tr("ui.about.third_party"), MobileUI.BodyFontSize, heading);
        foreach (var component in Engine.GetCopyrightInfo())
        {
            var sb = new StringBuilder();
            sb.AppendLine(component["name"].AsString());
            foreach (var partVariant in component["parts"].AsGodotArray())
            {
                var part = partVariant.AsGodotDictionary();
                foreach (string copyright in part["copyright"].AsStringArray())
                    sb.AppendLine("  © " + copyright);
                sb.AppendLine("  License: " + part["license"].AsString());
            }
            AddText(sb.ToString(), body, text);
        }

        // 4. Полные тексты лицензий, на которые ссылаются компоненты
        AddText(LocalizationManager.Tr("ui.about.license_texts"), MobileUI.BodyFontSize, heading);
        foreach (var pair in Engine.GetLicenseInfo())
        {
            AddText(pair.Key.AsString(), MobileUI.SmallFontSize, heading);
            AddText(pair.Value.AsString(), body, text);
        }
    }

    private const string DotNetNotice =
        "Copyright (c) .NET Foundation and Contributors\n\n" +
        "Permission is hereby granted, free of charge, to any person obtaining a copy of this software " +
        "and associated documentation files (the \"Software\"), to deal in the Software without restriction, " +
        "including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, " +
        "and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, " +
        "subject to the following conditions:\n\n" +
        "The above copyright notice and this permission notice shall be included in all copies or substantial " +
        "portions of the Software.\n\n" +
        "THE SOFTWARE IS PROVIDED \"AS IS\", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT " +
        "LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO " +
        "EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER " +
        "IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE " +
        "USE OR OTHER DEALINGS IN THE SOFTWARE.";
}
