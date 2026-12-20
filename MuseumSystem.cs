using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

public partial class MuseumSystem : Node
{
    public static MuseumSystem Instance { get; private set; }

    private List<Furniture> _pendingFurniture = new();
    private bool _isPlacementMode = false;
    private Furniture _furnitureToPlace;
    private PlacedFurniture _furnitureToMove;
    private FoundItem _pendingCollectionToReturn = null;
    private int _instanceCounter = 0;
    private double _incomeTimer = 0;
    private const int BaseVisitorTicketPrice = 25; // монеты за посетителя без навыка «Цена билета»



    public override void _Ready()
    {
        Instance = this;
        // Инициализируем Layout, если он еще не создан
        if (MuseumLayout.Instance == null) _ = new MuseumLayout();
    }

    /// <summary>Вся мебель магазина, включая ещё не открытую навыками.</summary>
    public List<FurnitureTemplate> GetAllFurnitureTemplates()
    {
        return new List<FurnitureTemplate>
        {
            new FurnitureTemplate { TypeId = "display_case_1x1", DisplayName = "Малая витрина", Size = new Vector2I(1, 1), BuyPrice = 200, CreateFunc = () => new DisplayCase { TypeId = "display_case_1x1", DisplayName = "Малая витрина", Size = new Vector2I(1, 1), BuyPrice = 200, Capacity = 5 } },
            new FurnitureTemplate { TypeId = "display_case_2x2", DisplayName = "Большая витрина", Size = new Vector2I(2, 2), BuyPrice = 400, CreateFunc = () => new DisplayCase { TypeId = "display_case_2x2", DisplayName = "Большая витрина", Size = new Vector2I(2, 2), BuyPrice = 400, Capacity = 10 } },
        };
    }

    /// <summary>
    /// Можно ли сейчас купить мебель: большая витрина открывается навыком
    /// "Большая витрина" (museum_large_display).
    /// </summary>
    public bool IsFurnitureAvailable(string typeId)
    {
        if (typeId == "display_case_2x2")
            return SkillSystem.Instance != null && SkillSystem.Instance.IsSkillUnlocked("museum_large_display");
        return true;
    }

    /// <summary>Мебель, которую можно купить сейчас.</summary>
    public List<FurnitureTemplate> GetAvailableFurnitureTemplates()
    {
        return GetAllFurnitureTemplates().FindAll(t => IsFurnitureAvailable(t.TypeId));
    }

    public bool TryBuyFurniture(string typeId)
    {
        var template = GetAvailableFurnitureTemplates().Find(t => t.TypeId == typeId);
        if (template == null || !Wallet.Instance.SpendCoins(template.BuyPrice)) return false;

        _pendingFurniture.Add(template.CreateFunc());
        AudioManager.Instance?.Play("buy");
        SaveSystem.Instance?.MarkDirty();
        return true;
    }

    public List<Furniture> GetPendingFurniture()
    {
        return _pendingFurniture;
    }

    public Room GetCurrentRoom()
    {
        // Получаем текущую активную комнату напрямую из Layout по её ID
        return MuseumLayout.Instance.GetRoom(MuseumLayout.Instance.ActiveRoomId);
    }

    public void StartPlacementMode(Furniture furniture)
    {
        _isPlacementMode = true;
        _furnitureToPlace = furniture;
    }

    


    /// <summary>
    /// Запускает режим размещения для собранной коллекции из инвентаря
    /// </summary>
    public void StartPlacementFromInventory(string collectionId)
    {
        var collectionDef = GameData.GetCollection(collectionId);
        if (collectionDef == null) 
        {
            GD.PrintErr($"[MuseumSystem] Коллекция {collectionId} не найдена в GameData!");
            return;
        }

        // 1. Создаем объект мебели (шаблон)
        var exhibit = new CollectionExhibit(collectionDef);

        // 2. Временно списываем из инвентаря (вернем, если игрок нажмет Esc)
        InventorySystem.Instance.RemoveItem(collectionId, 1);
        _pendingCollectionToReturn = new FoundItem(collectionId, 1);
        // 3. Запускаем режим размещения
        _isPlacementMode = true;
        _furnitureToPlace = exhibit;

        // 4. Активируем UI размещения
        var currentScene = GetTree().CurrentScene;
        var placementUI = currentScene.GetNodeOrNull<PlacementModeUI>("PlacementModeUI");
        
        if (placementUI == null)
        {
            placementUI = new PlacementModeUI();
            placementUI.Name = "PlacementModeUI";
            currentScene.AddChild(placementUI);
            GD.Print("[MuseumSystem] UI размещения создан");
        }
        
        var currentRoom = GetCurrentRoom();
        placementUI.StartPlacementForCollection(currentRoom, exhibit);
        
        GD.Print($"[MuseumSystem] 🚀 Размещение коллекции '{collectionId}' запущено");
    }

