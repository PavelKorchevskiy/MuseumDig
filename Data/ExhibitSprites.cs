using Godot;
using System.Collections.Generic;

/// <summary>
/// Картинки находок для витрин: assets/museum/items/common/&lt;id&gt;/1.png, 2.png, …
/// (или один файл common/&lt;id&gt;.png). Количество вариантов считается по файлам —
/// чтобы добавить новую картинку, достаточно положить 3.png рядом.
/// </summary>
public static class ExhibitSprites
{
    private const string Root = "res://assets/museum/items/common";
    private const int MaxVariants = 32;

    private static readonly Dictionary<string, int> _counts = new();

    /// <summary>Сколько картинок у находки (0 — нет ни одной).</summary>
    public static int CountVariants(string resourceId)
    {
        if (_counts.TryGetValue(resourceId, out int cached)) return cached;

        int count = 0;
        while (count < MaxVariants && ResourceLoader.Exists($"{Root}/{resourceId}/{count + 1}.png")) count++;
        if (count == 0 && ResourceLoader.Exists($"{Root}/{resourceId}.png")) count = 1;

        _counts[resourceId] = count;
        return count;
    }

    /// <summary>Путь к картинке варианта (1..N; 0 или вне диапазона — первая). null, если картинок нет.</summary>
    public static string GetPath(string resourceId, int variant)
    {
        int count = CountVariants(resourceId);
        if (count == 0) return null;

        string folderFirst = $"{Root}/{resourceId}/1.png";
        if (!ResourceLoader.Exists(folderFirst)) return $"{Root}/{resourceId}.png"; // единственный файл без папки

        int v = variant >= 1 && variant <= count ? variant : 1;
        return $"{Root}/{resourceId}/{v}.png";
    }

    public static Texture2D GetTexture(string resourceId, int variant)
    {
        string path = GetPath(resourceId, variant);
        return path != null ? GD.Load<Texture2D>(path) : null;
    }
}
