using Godot;
using System;
using System.Collections.Generic;
using System.Text.Json;

public partial class SaveSystem : Node
{
    public static SaveSystem Instance { get; private set; }
    
    private const string SavePath = "user://save.json";
    private const int StartingCoins = 300;
    
    private bool _dirty = false;
    private double _saveTimer = 0;
    private const double AutoSaveInterval = 5.0;
    private long _lastSessionTimestamp = 0;

    /// <summary>
    /// Монеты, начисленные за офлайн-доход при последней загрузке (уже добавлены в Wallet).
    /// UI вызывает ConsumePendingOfflineIncome() один раз, чтобы показать попап.
    /// </summary>
    public int PendingOfflineIncomeToShow { get; private set; } = 0;

    public int ConsumePendingOfflineIncome()
    {
        int value = PendingOfflineIncomeToShow;
        PendingOfflineIncomeToShow = 0;
        return value;
    }

        public override void _Ready()
    {
        Instance = this;
        
        // === ИНИЦИАЛИЗИРУЕМ СИНГЛТОНЫ ДО ЗАГРУЗКИ ===
        var _ = ProgressSystem.Instance; 
        var __ = SkillSystem.Instance;   
        var ___ = LocationSystem.Instance; 
        
        CallDeferred(nameof(LoadGame));
    }
    