    /// <summary>
    /// Собирает первую стадию окаменелости из осколков на складе и запускает режим
    /// размещения. Осколки списываются сразу и возвращаются, если размещение отменят.
    /// </summary>
    public void StartFossilPlacementFromInventory(string exhibitId)
    {
        var def = GameData.GetFossilExhibit(exhibitId);
        if (def == null || !FossilExhibitSystem.CanAssembleFromStorage(def)) return;

        var exhibit = new FossilExhibit(def, stage: 1);

        InventorySystem.Instance.RemoveItem(def.ShardId, def.ShardsPerStage);
        _pendingCollectionToReturn = new FoundItem(def.ShardId, def.ShardsPerStage);
        _isPlacementMode = true;
        _furnitureToPlace = exhibit;

        var currentScene = GetTree().CurrentScene;
        var placementUI = currentScene.GetNodeOrNull<PlacementModeUI>("PlacementModeUI");
        if (placementUI == null)
        {
            placementUI = new PlacementModeUI { Name = "PlacementModeUI" };
            currentScene.AddChild(placementUI);
        }
        placementUI.StartPlacementForCollection(GetCurrentRoom(), exhibit);
        GD.Print($"[MuseumSystem] Размещение окаменелости '{exhibitId}' запущено");
    }

    /// <summary>
    /// Обновленный метод отмены: теперь он возвращает коллекцию в инвентарь
    /// </summary>
    public void CancelPlacementMode() // 'new' не нужен, просто замените старый метод
    {
        // Если мы размещали коллекцию из инвентаря и отменили действие — возвращаем предмет
        if (_pendingCollectionToReturn != null)
        {
            InventorySystem.Instance.AddItem(_pendingCollectionToReturn.ResourceId, _pendingCollectionToReturn.Amount);
            _pendingCollectionToReturn = null;
            GD.Print("[MuseumSystem] Коллекция возвращена в инвентарь после отмены");
        }

        _isPlacementMode = false;
        _furnitureToPlace = null;
    }

    // Принимает roomId, находит комнату в Layout и размещает мебель
    public bool PlaceFurniture(string roomId, Furniture furniture, Vector2I localPosition)
    {
        var room = MuseumLayout.Instance.GetRoom(roomId);
        if (room == null || !room.IsUnlocked || !room.CanPlaceFurniture(localPosition, furniture.Size)) return false;

         var placed = new PlacedFurniture
        {
            InstanceId = $"furn_{_instanceCounter++}",
            FurnitureTypeId = furniture.TypeId,
            Position = localPosition,
            Size = furniture.Size,
            Furniture = furniture,
            Items = new List<FoundItem>(),
        };
        
        // Сбрасываем качество после использования, чтобы не повлияло на следующие покупки

        room.PlaceFurniture(placed);
        if (_pendingCollectionToReturn != null && (furniture is CollectionExhibit || furniture is FossilExhibit))
        {
            _pendingCollectionToReturn = null;
            GD.Print("[MuseumSystem] ✅ Коллекция успешно размещена, возврат в инвентарь отменен.");
        }
        _pendingFurniture.Remove(furniture);
        SaveSystem.Instance?.MarkDirty();
        return true;
    }

    public void StartPlacementModeWithItems(Furniture furniture, PlacedFurniture placedToMove)
    {
        _isPlacementMode = true;
        _furnitureToPlace = furniture;
        _furnitureToMove = placedToMove; // Сохраняем для переноса
    }

