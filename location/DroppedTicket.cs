using Godot;

// Наследуемся от TextureButton. Это решает 99% проблем с кликами в Godot 4.
public partial class DroppedTicket : TextureButton
{
    private string _ticketId;

    public override void _Ready()
    {
        // Гарантируем, что кнопка ловит клики и находится поверх всего
        MouseFilter = MouseFilterEnum.Stop;
        ZAsRelative = false;
        ZIndex = 1000;
        
        // Задаем минимальный размер для удобного клика (хитбокс)
        CustomMinimumSize = new Vector2(64, 64);

        // Подписываемся на встроенный сигнал нажатия кнопки
        Pressed += Collect;
        AddToGroup(GroupName);
        SetMeta("sfx", "none"); // звук даёт сам сбор (AudioManager)
    }

    public const string GroupName = "dropped_tickets";

    /// <summary>Запас вокруг билета для пальца, мировые пиксели.</summary>
    private const float TapTolerance = 14f;

    /// <summary>
    /// Билет под точкой мира (камера проверяет это до обработки тапа по
    /// залу: тап по билету собирает его и не открывает меню витрины/скелета).
    /// </summary>
    public static DroppedTicket FindAt(SceneTree tree, Vector2 worldPoint)
    {
        if (tree == null) return null;
        DroppedTicket best = null;
        int bestZ = int.MinValue;
        foreach (var node in tree.GetNodesInGroup(GroupName))
        {
            if (node is not DroppedTicket ticket || ticket.Disabled || !ticket.IsVisibleInTree()) continue;
            if (!ticket.GetGlobalRect().Grow(TapTolerance).HasPoint(worldPoint)) continue;
            if (ticket.ZIndex >= bestZ) { best = ticket; bestZ = ticket.ZIndex; }
        }
        return best;
    }

    public void Setup(string ticketId, Vector2 worldPosition)
    {
        _ticketId = ticketId;
        Position = worldPosition;

        // Используем правильный путь к ассету
        string iconPath = $"res://assets/museum/tickets/{_ticketId}.png";
        if (ResourceLoader.Exists(iconPath))
        {
            TextureNormal = GD.Load<Texture2D>(iconPath);
        }
        else
        {
            // Fallback, если специфичной иконки нет
            TextureNormal = GD.Load<Texture2D>("res://assets/museum/tickets/ticket.png");
        }

        // Анимация появления: подпрыгивание + вращение
        var tween = CreateTween();
        tween.SetParallel();
        
        tween.TweenProperty(this, "position:y", Position.Y - 30f, 0.3f)
             .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(this, "position:y", Position.Y, 0.3f)
             .SetDelay(0.3f).SetTrans(Tween.TransitionType.Bounce).SetEase(Tween.EaseType.Out);
             
        tween.TweenProperty(this, "rotation", Mathf.Pi * 2, 0.6f)
             .SetTrans(Tween.TransitionType.Sine);
    }

    public void Collect()
    {
        // Повторный тап (камера и сама кнопка могут сработать на одно касание)
        if (Disabled) return;
        GD.Print($"[DroppedTicket] ✅ Собираем: {_ticketId}");
        
        // Отключаем кнопку, чтобы нельзя было кликнуть дважды
        Disabled = true;
        
        // Добавляем в инвентарь
        InventorySystem.Instance.AddItem(_ticketId, 1);
        AudioManager.Instance?.Play("place", -2f);
        
        // Плавное исчезновение
        var tween = CreateTween();
        tween.TweenProperty(this, "modulate:a", 0f, 0.2f);
        tween.TweenProperty(this, "scale", Vector2.Zero, 0.2f);
        tween.TweenCallback(Callable.From(QueueFree));
    }
}