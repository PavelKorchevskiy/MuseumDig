using Godot;
using System;
using System.Collections.Generic;
using System.Text.Json;

/// <summary>
/// Сохранение игры.
///
/// Как это устроено :
///  • Атомарная запись: новое сохранение пишется во временный файл save.json.tmp,
///    читается обратно и проверяется, и только потом подменяет save.json.
///    Сбой посреди записи (разрядился телефон, ОС убила процесс) не портит основной файл.
///  • Контрольная сумма: первая строка файла — заголовок с версией формата и SHA-256
///    содержимого. Обрезанный или испорченный файл распознаётся при загрузке.
///  • Резервные копии: save.prev.json — сохранение перед последним (секунды назад);
///    backups/save.bak1..3.json — снимки, обновляемые не чаще раза в 15 минут
///    (примерно последние 45 минут игры).
///  • Загрузка по цепочке: save.json → save.json.tmp → save.prev.json → bak1 → bak2 → bak3.
///    Берётся первый целый файл; игроку показывается, что прогресс восстановлен из копии.
///  • Ничего не удаляется молча: испорченные файлы перекладываются в user://corrupt/.
///  • Сохранение от более новой версии игры не загружается и не перезаписывается.
/// </summary>
public partial class SaveSystem : Node
{
    public static SaveSystem Instance { get; private set; }

    // ===== ФАЙЛЫ =====
    private const string SavePath = "user://save.json";
    private const string TempPath = "user://save.json.tmp";
    private const string PrevPath = "user://save.prev.json";
    private const string BackupDir = "user://backups";
    private const string CorruptDir = "user://corrupt";
    private static readonly string[] BackupPaths =
    {
        BackupDir + "/save.bak1.json",   // самый свежий снимок
        BackupDir + "/save.bak2.json",
        BackupDir + "/save.bak3.json",   // самый старый
    };
    private const long BackupIntervalSeconds = 15 * 60;
    private const int MaxCorruptFiles = 10;

    // ===== ФОРМАТ =====
    /// <summary>Первая строка файла: "#MUSEUMSAVE &lt;версия&gt; &lt;sha256&gt;", дальше — JSON.</summary>
    private const string HeaderTag = "#MUSEUMSAVE";

    /// <summary>
    /// Версия формата данных. Увеличивайте, когда меняете SaveData так, что старым
    /// сохранениям нужна миграция (SaveMigration). 0 — сохранения до этой системы.
    /// </summary>
    public const int CurrentSaveVersion = 1;

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private const int StartingCoins = 300;

    private bool _dirty = false;
    private double _saveTimer = 0;
    private const double AutoSaveInterval = 5.0;
    private long _lastSessionTimestamp = 0;

    /// <summary>save.json прочитан или записан нами и целый — его можно класть в резервные копии.</summary>
    private bool _mainKnownGood = false;

    /// <summary>Сохранение от более новой версии игры: писать нельзя, чтобы его не затереть.</summary>
    private bool _savingBlocked = false;

    private string _pendingNotice;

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

