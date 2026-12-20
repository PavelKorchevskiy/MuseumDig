using Godot;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// Что лежит в плитке раскопок.
///
/// Баланс (одинаковый для всех локаций):
///   • находка — в каждой пятой плитке: плитки идут «пачками» по 5, и в каждой
///     пачке ровно одна плитка с находкой (какая именно — случайно);
///   • из находок: 25 % — конкреции (из них пятая часть, т.е. 5 % от всех, — редкие),
///     15 % — ценности (золото, камни, янтарь, яйца и прочее не-костяное из таблицы
///     локации; между собой — в пропорции чисел DropChance из таблицы),
///     60 % — кости, все части всех динозавров локации поровну.
/// Таблица LootTable локации задаёт только, ЧТО там можно найти.
///
/// Режим разработчика с high_drop_chance: находка в каждой плитке.
/// </summary>
public static class LootRoller
{
    public const int FindingEveryNTiles = 5;
    public const float ConcretionShare = 0.25f;
    public const float RareConcretionShareOfConcretions = 0.2f;
    public const float ValuablesShare = 0.15f;
    // Остальное (60 %) — кости

    // «Пачки» по 5 плиток для каждой локации: ровно одна находка на пачку
    private static readonly Dictionary<string, Queue<bool>> _bags = new();

    /// <summary>Есть ли в очередной плитке находка.</summary>
    public static bool NextTileHasFinding(string locationId)
    {
        if (DevMode.Instance.HighDropChance) return true;

        if (!_bags.TryGetValue(locationId, out var bag) || bag.Count == 0)
        {
            var slots = new List<bool>();
            for (int i = 0; i < FindingEveryNTiles; i++) slots.Add(i == 0);
            // Перемешиваем (Фишер — Йетс)
            for (int i = slots.Count - 1; i > 0; i--)
            {
                int j = (int)(GD.Randi() % (uint)(i + 1));
                (slots[i], slots[j]) = (slots[j], slots[i]);
            }
            bag = new Queue<bool>(slots);
            _bags[locationId] = bag;
        }
        return bag.Dequeue();
    }

    /// <summary>Какая находка выпала (id ресурса), или null, если в таблице локации ничего нет.</summary>
    public static ResourceDefinition PickFinding(LocationDefinition location)
    {
        var bones = new List<ResourceDefinition>();
        var valuables = new List<LootEntry>();
        ResourceDefinition common = null, rare = null;

        foreach (var entry in location.LootTable)
        {
            var res = entry.Resource;
            if (res == null) continue;
            if (res is ConcretionDefinition)
            {
                if (res.Rarity >= Rarity.Rare) rare ??= res;
                else common ??= res;
            }
            else if (res is FossilDefinition fossil && fossil.Type == ResourceType.Bone)
            {
                bones.Add(res);
            }
            else
            {
                valuables.Add(entry);
            }
        }

        // Доли категорий; если категории на локации нет, её доля делится между остальными
        float concretionW = (common != null || rare != null) ? ConcretionShare : 0f;
        float valuablesW = valuables.Count > 0 ? ValuablesShare : 0f;
        float bonesW = bones.Count > 0 ? 1f - ConcretionShare - ValuablesShare : 0f;
        float total = concretionW + valuablesW + bonesW;
        if (total <= 0f) return null;

        float roll = GD.Randf() * total;

        if (roll < concretionW)
        {
            if (common == null) return rare;
            if (rare == null) return common;
            return GD.Randf() < RareConcretionShareOfConcretions ? rare : common;
        }
        roll -= concretionW;

        if (roll < valuablesW)
        {
            float sum = valuables.Sum(v => Mathf.Max(v.DropChance, 0.0001f));
            float r = GD.Randf() * sum;
            foreach (var v in valuables)
            {
                r -= Mathf.Max(v.DropChance, 0.0001f);
                if (r <= 0f) return v.Resource;
            }
            return valuables[valuables.Count - 1].Resource;
        }

        // Кости — все части поровну
        return bones[(int)(GD.Randi() % (uint)bones.Count)];
    }
}
