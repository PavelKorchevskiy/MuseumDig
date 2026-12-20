using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>Сохраняемое состояние окаменелостей из осколков.</summary>
public class FossilExhibitSaveData
{
    /// <summary>Сколько осколков каждой окаменелости найдено за всё время (порядок картинок осколков).</summary>
    public Dictionary<string, int> ShardsFound { get; set; } = new();

    /// <summary>
    /// Откуда привезены лежащие на складе конкреции (по типу конкреции — очередь id локаций).
    /// Склад хранит только количество, а содержимое конкреции зависит от места находки.
    /// </summary>
    public Dictionary<string, List<string>> ConcretionOrigins { get; set; } = new();
}

/// <summary>
/// Окаменелости, которые собираются из осколков: учёт найденных осколков,
/// происхождение конкреций, сборка/дополнение/разборка экспонатов в зале.
/// </summary>
public static class FossilExhibitSystem
{
    // Анимация «сборки» (assets/museum/items/fossils/assemble_dust.png): 5×4 кадров по 128, из них 17 заняты
    public const string DustSheetPath = FossilExhibitDefinition.AssetsRoot + "/assemble_dust.png";
    public const int DustFrameSize = 128;
    public const int DustColumns = 5;
    public const int DustFrameCount = 17;
    public const float DustFps = 24f;
    public const int DustCycles = 3;   // анимация не цикличная: прокручиваем вперёд-назад 3 раза

    /// <summary>Длительность всей анимации дополнения (вперёд + назад, DustCycles раз).</summary>
    public static float DustDuration => (DustCycles * 2 * (DustFrameCount - 1) + 1) / DustFps;

    // Шанс, что в конкреции из локации с окаменелостью окажется её осколок
    private const float ShardChanceCommon = 0.35f;
    private const float ShardChanceRare = 0.6f;

    private static FossilExhibitSaveData _data = new();

    /// <summary>InstanceId экспонатов, у которых сейчас идёт анимация дополнения.</summary>
    private static readonly HashSet<string> _animating = new();

    private static SpriteFrames _dustFrames;

    // ===== СОХРАНЕНИЕ =====

    public static FossilExhibitSaveData GetSaveData() => _data;

    public static void LoadFromSaveData(FossilExhibitSaveData data)
    {
        _data = data ?? new FossilExhibitSaveData();
        _data.ShardsFound ??= new Dictionary<string, int>();
        _data.ConcretionOrigins ??= new Dictionary<string, List<string>>();
        _animating.Clear();
    }

    // ===== ОСКОЛКИ =====

    public static int GetShardsFound(string exhibitId) =>
        _data.ShardsFound.TryGetValue(exhibitId, out int n) ? n : 0;

    /// <summary>Осколков на складе.</summary>
    public static int GetShardsInStorage(FossilExhibitDefinition def) =>
        def == null ? 0 : InventorySystem.Instance?.GetTotalAmount(def.ShardId) ?? 0;

    /// <summary>
    /// Кладёт найденный осколок на склад и возвращает номер его картинки (1..TotalShards):
    /// осколки идут по порядку, начиная с нижнего левого на картинке-«куче».
    /// </summary>
    public static int AddFoundShard(FossilExhibitDefinition def)
    {
        int found = GetShardsFound(def.Id);
        _data.ShardsFound[def.Id] = found + 1;
        InventorySystem.Instance.AddItem(def.ShardId, 1);
        SaveSystem.Instance?.MarkDirty();
        return found % Mathf.Max(1, def.TotalShards) + 1;
    }

    // ===== КОНКРЕЦИИ =====

    /// <summary>Вызывается, когда конкреция с раскопок попала на склад.</summary>
    public static void RecordConcretionOrigin(string concretionId, string locationId, int amount)
    {
        if (string.IsNullOrEmpty(concretionId) || amount <= 0) return;
        if (!_data.ConcretionOrigins.TryGetValue(concretionId, out var list))
        {
            list = new List<string>();
            _data.ConcretionOrigins[concretionId] = list;
        }
        for (int i = 0; i < amount; i++) list.Add(locationId ?? "");
        SaveSystem.Instance?.MarkDirty();
    }

    /// <summary>
    /// Забирает локацию для раскалываемой конкреции. Вызывать ДО списания конкреции со склада.
    /// Лишние записи (конкреции продавали) отбрасываются — самые старые.
    /// </summary>
    public static string TakeConcretionOrigin(string concretionId)
    {
        if (!_data.ConcretionOrigins.TryGetValue(concretionId, out var list) || list.Count == 0) return "";
        int owned = InventorySystem.Instance?.GetTotalAmount(concretionId) ?? 0;
        while (list.Count > Math.Max(owned, 1)) list.RemoveAt(0);
        string origin = list[0];
        list.RemoveAt(0);
        return origin;
    }

    /// <summary>Осколок, который окажется в конкреции из этой локации (null — обычное содержимое).</summary>
    public static FossilExhibitDefinition RollShardFor(ConcretionDefinition concretion, string originLocationId)
    {
        var def = GameData.GetFossilExhibitForLocation(originLocationId);
        if (def == null) return null;
        float chance = concretion != null && concretion.Rarity >= Rarity.Rare ? ShardChanceRare : ShardChanceCommon;
        if (DevMode.Instance.Enabled && DevMode.Instance.HighDropChance) chance = 0.9f; // для проверки
        return GD.Randf() < chance ? def : null;
    }