    /// <summary>Сообщение игроку о восстановлении из копии (или null). Показывается один раз.</summary>
    public string ConsumeSaveNotice()
    {
        string notice = _pendingNotice;
        _pendingNotice = null;
        return notice;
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
                // Если запись не удалась (нет места и т.п.), флаг остаётся — попробуем снова
                if (SaveGame(isAutoSave: true)) _dirty = false;
            }
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest)
        {
            // Закрытие окна (крестик) — актуально только на ПК.
            GD.Print("[SaveSystem] Закрытие окна, сохранение...");
            SaveGame();
            GetTree().Quit();
        }
        else if (what == NotificationApplicationFocusOut || what == NotificationApplicationPaused)
        {
            // На Android/iOS ОС может убить свёрнутое приложение без предупреждения,
            // поэтому сохраняем сразу при уходе в фон.
            GD.Print("[SaveSystem] Приложение уходит в фон, сохранение...");
            if (SaveGame())
            {
                _dirty = false;
                _saveTimer = 0;
            }
        }
    }

    public void MarkDirty() => _dirty = true;

    // =====================================================================
    // СОХРАНЕНИЕ
    // =====================================================================

    /// <summary>Сохраняет игру. Возвращает false, если записать не удалось (старые файлы целы).</summary>
    public bool SaveGame(bool isAutoSave = false)
    {
        if (_savingBlocked)
        {
            GD.PrintErr("[SaveSystem] Сохранение отключено: файл создан более новой версией игры");
            return false;
        }

        SaveData data;
        try
        {
            data = CollectSaveData(isAutoSave);
        }
        catch (Exception e)
        {
            GD.PrintErr($"[SaveSystem] Не удалось собрать данные для сохранения: {e}");
            return false;
        }

        string json = JsonSerializer.Serialize(data, JsonOptions);
        string content = $"{HeaderTag} {CurrentSaveVersion} {json.Sha256Text()}\n{json}";

        // 1. Пишем во временный файл
        using (var file = FileAccess.Open(TempPath, FileAccess.ModeFlags.Write))
        {
            if (file == null)
            {
                GD.PrintErr($"[SaveSystem] Не открыть {TempPath} для записи: {FileAccess.GetOpenError()}");
                return false;
            }
            file.StoreString(content);
            file.Flush();
            if (file.GetError() != Error.Ok)
            {
                GD.PrintErr($"[SaveSystem] Ошибка записи {TempPath}: {file.GetError()}");
                return false;
            }
        }

        // 2. Читаем обратно и проверяем: так ловится нехватка места и обрезанная запись
        if (!TryReadSave(TempPath, out _, out string reason))
        {
            GD.PrintErr($"[SaveSystem] Проверка записанного файла не прошла ({reason}), основной файл не тронут");
            return false;
        }

        // 3. Текущий save.json уходит в резервные копии (если он целый)
        if (FileAccess.FileExists(SavePath))
        {
            if (_mainKnownGood)
            {
                RotateBackupsIfDue();
                ReplaceFile(SavePath, PrevPath);
            }
            else
            {
                // Испорченный основной файл в копии не кладём (при загрузке он уже отложен в corrupt/)
                DirAccess.RemoveAbsolute(SavePath);
            }
        }

        // 4. Проверенный временный файл становится основным
        var err = DirAccess.RenameAbsolute(TempPath, SavePath);
        if (err != Error.Ok)
        {
            GD.PrintErr($"[SaveSystem] Не удалось переименовать {TempPath} → {SavePath}: {err}");
            return false;
        }

        _mainKnownGood = true;
        return true;
    }

    private SaveData CollectSaveData(bool isAutoSave)
    {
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
        data.FossilExhibits = FossilExhibitSystem.GetSaveData();

        if (isAutoSave)
        {
            data.LastSaveTimestamp = _lastSessionTimestamp;
        }
        else
        {
            data.LastSaveTimestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            _lastSessionTimestamp = data.LastSaveTimestamp;
        }

        data.SaveVersion = CurrentSaveVersion;
        data.GameVersion = ProjectSettings.GetSetting("application/config/version").AsString();
        return data;
    }

    public void ForceSaveAndQuit()
    {
        SaveGame(isAutoSave: false);
        GetTree().Quit();
    }

    /// <summary>Раз в BackupIntervalSeconds сдвигает снимки bak1→bak2→bak3 и кладёт текущий save.json в bak1.</summary>
    private void RotateBackupsIfDue()
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (FileAccess.FileExists(BackupPaths[0]))
        {
            long age = now - (long)FileAccess.GetModifiedTime(BackupPaths[0]);
            if (age >= 0 && age < BackupIntervalSeconds) return;
        }

        DirAccess.MakeDirRecursiveAbsolute(BackupDir);
        for (int i = BackupPaths.Length - 1; i > 0; i--)
        {
            if (FileAccess.FileExists(BackupPaths[i - 1])) ReplaceFile(BackupPaths[i - 1], BackupPaths[i]);
        }
        var err = DirAccess.CopyAbsolute(SavePath, BackupPaths[0]);
        if (err != Error.Ok) GD.PrintErr($"[SaveSystem] Не удалось сделать резервную копию: {err}");
        else GD.Print("[SaveSystem] Резервная копия обновлена");
    }

    /// <summary>Переименование с заменой: целевой файл удаляется, если есть.</summary>
    private static void ReplaceFile(string from, string to)
    {
        if (FileAccess.FileExists(to)) DirAccess.RemoveAbsolute(to);
        var err = DirAccess.RenameAbsolute(from, to);
        if (err != Error.Ok) GD.PrintErr($"[SaveSystem] Не удалось переименовать {from} → {to}: {err}");
    }

    // =====================================================================
    // ЧТЕНИЕ И ПРОВЕРКА
    // =====================================================================

    /// <summary>Читает файл сохранения и проверяет его целостность. Ничего не применяет к игре.</summary>
    private static bool TryReadSave(string path, out SaveData data, out string reason)
    {
        data = null;
        reason = "";

        if (!FileAccess.FileExists(path)) { reason = "нет файла"; return false; }

        string text = FileAccess.GetFileAsString(path);
        if (string.IsNullOrWhiteSpace(text)) { reason = "пустой файл"; return false; }

        string json;
        if (text.StartsWith(HeaderTag))
        {
            int newline = text.IndexOf('\n');
            if (newline < 0) { reason = "нет данных после заголовка"; return false; }

            string[] header = text.Substring(0, newline).Trim().Split(' ');
            if (header.Length < 3) { reason = "повреждён заголовок"; return false; }

            json = text.Substring(newline + 1);
            if (json.Sha256Text() != header[2]) { reason = "не совпала контрольная сумма"; return false; }
        }
        else if (text.TrimStart().StartsWith("{"))
        {
            json = text; // сохранение старого формата, без заголовка
        }
        else
        {
            reason = "неизвестный формат"; return false;
        }

        try
        {
            data = JsonSerializer.Deserialize<SaveData>(json, JsonOptions);
        }
        catch (Exception e)
        {
            reason = "JSON не читается: " + e.Message;
            return false;
        }

        if (data == null) { reason = "пустые данные"; return false; }
        if (data.Coins < 0) { reason = "отрицательные монеты"; return false; }
        return true;
    }

    // =====================================================================
    // ЗАГРУЗКА
    // =====================================================================

    public void LoadGame()
    {
        GD.Print("=== LOAD GAME START ===");

        var candidates = new List<string> { SavePath, TempPath, PrevPath };
        candidates.AddRange(BackupPaths);

        bool anyFile = false;
        foreach (var path in candidates)
        {
            if (FileAccess.FileExists(path)) { anyFile = true; break; }
        }

        if (!anyFile)
        {
            GD.Print("[SaveSystem] Сохранений нет — новая игра");
            StartNewGame();
            return;
        }

        foreach (var path in candidates)
        {
            if (!FileAccess.FileExists(path)) continue;

            if (!TryReadSave(path, out var data, out string reason))
            {
                GD.PrintErr($"[SaveSystem] {path} не подходит: {reason}");
                Quarantine(path);
                continue;
            }

            // Сохранение от более новой версии игры: не трогаем, чтобы не потерять данные
            if (data.SaveVersion > CurrentSaveVersion)
            {
                GD.PrintErr($"[SaveSystem] {path}: версия {data.SaveVersion} новее поддерживаемой {CurrentSaveVersion}");
                _savingBlocked = true;
                _pendingNotice = LocalizationManager.Tr("ui.save.newer_version");
                return;
            }

            try
            {
                ApplySaveData(data);
            }
            catch (Exception e)
            {
                GD.PrintErr($"[SaveSystem] Ошибка при применении {path}: {e}");
                Quarantine(path);
                continue;
            }

            if (path == SavePath)
            {
                _mainKnownGood = true;
            }
            else
            {
                // Основной файл битый или пропал: восстановились из копии
                GD.Print($"[SaveSystem] Загружено из резервной копии {path}");
                _mainKnownGood = false;
                if (path != TempPath) // .tmp — это просто недописанное переименование, прогресс не потерян
                {
                    var saved = DateTimeOffset.FromUnixTimeSeconds((long)FileAccess.GetModifiedTime(path)).ToLocalTime();
                    _pendingNotice = string.Format(LocalizationManager.Tr("ui.save.recovered"),
                        saved.ToString("dd.MM.yyyy HH:mm"));
                }
                MarkDirty(); // через несколько секунд появится новый целый save.json
            }

            GD.Print("=== LOAD GAME END ===");
            return;
        }

        // Ни один файл не читается. Всё уже отложено в user://corrupt/, начинаем заново
        GD.PrintErr("[SaveSystem] Ни одно сохранение не удалось прочитать — новая игра");
        foreach (var path in new[] { SavePath, TempPath, PrevPath })
        {
            if (FileAccess.FileExists(path)) DirAccess.RemoveAbsolute(path);
        }
        _pendingNotice = LocalizationManager.Tr("ui.save.lost");
        StartNewGame();
    }

    private void StartNewGame()
    {
        // === Стартовый подарок новому игроку: 3 билета в Канаду ===
        InventorySystem.Instance?.AddItem("ticket_canada", 3);

        // Стартовое золото: хватает на первую витрину (200) и немного сверху
        Wallet.Instance?.SetCoins(StartingCoins);

        // Новая игра — при входе в музей запустится основное обучение
        TutorialSystem.Instance.MarkNewGame();

        // Первый набор ежедневных заданий
        QuestSystem.Instance.EnsureToday();
    }

    private void ApplySaveData(SaveData data)
    {
        // Старые сохранения хранили открытые предметы только в ProgressData,
        // а загрузка читала пустые UnlockedCollections/UnlockedResources —
        // открытия терялись. Достаём их оттуда.
        data.UnlockedCollections ??= new HashSet<string>();
        data.UnlockedResources ??= new HashSet<string>();
        data.UnlockedCollections.UnionWith(SaveMigration.ReadStringSet(data.ProgressData, "UnlockedCollections"));
        data.UnlockedResources.UnionWith(SaveMigration.ReadStringSet(data.ProgressData, "UnlockedResources"));

        // Разделённые на половины части скелетов
        SaveMigration.Apply(data);

        FossilExhibitSystem.LoadFromSaveData(data.FossilExhibits);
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
    }

    /// <summary>Копирует испорченный файл в user://corrupt/ (для разбора), старые копии подчищает.</summary>
    private static void Quarantine(string path)
    {
        if (!FileAccess.FileExists(path)) return;
        DirAccess.MakeDirRecursiveAbsolute(CorruptDir);

        string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        string name = path.GetFile();
        var err = DirAccess.CopyAbsolute(path, $"{CorruptDir}/{stamp}_{name}");
        if (err != Error.Ok) GD.PrintErr($"[SaveSystem] Не удалось отложить {path}: {err}");

        // Храним только последние MaxCorruptFiles файлов
        var files = DirAccess.GetFilesAt(CorruptDir);
        if (files.Length > MaxCorruptFiles)
        {
            Array.Sort(files, StringComparer.Ordinal); // имена начинаются с даты — сортировка по времени
            for (int i = 0; i < files.Length - MaxCorruptFiles; i++)
                DirAccess.RemoveAbsolute($"{CorruptDir}/{files[i]}");
        }
    }

    /// <summary>Сброс прогресса: удаляет сохранение и все резервные копии.</summary>
    public void ResetGame()
    {
        foreach (var path in new[] { SavePath, TempPath, PrevPath })
        {
            if (FileAccess.FileExists(path)) DirAccess.RemoveAbsolute(path);
        }
        foreach (var path in BackupPaths)
        {
            if (FileAccess.FileExists(path)) DirAccess.RemoveAbsolute(path);
        }
        _mainKnownGood = false;
        _savingBlocked = false;
        FossilExhibitSystem.LoadFromSaveData(null);
        GD.Print("Save files deleted");
    }

    public long GetLastSaveTimestamp() => _lastSessionTimestamp;
}
