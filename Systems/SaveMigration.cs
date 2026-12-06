using Godot;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

/// <summary>
/// Перевод старых сохранений на новые id частей скелетов.
///
/// Когда часть делят на две (тело → перед + зад, хвост → начало + конец),
/// у игрока в сохранении остаётся старый id, которого в GameData больше нет.
/// Здесь он заменяется обеими новыми частями: одна старая часть в инвентаре
/// превращается в две новые (игрок ничего не теряет), открытая в коллекции
/// часть открывает обе половины, а кость, ещё лежащая в земле на раскопках,
/// становится одной из половин.
///
/// Вызывается из SaveSystem.LoadGame() сразу после чтения файла. Повторный
/// запуск ничего не меняет — старых id в сохранении уже нет.
/// </summary>
public static class SaveMigration
{
    private static readonly Dictionary<string, string[]> SplitParts = new()
    {
        ["allosaurus_body"] = new[] { "allosaurus_body_front", "allosaurus_body_back" },
        ["allosaurus_tail"] = new[] { "allosaurus_tail_front", "allosaurus_tail_back" },
        ["stegosaurus_body"] = new[] { "stegosaurus_body_front", "stegosaurus_body_back" },
        ["plesiosaurus_body"] = new[] { "plesiosaurus_body_front", "plesiosaurus_body_back" },
    };

    public static void Apply(SaveData data)
    {
        if (data == null) return;
        int changes = 0;

        // Инвентарь: N старых → по N каждой новой
        if (data.Inventory != null)
        {
            foreach (var (oldId, newIds) in SplitParts)
            {
                if (!data.Inventory.TryGetValue(oldId, out int amount)) continue;
                data.Inventory.Remove(oldId);
                foreach (var id in newIds)
                    data.Inventory[id] = (data.Inventory.TryGetValue(id, out int have) ? have : 0) + amount;
                changes++;
            }
        }

        // Открытые предметы (книга коллекций, метка NEW)
        changes += ReplaceInSet(data.UnlockedResources);

        // Предметы в витринах музея
        if (data.MuseumData?.Rooms != null)
        {
            foreach (var room in data.MuseumData.Rooms)
            foreach (var placed in room.Furniture ?? new List<PlacedFurnitureSaveData>())
            {
                var items = placed.FurnitureSaveData?.DisplayCaseItems;
                if (items == null) continue;
                for (int i = items.Count - 1; i >= 0; i--)
                {
                    if (!SplitParts.TryGetValue(items[i].ResourceId, out var newIds)) continue;
                    int amount = items[i].Amount;
                    items.RemoveAt(i);
                    foreach (var id in newIds) items.Insert(i, new FoundItem(id, amount));
                    changes++;
                }
            }
        }

        // Кости в земле на незаконченных раскопках: половина выбирается по координатам
        if (data.DiggingProgressByLocation != null)
        {
            foreach (var location in data.DiggingProgressByLocation.Values)
            foreach (var tile in location.Values)
            {
                if (tile == null || string.IsNullOrEmpty(tile.LootResourceId)) continue;
                if (!SplitParts.TryGetValue(tile.LootResourceId, out var newIds)) continue;
                tile.LootResourceId = newIds[Mathf.Abs(tile.X + tile.Y) % newIds.Length];
                changes++;
            }
        }

        if (changes > 0)
            GD.Print($"[SaveMigration] 🔧 Старые части скелетов заменены новыми ({changes} мест)");
    }

    private static int ReplaceInSet(HashSet<string> set)
    {
        if (set == null) return 0;
        int changes = 0;
        foreach (var (oldId, newIds) in SplitParts)
        {
            if (!set.Remove(oldId)) continue;
            foreach (var id in newIds) set.Add(id);
            changes++;
        }
        return changes;
    }

    /// <summary>
    /// Список строк из ProgressData (там лежат List&lt;string&gt;, а после чтения
    /// JSON — JsonElement). Пустой набор, если ключа нет.
    /// </summary>
    public static HashSet<string> ReadStringSet(Dictionary<string, object> dict, string key)
    {
        var result = new HashSet<string>();
        if (dict == null || !dict.TryGetValue(key, out var value) || value == null) return result;

        if (value is JsonElement element && element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
                if (item.ValueKind == JsonValueKind.String) result.Add(item.GetString());
        }
        else if (value is IEnumerable<string> list)
        {
            foreach (var s in list) result.Add(s);
        }
        return result;
    }
}