    // ===== ЭКСПОНАТ В ЗАЛЕ =====

    public static bool CanAssembleFromStorage(FossilExhibitDefinition def) =>
        def != null && GetShardsInStorage(def) >= def.ShardsPerStage;

    public static bool CanUpgrade(PlacedFurniture placed)
    {
        if (placed?.Furniture is not FossilExhibit exhibit) return false;
        var def = exhibit.Definition;
        return def != null && !exhibit.IsComplete && !IsAnimating(placed)
               && GetShardsInStorage(def) >= def.ShardsPerStage;
    }

    public static bool IsAnimating(PlacedFurniture placed) =>
        placed != null && _animating.Contains(placed.InstanceId);

    /// <summary>Какую стадию рисовать: во время анимации — ещё старую.</summary>
    public static int GetDisplayStage(PlacedFurniture placed)
    {
        if (placed?.Furniture is not FossilExhibit exhibit) return 1;
        return IsAnimating(placed) ? Math.Max(1, exhibit.Stage - 1) : exhibit.Stage;
    }

    /// <summary>
    /// «Дополнить»: списывает осколки и сразу сохраняет новую стадию (чтобы выход из игры
    /// во время анимации ничего не терял), а показывает её только после анимации.
    /// </summary>
    public static bool Upgrade(PlacedFurniture placed, SceneTree tree)
    {
        if (!CanUpgrade(placed)) return false;
        var exhibit = (FossilExhibit)placed.Furniture;
        var def = exhibit.Definition;

        InventorySystem.Instance.RemoveItem(def.ShardId, def.ShardsPerStage);
        exhibit.Stage = Math.Min(def.Stages, exhibit.Stage + 1);
        _animating.Add(placed.InstanceId);
        SaveSystem.Instance?.MarkDirty();
        AudioManager.Instance?.Play("pickaxe");

        string instanceId = placed.InstanceId;
        tree.CreateTimer(DustDuration).Timeout += () =>
        {
            _animating.Remove(instanceId);
            AudioManager.Instance?.Play("confirm");
            (tree.CurrentScene as Museum)?.RefreshRoomView();
        };

        (tree.CurrentScene as Museum)?.RefreshRoomView();
        return true;
    }

    /// <summary>«Разобрать»: все осколки экспоната возвращаются на склад.</summary>
    public static void Disassemble(Room room, PlacedFurniture placed)
    {
        if (room == null || placed?.Furniture is not FossilExhibit exhibit) return;
        var def = exhibit.Definition;
        if (def != null)
        {
            InventorySystem.Instance.AddItem(def.ShardId, exhibit.Stage * def.ShardsPerStage);
        }
        _animating.Remove(placed.InstanceId);
        room.RemoveFurniture(placed);
        SaveSystem.Instance?.MarkDirty();
    }

    // ===== АНИМАЦИЯ =====

    /// <summary>
    /// Кадры анимации пыли одним непрерывным проходом: вперёд-назад DustCycles раз
    /// (последний кадр каждого прохода не повторяем, чтобы не было «залипания»).
    /// </summary>
    public static SpriteFrames GetDustFrames()
    {
        if (_dustFrames != null) return _dustFrames;
        _dustFrames = new SpriteFrames();
        if (_dustFrames.HasAnimation("default")) _dustFrames.RemoveAnimation("default");
        _dustFrames.AddAnimation("dust");
        _dustFrames.SetAnimationLoop("dust", false);
        _dustFrames.SetAnimationSpeed("dust", DustFps);

        if (!ResourceLoader.Exists(DustSheetPath))
        {
            GD.PrintErr($"[FossilExhibit] Нет анимации {DustSheetPath}");
            return _dustFrames;
        }
        var sheet = GD.Load<Texture2D>(DustSheetPath);
        var frames = new List<AtlasTexture>();
        for (int i = 0; i < DustFrameCount; i++)
        {
            frames.Add(new AtlasTexture
            {
                Atlas = sheet,
                Region = new Rect2((i % DustColumns) * DustFrameSize, (i / DustColumns) * DustFrameSize,
                                   DustFrameSize, DustFrameSize)
            });
        }

        var order = new List<int>();
        for (int c = 0; c < DustCycles; c++)
        {
            for (int i = 0; i < DustFrameCount - 1; i++) order.Add(i);          // вперёд 0..15
            for (int i = DustFrameCount - 1; i > 0; i--) order.Add(i);          // назад 16..1
        }
        order.Add(0);
        foreach (int i in order) _dustFrames.AddFrame("dust", frames[i]);
        return _dustFrames;
    }

    // ===== ОБУЧЕНИЕ =====

    public static bool AnyShardFound(string exhibitId) => GetShardsFound(exhibitId) > 0;

    /// <summary>Есть ли такой экспонат хоть где-то в зале.</summary>
    public static bool IsPlacedAnywhere(string exhibitId) =>
        MuseumLayout.Instance?.Rooms.Any(r => r.PlacedFurnitureList.Any(p =>
            p.Furniture is FossilExhibit f && f.ExhibitId == exhibitId)) ?? false;
}