    public bool SellFurniture(string roomId, PlacedFurniture placed)
    {
        var room = MuseumLayout.Instance.GetRoom(roomId);
        if (room == null) return false;

        int refund = placed.Furniture.SellPrice;
        foreach (var item in placed.Furniture.GetAllItems())
        {
            InventorySystem.Instance.AddItem(item.ResourceId, item.Amount);
        }

        Wallet.Instance.AddCoins(refund);
        room.RemoveFurniture(placed);
        SaveSystem.Instance?.MarkDirty();
        return true;
    }

    public MuseumSaveData GetSaveData()
    {
        return new MuseumSaveData
        {
            CurrentRoomId = MuseumLayout.Instance.ActiveRoomId,
            Rooms = MuseumLayout.Instance.Rooms.Select(r => r.GetSaveData()).ToList()
        };
    }

    public void LoadFromSaveData(MuseumSaveData data)
    {
        if (data == null) return;

        MuseumLayout.Instance.ActiveRoomId = string.IsNullOrEmpty(data.CurrentRoomId) ? "main_hall" : data.CurrentRoomId;

        foreach (var roomData in data.Rooms)
        {
            var room = MuseumLayout.Instance.GetRoom(roomData.Id);
            if (room == null) continue;

            // Бесплатные комнаты открыты всегда; у платных состояние берём из сохранения
            room.IsUnlocked = room.UnlockCost <= 0 || roomData.IsUnlocked;

            if (roomData.Furniture != null)
            {
                foreach (var furnData in roomData.Furniture)
                {
                    Furniture furniture = null;
                    if (furnData.FurnitureTypeId.StartsWith("display_case"))
                    {
                        furniture = new DisplayCase { TypeId = furnData.FurnitureTypeId, Size = new Vector2I(furnData.SizeX, furnData.SizeY), Capacity = furnData.SizeX * 5 };
                    }
                    else if (GameData.GetCollection(furnData.FurnitureTypeId) != null)
                    {
                        furniture = new CollectionExhibit(GameData.GetCollection(furnData.FurnitureTypeId));
                    }
                    else if (GameData.GetFossilExhibit(furnData.FurnitureTypeId) is FossilExhibitDefinition fossilDef)
                    {
                        furniture = new FossilExhibit(fossilDef, furnData.FurnitureSaveData?.FossilStage ?? 1);
                    }

                    if (furniture != null)
                    {
                        var placed = new PlacedFurniture
                        {
                            InstanceId = furnData.InstanceId,
                            FurnitureTypeId = furnData.FurnitureTypeId,
                            Position = new Vector2I(furnData.PositionX, furnData.PositionY),
                            Size = new Vector2I(furnData.SizeX, furnData.SizeY),
                            IsFlipped = furnData.FurnitureSaveData?.IsFlipped ?? false,
                            Furniture = furniture,
                            Items = furnData.FurnitureSaveData?.DisplayCaseItems ?? new List<FoundItem>()
                        };
                        room.PlacedFurnitureList.Add(placed);

                        if (int.TryParse(furnData.InstanceId.Replace("furn_", ""), out int id))
                            _instanceCounter = Math.Max(_instanceCounter, id + 1);
                    }
                }
            }
        }
        // Проходы зависят от того, какие комнаты открыты — пересобираем сетку
        MuseumLayout.Instance.RebuildGrid();

        GD.Print($"[MuseumSystem] Загружено {MuseumLayout.Instance.Rooms.Count} комнат.");
    }

    // ===== ПОКУПКА КОМНАТ =====

    public bool CanAffordRoom(Room room)
    {
        return room != null && !room.IsUnlocked && Wallet.Instance.GetCoins() >= room.UnlockCost;
    }

