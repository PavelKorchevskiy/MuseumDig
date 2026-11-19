using Godot;
using System.Collections.Generic;

/// <summary>
/// Наборы кадров анимаций рабочих (копатель, извлекатель).
///
/// Файлы: res://assets/dig/&lt;рабочий&gt;/&lt;набор&gt;_&lt;кадр&gt;.png, например
/// digger/1_1.png ... digger/1_10.png, digger/2_1.png ... Наборов и кадров
/// может быть сколько угодно: они находятся по файлам, подряд с 1.
///
/// Если у локации свой набор тайлов (DigTileSet), анимации ищутся сначала
/// в подпапке с его именем: digger/desert/1_1.png — там лежит копатель с
/// землёй цвета пустыни. Нет такой подпапки — берётся общая папка.
///
/// Каждой плитке достаётся свой набор (по координатам), поэтому соседние
/// рабочие двигаются по-разному.
/// </summary>
public static class WorkerAnimations
{
    public const string Digger = "digger";
    public const string Extractor = "extracter"; // так называется папка в проекте

    private const int MaxCount = 64;
    private static readonly Dictionary<string, List<Texture2D>> _framesCache = new();
    private static readonly Dictionary<string, int> _setCountCache = new();

    /// <summary>Папка с анимациями рабочего для набора тайлов (с запасным вариантом).</summary>
    private static string Folder(string worker, string tileSet)
    {
        string root = $"res://assets/dig/{worker}/";
        if (!string.IsNullOrEmpty(tileSet) && ResourceLoader.Exists($"{root}{tileSet}/1_1.png"))
        {
            return $"{root}{tileSet}/";
        }
        return root;
    }

    public static int SetCount(string worker, string tileSet)
    {
        string folder = Folder(worker, tileSet);
        if (_setCountCache.TryGetValue(folder, out int cached)) return cached;

        int count = 0;
        while (count < MaxCount && ResourceLoader.Exists($"{folder}{count + 1}_1.png")) count++;

        _setCountCache[folder] = count;
        return count;
    }

    /// <summary>Кадры набора (set — с 1). Пустой список, если набора нет.</summary>
    public static List<Texture2D> Frames(string worker, string tileSet, int set)
    {
        string folder = Folder(worker, tileSet);
        string key = $"{folder}{set}";
        if (_framesCache.TryGetValue(key, out var cached)) return cached;

        var frames = new List<Texture2D>();
        for (int i = 1; i <= MaxCount; i++)
        {
            string path = $"{folder}{set}_{i}.png";
            if (!ResourceLoader.Exists(path)) break;
            frames.Add(GD.Load<Texture2D>(path));
        }

        _framesCache[key] = frames;
        return frames;
    }

    /// <summary>Номер набора для плитки: зависит от координат, у одной плитки всегда один и тот же.</summary>
    public static int PickSet(string worker, string tileSet, int hash)
    {
        int count = SetCount(worker, tileSet);
        return count <= 0 ? 1 : (hash % count) + 1;
    }

    /// <summary>Заполняет анимацию в SpriteFrames кадрами набора.</summary>
    public static void Fill(SpriteFrames spriteFrames, string animation, string worker, string tileSet, int set)
    {
        spriteFrames.Clear(animation);
        foreach (var texture in Frames(worker, tileSet, set))
        {
            spriteFrames.AddFrame(animation, texture);
        }
    }
}