    public override void _Process(double delta)
    {
        if (_dirty)
        {
            _saveTimer += delta;
            if (_saveTimer >= AutoSaveInterval)
            {
                _saveTimer = 0;
                SaveGame(isAutoSave: true);
                _dirty = false;
            }
        }
    }
    
    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest)
        {
            // Закрытие окна (крестик) — актуально только на ПК.
            GD.Print("[SaveSystem] ⚠️ Закрытие окна, экстренное сохранение...");
            SaveGame();
            GetTree().Quit();
        }
        else if (what == NotificationApplicationFocusOut || what == NotificationApplicationPaused)
        {
            // На Android/iOS таймер автосейва не спасает: когда игрок сворачивает
            // или закрывает приложение, WMCloseRequest не присылается, а ОС может
            // прибить процесс в любой момент после сворачивания — без предупреждения.
            // Поэтому сохраняем принудительно сразу при потере фокуса/уходе в фон.
            GD.Print("[SaveSystem] 📱 Приложение уходит в фон, принудительное сохранение...");
            SaveGame();
            _dirty = false;
            _saveTimer = 0;
        }
    }
    
    public void MarkDirty() => _dirty = true;



    
    public void SaveGame(bool isAutoSave = false)
    {
        GD.Print(isAutoSave ? "=== AUTO SAVE START ===" : "=== MANUAL SAVE START ===");
        
        var data = new SaveData();
        
        if (Wallet.Instance != null) data.Coins = Wallet.Instance.GetCoins();
       
        if (FossilInventory.Instance != null) data.FossilPieces = FossilInventory.Instance.GetSaveData();
        if (MuseumSystem.Instance != null) data.MuseumData = MuseumSystem.Instance.GetSaveData();
        if (InventorySystem.Instance != null) data.Inventory = InventorySystem.Instance.GetSaveData();
        if (LocationSystem.Instance != null) data.LocationData = LocationSystem.Instance.GetSaveData();
        
        // Сохранение открытых предметов и навыков ===
    
        if (SkillSystem.Instance != null)
        {
                    data.ProgressData = ProgressSystem.Instance.GetSaveData();
        // Открытые предметы читаются при загрузке из этих полей — пишем и сюда
        data.UnlockedCollections = new HashSet<string>(ProgressSystem.Instance.UnlockedCollections);
        data.UnlockedResources = new HashSet<string>(ProgressSystem.Instance.UnlockedResources);
        data.SkillLevels = SkillSystem.Instance.GetSaveData();
        data.AvailableSkillPoints = SkillSystem.Instance.GetAvailablePoints();
        }

        if (DiggingManager.Instance != null)
        {
            data.DiggingProgressByLocation = DiggingManager.Instance.GetAllSaveData();
        }

        data.QuestData = QuestSystem.Instance.GetSaveData();
        data.TutorialData = TutorialSystem.Instance.GetSaveData();

        if (isAutoSave)
        {
            data.LastSaveTimestamp = _lastSessionTimestamp;
        }
        else
        {
            data.LastSaveTimestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            _lastSessionTimestamp = data.LastSaveTimestamp;
        }
        
        var options = new JsonSerializerOptions { WriteIndented = true };
        string json = JsonSerializer.Serialize(data, options);
        
        using var file = FileAccess.Open(SavePath, FileAccess.ModeFlags.Write);
        if (file != null)
        {
            file.StoreString(json);
            GD.Print("Game saved successfully!");
        }
        else
        {
            GD.PrintErr("Failed to open save file for writing!");
        }
        
        GD.Print(isAutoSave ? "=== AUTO SAVE END ===" : "=== MANUAL SAVE END ===");
    }
    
    public void ForceSaveAndQuit()
    {
        SaveGame(isAutoSave: false);
        GetTree().Quit();
    }
    
    public void LoadGame()
    {
        GD.Print("=== LOAD GAME START ===");
        
        if (!FileAccess.FileExists(SavePath))
        {
            GD.Print("No save file found, starting new game");

            // === Стартовый подарок новому игроку: 3 билета в Канаду ===
            InventorySystem.Instance?.AddItem("ticket_canada", 3);

            // Стартовое золото: хватает на первую витрину (200) и немного сверху
            Wallet.Instance?.SetCoins(StartingCoins);

            // Новая игра — при входе в музей запустится основное обучение
            TutorialSystem.Instance.MarkNewGame();

            // Первый набор ежедневных заданий
            QuestSystem.Instance.EnsureToday();

            return;
        }
        
        using var file = FileAccess.Open(SavePath, FileAccess.ModeFlags.Read);
        if (file == null)
        {
            GD.PrintErr("Failed to open save file for reading!");
            return;
        }
        
        string json = file.GetAsText();
        
        try
        {
            var data = JsonSerializer.Deserialize<SaveData>(json);
            if (data == null)
            {
                GD.PrintErr("Save data is null!");
                return;
            }

            // Старые сохранения хранили открытые предметы только в ProgressData,
            // а загрузка читала пустые UnlockedCollections/UnlockedResources —
            // открытия терялись. Достаём их оттуда.
            data.UnlockedCollections ??= new HashSet<string>();
            data.UnlockedResources ??= new HashSet<string>();
            data.UnlockedCollections.UnionWith(SaveMigration.ReadStringSet(data.ProgressData, "UnlockedCollections"));
            data.UnlockedResources.UnionWith(SaveMigration.ReadStringSet(data.ProgressData, "UnlockedResources"));

            // Разделённые на половины части скелетов
            SaveMigration.Apply(data);
            
            if (Wallet.Instance != null) Wallet.Instance.SetCoins(data.Coins);
            if (FossilInventory.Instance != null) FossilInventory.Instance.LoadFromSaveData(data.FossilPieces);
            if (data.MuseumData != null) MuseumSystem.Instance.LoadFromSaveData(data.MuseumData);
            if (InventorySystem.Instance != null) InventorySystem.Instance.LoadFromSaveData(data.Inventory);
            if (LocationSystem.Instance != null) LocationSystem.Instance.LoadFromSaveData(data.LocationData);
            
           
            if (SkillSystem.Instance != null)
            {
                                   // === Загрузка открытых предметов ===
            GD.Print($"[SaveSystem] 📊 data.UnlockedCollections count: {data.UnlockedCollections?.Count ?? 0}");
            GD.Print($"[SaveSystem] 📊 data.UnlockedResources count: {data.UnlockedResources?.Count ?? 0}");
            
            if (ProgressSystem.Instance != null)
            {
                ProgressSystem.Instance.LoadFromSaveData(data.UnlockedCollections, data.UnlockedResources);
            }
            else
            {
                GD.PrintErr("[SaveSystem] ❌ ProgressSystem.Instance = null при загрузке!");
            }
        SkillSystem.Instance.LoadFromSaveData(data.SkillLevels, data.AvailableSkillPoints);
            }
            
            _lastSessionTimestamp = data.LastSaveTimestamp;
            GD.Print($"Loaded last session timestamp: {_lastSessionTimestamp}");

            // === Офлайн-доход: начисляем СРАЗУ, попап показывается уже постфактум ===
            if (_lastSessionTimestamp > 0)
            {
                long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                long elapsed = Math.Max(0, now - _lastSessionTimestamp);
                int offlineIncome = MuseumSystem.Instance?.CalculateOfflineIncome(elapsed) ?? 0;

                if (offlineIncome > 0)
                {
                    Wallet.Instance?.AddCoins(offlineIncome, playSound: false);
                    PendingOfflineIncomeToShow = offlineIncome;
                    GD.Print($"[SaveSystem] 💰 Офлайн-доход: +{offlineIncome} монет (прошло {elapsed} сек)");
                }
            }

       if (DiggingManager.Instance != null && data.DiggingProgressByLocation != null)
            {
                DiggingManager.Instance.LoadAllSaveData(data.DiggingProgressByLocation);
            }
            
            // === Задания и достижения ===
            // Грузим в самом конце: награда дня считается от дохода музея, а он
            // зависит от уже загруженных комнат, мебели и навыков.
            TutorialSystem.Instance.LoadFromSaveData(data.TutorialData);
            QuestSystem.Instance.LoadFromSaveData(data.QuestData);
            QuestSystem.Instance.EnsureToday();

            GD.Print("=== LOAD GAME END ===");
        }
        catch (System.Exception e)
        {
            GD.PrintErr($"Failed to load save: {e.Message}");
        }
    }
    
    public void ResetGame()
    {
        if (FileAccess.FileExists(SavePath))
        {
            DirAccess.RemoveAbsolute(SavePath);
        }
        GD.Print("Save file deleted");
    }

    public long GetLastSaveTimestamp() => _lastSessionTimestamp;
}