    /// <summary>
    /// Открывает закрытую комнату за монеты (Room.UnlockCost). Деньги не
    /// возвращаются. После успеха вызывающий должен перерисовать музей
    /// (Museum.RefreshRoomView) — в стенах появились проходы.
    /// </summary>
    public bool TryUnlockRoom(string roomId)
    {
        var room = MuseumLayout.Instance.GetRoom(roomId);
        if (room == null || room.IsUnlocked) return false;
        if (!Wallet.Instance.SpendCoins(room.UnlockCost)) return false;

        room.IsUnlocked = true;
        MuseumLayout.Instance.RebuildGrid();
        AudioManager.Instance?.Play("buy");

        GD.Print($"[MuseumSystem] 🏛️ Открыта комната '{roomId}' за {room.UnlockCost} монет");
        SaveSystem.Instance?.MarkDirty();
        return true;
    }

        public bool SellFurnitureWithItems(string roomId, PlacedFurniture placed)
    {
        var room = MuseumLayout.Instance.GetRoom(roomId);
        if (room == null) return false;

        // 1. Возвращаем все предметы из витрины в инвентарь
        if (placed.Items != null)
        {
            foreach (var item in placed.Items)
            {
                InventorySystem.Instance.AddItem(item.ResourceId, item.Amount);
            }
        }

        // 2. Возвращаем деньги за саму витрину
        int refund = placed.Furniture.SellPrice;
        Wallet.Instance.AddCoins(refund);

        // 3. Удаляем витрину из комнаты
        room.RemoveFurniture(placed);
        
        GD.Print($"[MuseumSystem] Витрина продана за {refund} монет. Предметы возвращены в инвентарь.");
        SaveSystem.Instance?.MarkDirty();
        return true;
    }

       /// <summary>
    /// Рассчитывает максимальное количество посетителей на основе ТОЛЬКО скелетов (CollectionExhibit)
    /// С учётом модификаторов из дерева навыков
    /// </summary>
    public int CalculateMaxVisitors()
    {
        int maxVisitors = 0;
        
        // Получаем модификаторы из дерева навыков
        float commonBonus = SkillSystem.Instance.GetModifier("max_visitors_common_uncommon");
        float rareBonus = SkillSystem.Instance.GetModifier("max_visitors_rare");
        float epicLegendaryBonus = SkillSystem.Instance.GetModifier("max_visitors_epic_legendary");
        
        foreach (var room in MuseumLayout.Instance.Rooms)
        {
            if (!room.IsUnlocked) continue;

            foreach (var placed in room.PlacedFurnitureList)
            {
                if (placed.Furniture is CollectionExhibit)
                {
                    var collection = GameData.GetCollection(placed.FurnitureTypeId);
                    if (collection != null)
                    {
                        int baseVisitors = collection.Rarity switch
                        {
                            Rarity.Common => 1,
                            Rarity.Uncommon => 3,
                            Rarity.Rare => 6,
                            Rarity.Epic => 9,
                            Rarity.Legendary => 20,
                            _ => 1
                        };
                        
                        // Применяем модификаторы
                        int bonus = 0;
                        if (collection.Rarity == Rarity.Common || collection.Rarity == Rarity.Uncommon)
                        {
                            bonus = (int)commonBonus;
                        }
                        else if (collection.Rarity == Rarity.Rare)
                        {
                            bonus = (int)rareBonus;
                        }
                        else if (collection.Rarity == Rarity.Epic || collection.Rarity == Rarity.Legendary)
                        {
                            bonus = (int)epicLegendaryBonus;
                        }
                        
                        maxVisitors += baseVisitors + bonus;
                    }
                }
                else if (placed.Furniture is FossilExhibit fossil && fossil.Definition is FossilExhibitDefinition fossilDef)
                {
                    // Окаменелость из осколков: посетители пропорционально собранности (с округлением вверх)
                    int full = fossilDef.Rarity switch
                    {
                        Rarity.Common => 1,
                        Rarity.Uncommon => 3,
                        Rarity.Rare => 6,
                        Rarity.Epic => 9,
                        Rarity.Legendary => 20,
                        _ => 1
                    };
                    maxVisitors += (full * fossil.Stage + fossilDef.Stages - 1) / fossilDef.Stages;
                }
            }
        }

        return 3 + maxVisitors; 
    }

