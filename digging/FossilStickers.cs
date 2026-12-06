using Godot;
using System.Collections.Generic;

/// <summary>
/// Наклейки "кость в земле" для плиток с ещё не извлечённой костью.
///
///   res://assets/museum/items/&lt;коллекция&gt;/dig/&lt;часть&gt;.png  или  &lt;часть&gt;_&lt;n&gt;.png
///       своя наклейка части — уже в цветах земли той локации, где этот динозавр;
///       вариантов _1, _2… может быть несколько — выбирается по координатам плитки;
///   res://assets/tiles/[&lt;набор&gt;/]fossils/&lt;вид&gt;_&lt;n&gt;.png
///       общие наклейки (skull_1, body_1, body_2, tail_1…) рядом с тайлами набора;
///       луг — прямо в res://assets/tiles/fossils/, как и сами тайлы луга.
///
/// Вид части: skull, body (body, body_front, body_back), tail (tail, tail_front, tail_back).
/// Если своей наклейки нет, берётся общая того же вида (вариант — по координатам
/// плитки); у набора без своих общих наклеек — луговые. Нет и их — null, и
/// плитка показывает кость по-старому.
/// </summary>
public static class FossilStickers
{
    private const string TilesRoot = "res://assets/tiles/";
    private static readonly Dictionary<string, int> _defaultCounts = new();

    public static string Find(string resourceId, string tileSet, int hash)
    {
        if (GameData.GetResource(resourceId) is not FossilDefinition fossil) return null;
        if (fossil.Type != ResourceType.Bone || string.IsNullOrEmpty(fossil.CollectionId)) return null;

        string part = fossil.Id.Substring(fossil.CollectionId.Length + 1);

        string ownFolder = $"res://assets/museum/items/{fossil.CollectionId}/dig/";
        int ownCount = Count(ownFolder, part);
        if (ownCount > 0) return $"{ownFolder}{part}_{1 + (int)((uint)hash % (uint)ownCount)}.png";
        string own = $"{ownFolder}{part}.png";
        if (ResourceLoader.Exists(own)) return own;

        string kind = part.StartsWith("skull") ? "skull" : part.StartsWith("tail") ? "tail" : "body";
        string folder = DefaultFolder(tileSet, kind);
        if (folder == null) return null;
        int count = _defaultCounts[folder + kind];
        int n = 1 + (int)((uint)hash % (uint)count);
        return $"{folder}{kind}_{n}.png";
    }

    /// <summary>Папка общих наклеек: своего набора тайлов, а если там их нет — луга.</summary>
    private static string DefaultFolder(string tileSet, string kind)
    {
        if (!string.IsNullOrEmpty(tileSet))
        {
            string own = $"{TilesRoot}{tileSet}/fossils/";
            if (Count(own, kind) > 0) return own;
        }
        string meadow = $"{TilesRoot}fossils/";
        return Count(meadow, kind) > 0 ? meadow : null;
    }

    private static int Count(string folder, string kind)
    {
        string key = folder + kind;
        if (_defaultCounts.TryGetValue(key, out int c)) return c;
        c = 0;
        while (ResourceLoader.Exists($"{folder}{kind}_{c + 1}.png")) c++;
        _defaultCounts[key] = c;
        return c;
    }
}