        public void OnVisitorEntered()
    {
        float ticketPriceModifier = SkillSystem.Instance.GetModifier("visitor_ticket_price");
        int ticketPrice = ticketPriceModifier > 0 ? (int)ticketPriceModifier : BaseVisitorTicketPrice;
        
        Wallet.Instance.AddCoins(ticketPrice, playSound: false);
        QuestSystem.Instance.OnVisitorIncome(ticketPrice, 1);
        
        // Билеты от посетителей — в Visitor.TryDropTicket (шанс от навыка «Шанс билета»)

        GD.Print($"[Museum] Посетитель вошел! +{ticketPrice} монет");
    }

    /// <summary>
    /// Создаёт всплывающий текст над главным входом
    /// </summary>
    private void SpawnFloatingText(string text, Color color)
    {
        // Временная реализация - просто выводим в консоль
        // Полноценный UI с анимацией добавим позже
        GD.Print($"[FloatingText] {text}");
    }

     /// <summary>
    /// Расчётный доход в секунду в установившемся режиме (музей заполнен).
    /// При фиксированном времени визита (Visitor.BaseVisitDuration) и лимите maxVisitors
    /// места освобождаются со скоростью maxVisitors / BaseVisitDuration в секунду - именно
    /// с такой скоростью в среднем входят новые посетители. Сверху ограничено скоростью,
    /// с которой VisitorManager физически успевает спавнить (1 / MinSpawnInterval).
    /// Используется для UI и расчёта офлайн-дохода.
    /// </summary>
    /// <summary>Текущая цена входного билета для посетителя (с учётом навыка).</summary>
    public int GetVisitorTicketPrice()
    {
        float ticketPriceModifier = SkillSystem.Instance.GetModifier("visitor_ticket_price");
        return ticketPriceModifier > 0 ? (int)ticketPriceModifier : BaseVisitorTicketPrice;
    }

    public float GetEstimatedIncomePerSecond()
    {
        int maxVisitors = CalculateMaxVisitors();

        float ticketPriceModifier = SkillSystem.Instance.GetModifier("visitor_ticket_price");
        float ticketPrice = ticketPriceModifier > 0 ? ticketPriceModifier : BaseVisitorTicketPrice;

        float entriesPerSecond = Mathf.Min(
            maxVisitors / Visitor.BaseVisitDuration,
            1f / VisitorManager.MinSpawnInterval
        );

        return entriesPerSecond * ticketPrice;
    }

    /// <summary>
    /// Доход за время отсутствия игрока: половина от активного дохода в секунду,
    /// за время не больше 12 часов.
    /// </summary>
    public int CalculateOfflineIncome(long elapsedSeconds)
    {
        const long maxOfflineSeconds = 12 * 3600;
        long cappedSeconds = Math.Min(Math.Max(elapsedSeconds, 0), maxOfflineSeconds);
        if (cappedSeconds <= 0) return 0;

        float offlineIncomePerSecond = GetEstimatedIncomePerSecond() / 2f;
        return Mathf.RoundToInt(offlineIncomePerSecond * cappedSeconds);
    }

    /// <summary>
    /// Догонка дохода посетителей за время, пока игрок был на сцене раскопок
    /// (приложение при этом не закрывалось — для закрытия приложения есть
    /// CalculateOfflineIncome). Берём полную скорость дохода: по просьбе
    /// игрока музей должен работать "как будто бы" он всё это время был там.
    /// </summary>
    public int CalculateVisitorCatchUpIncome(long elapsedSeconds)
    {
        const long maxCatchUpSeconds = 12 * 3600;
        long cappedSeconds = Math.Min(Math.Max(elapsedSeconds, 0), maxCatchUpSeconds);
        if (cappedSeconds <= 0) return 0;

        return Mathf.RoundToInt(GetEstimatedIncomePerSecond() * cappedSeconds);
    }
}



public class FurnitureTemplate
{
    public string TypeId;
    public string DisplayName;
    public Vector2I Size;
    public int BuyPrice;
    public Func<Furniture> CreateFunc;

    public static string GetTexturePathForType(string typeId)
{
    if (typeId == "display_case_1x1") return "res://assets/museum/furniture/display_case_small.png";
    if (typeId == "display_case_2x2") return "res://assets/museum/furniture/display_case_large.png";
    return $"res://assets/museum/furniture/{typeId}.png";
}
}