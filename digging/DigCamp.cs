using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Лагерь экспедиции у нижнего угла поля, за забором.
///
///   стойка с лопатами                                   стойка с кирками
///        стол с картой  \   нижний угол поля   /  костёр
///        (копатели)      \_______забор_______/  (извлекатели)
///                         собака у угла, палатка
///
/// Стол и костёр стоят по сторонам от нижнего угла, в одной клетке от забора;
/// палатка — под углом (она высокая и иначе закрыла бы плитки).
/// У стола стоят свободные копатели, у костра сидят свободные извлекатели
/// (0–6). На стойках столько лопат/кирок, сколько свободных работников.
/// Все анимации групп по 24 кадра; огонь и лампа "запечены" так, что кадр t
/// любого варианта совпадает по огню/свету — при смене варианта или числа
/// людей текущий номер кадра сохраняется, огонь не дёргается.
///
/// Файлы: res://assets/dig/camp/ (луг, по умолчанию). Для набора тайлов
/// локации можно положить свои в res://assets/dig/camp/&lt;набор&gt;/ —
/// чего там нет, берётся из общей папки.
///   tent.png, shovels/0..6.png, picks/0..6.png
///   table/&lt;n&gt;_&lt;вариант&gt;_&lt;кадр&gt;.png, table/celebrate/&lt;n&gt;_&lt;вариант&gt;_&lt;кадр&gt;.png
///   fire/...  (так же)
///   dog/1_&lt;кадр&gt;, dog/2_..., dog/3_..., dog/celebrate_&lt;кадр&gt;
/// </summary>
public partial class DigCamp : Node2D
{
    private const string BaseDir = "res://assets/dig/camp/";
    private const float Fps = 8f;
    private const int MaxWorkers = 6;

    // Масштабы: палатка ×1.5, стол с копателями ×4/3, костёр ×1, стойки и собака ×2/3
    private const float TentScale = 1.5f;
    private const float TableScale = 4f / 3f;
    private const float FireScale = 1f;
    private const float RackScale = 2f / 3f;
    private const float DogScale = 2f / 3f;

    // Где стоит каждая часть: точка "земли" (низ картинки) относительно центра
    // нижней плитки поля. Одна плитка по диагонали = (±64, 37).
    // Стол и костёр — в клетке (W-2, H+2) и (W+2, H-2): между ними и забором
    // одна свободная клетка.
    private static readonly Vector2 TableGround = new Vector2(-256, 90);
    private static readonly Vector2 FireGround = new Vector2(256, 90);
    private static readonly Vector2 ShovelsGround = new Vector2(-352, 34);
    private static readonly Vector2 PicksGround = new Vector2(352, 34);
    private static readonly Vector2 TentGround = new Vector2(0, 370);
    // Собака — у самого угла поля, рядом с костром (клетка W+1, H-1 — сразу за забором)
    private static readonly Vector2 DogGround = new Vector2(128, 60);

    // Низ содержимого на холсте и его центр по X — чтобы ставить картинку "на землю"
    // (в пикселях исходного холста: стол/костёр/собака/стойки 128, палатка 256)
    private static readonly Vector2 TableFoot = new Vector2(68.5f, 116f);
    private static readonly Vector2 FireFoot = new Vector2(65f, 113f);
    private static readonly Vector2 RackFoot = new Vector2(64.5f, 123f);
    private static readonly Vector2 TentFoot = new Vector2(130f, 230f);
    private static readonly Vector2 DogFoot = new Vector2(66f, 115f);

    // Рисуем поверх фона и забора; между собой — по высоте "земли" на экране
    private const int BaseZ = 600;

    private string _tileSet = "";
    private Vector2 _bottom;   // центр нижней плитки поля

    private CampGroup _table;
    private CampGroup _fire;
    private Sprite2D _shovels;
    private Sprite2D _picks;
    private CampDog _dog;
    private readonly Texture2D[] _shovelTex = new Texture2D[MaxWorkers + 1];
    private readonly Texture2D[] _pickTex = new Texture2D[MaxWorkers + 1];

    private float _pollTimer;
    private bool _celebrating;
    private readonly List<CpuParticles2D> _celebrationFx = new();

    // ===== ГЕОМЕТРИЯ (нужна и фону, и камере ещё до создания лагеря) =====

    /// <summary>Центр нижней плитки поля (gx=W-1, gy=H-1) в координатах DigSite.</summary>
    private static Vector2 BottomTileCenter(int w, int h)
    {
        return new Vector2((w - h) * 64f + 64f, (w + h - 2) * 37f - 27f + 64f);
    }

    /// <summary>Центр спрайта, если его низ (foot на холсте size) стоит в точке ground.</summary>
    private static Vector2 CenterFor(Vector2 ground, Vector2 foot, float canvas, float scale)
    {
        return ground - (foot - new Vector2(canvas / 2f, canvas / 2f)) * scale;
    }

    /// <summary>Прямоугольники всех частей лагеря (координаты DigSite).</summary>
    public static List<Rect2> GetCampRects(int gridWidth, int gridHeight)
    {
        Vector2 b = BottomTileCenter(gridWidth, gridHeight);
        Rect2 R(Vector2 ground, Vector2 foot, float canvas, float scale)
        {
            Vector2 c = b + CenterFor(ground, foot, canvas, scale);
            Vector2 size = new Vector2(canvas, canvas) * scale;
            return new Rect2(c - size / 2f, size);
        }
        return new List<Rect2>
        {
            R(TentGround, TentFoot, 256, TentScale),
            R(TableGround, TableFoot, 128, TableScale),
            R(FireGround, FireFoot, 128, FireScale),
            R(ShovelsGround, RackFoot, 128, RackScale),
            R(PicksGround, RackFoot, 128, RackScale),
            R(DogGround, DogFoot, 128, DogScale),
        };
    }

    /// <summary>Точка, где стоит костёр (координаты DigSite): вокруг неё фон без зарослей.</summary>
    public static Vector2 GetFireGround(int gridWidth, int gridHeight)
    {
        return BottomTileCenter(gridWidth, gridHeight) + FireGround;
    }

    /// <summary>Общий прямоугольник лагеря (для границ камеры и праздника).</summary>
    public static Rect2 GetCampRect(int gridWidth, int gridHeight)
    {
        var rects = GetCampRects(gridWidth, gridHeight);
        Rect2 r = rects[0];
        foreach (var x in rects) r = r.Merge(x);
        return r;
    }

    private Rect2 _visual;
    /// <summary>Центр и размер всего лагеря — сюда смотрит камера на празднике.</summary>
    public Vector2 VisualCenter => _visual.GetCenter();
    public Vector2 VisualSize => _visual.Size;

    // ===== СОЗДАНИЕ =====

    public void Setup(LocationDefinition location)
    {
        _tileSet = location.TileSet ?? "";
        _bottom = BottomTileCenter(location.GridWidth, location.GridHeight);
        _visual = GetCampRect(location.GridWidth, location.GridHeight);

        var tentTex = LoadTex("tent.png");
        if (tentTex != null)
        {
            var tent = new Sprite2D { Texture = tentTex };
            Place(tent, TentGround, TentFoot, tentTex.GetWidth(), TentScale);
            AddChild(tent);
        }

        for (int n = 0; n <= MaxWorkers; n++)
        {
            _shovelTex[n] = LoadTex($"shovels/{n}.png");
            _pickTex[n] = LoadTex($"picks/{n}.png");
        }
        _shovels = new Sprite2D { Texture = _shovelTex[MaxWorkers] };
        Place(_shovels, ShovelsGround, RackFoot, 128, RackScale);
        _picks = new Sprite2D { Texture = _pickTex[MaxWorkers], FlipH = true }; // справа — зеркально
        Place(_picks, PicksGround, new Vector2(128 - RackFoot.X, RackFoot.Y), 128, RackScale);
        AddChild(_shovels);
        AddChild(_picks);

        _table = new CampGroup();
        _table.Init(LoadGroup("table", false), LoadGroup("table", true), Fps);
        Place(_table, TableGround, TableFoot, 128, TableScale);
        AddChild(_table);

        _fire = new CampGroup();
        _fire.Init(LoadGroup("fire", false), LoadGroup("fire", true), Fps);
        Place(_fire, FireGround, FireFoot, 128, FireScale);
        AddChild(_fire);

        _dog = new CampDog();
        _dog.Init(LoadSeq("dog/1_"), LoadSeq("dog/2_"), LoadSeq("dog/3_"), LoadSeq("dog/celebrate_"), Fps);
        Place(_dog, DogGround, DogFoot, 128, DogScale);
        AddChild(_dog);

        UpdateCounts();
    }

    /// <summary>Ставит спрайт низом в точку ground; ниже на экране — рисуется поверх.</summary>
    private void Place(Sprite2D s, Vector2 ground, Vector2 foot, float canvas, float scale)
    {
        s.Position = _bottom + CenterFor(ground, foot, canvas, scale);
        s.Scale = new Vector2(scale, scale);
        s.ZIndex = BaseZ + Mathf.RoundToInt((ground.Y + 200f) / 8f);
        s.ZAsRelative = false;
        s.TextureFilter = TextureFilterEnum.Nearest;
    }

    public override void _Process(double delta)
    {
        _pollTimer -= (float)delta;
        if (_pollTimer > 0f) return;
        _pollTimer = 0.25f;
        UpdateCounts();
    }

    /// <summary>Свободные работники = все доступные минус занятые на плитках.</summary>
    private void UpdateCounts()
    {
        var dm = DiggingManager.Instance;
        if (dm == null) return;

        int freeDiggers = Mathf.Clamp(dm.GetMaxDiggers() - dm.GetActiveDiggersCount(), 0, MaxWorkers);
        int freeExtractors = Mathf.Clamp(dm.GetMaxExtractors() - dm.GetActiveExtractorsCount(), 0, MaxWorkers);

        _table?.SetCount(freeDiggers);
        _fire?.SetCount(freeExtractors);

        if (_shovels != null && _shovelTex[freeDiggers] != null) _shovels.Texture = _shovelTex[freeDiggers];
        if (_picks != null && _pickTex[freeExtractors] != null) _picks.Texture = _pickTex[freeExtractors];
    }

    // ===== ПРАЗДНИК =====

    /// <summary>
    /// Праздник по завершении раскопок. Прыгают люди только в полном составе
    /// (6 у стола / 6 у костра — анимации есть только для этого случая),
    /// собака радуется всегда, над лагерем конфетти, над костром искры.
    /// </summary>
    public void StartCelebration()
    {
        if (_celebrating) return;
        _celebrating = true;

        UpdateCounts();
        _table?.SetCelebrating(true);
        _fire?.SetCelebrating(true);
        _dog?.SetCelebrating(true);

        AddConfetti();
        if (_fire != null) AddSparks(_fire.Position + new Vector2(0, -20));
    }

    private void AddConfetti()
    {
        var fx = new CpuParticles2D
        {
            Position = new Vector2(_visual.GetCenter().X, _visual.Position.Y + 20),
            ZIndex = BaseZ + 200,
            Amount = 90,
            Lifetime = 3.2f,
            Preprocess = 0.5f,
            EmissionShape = CpuParticles2D.EmissionShapeEnum.Rectangle,
            EmissionRectExtents = new Vector2(_visual.Size.X / 2f, 10),
            Direction = Vector2.Down,
            Spread = 25f,
            Gravity = new Vector2(0, 60),
            InitialVelocityMin = 20f,
            InitialVelocityMax = 70f,
            AngularVelocityMin = -360f,
            AngularVelocityMax = 360f,
            ScaleAmountMin = 3f,
            ScaleAmountMax = 5f,
            Texture = PixelTexture(),
            TextureFilter = TextureFilterEnum.Nearest,
            ColorInitialRamp = Rainbow()
        };
        AddChild(fx);
        _celebrationFx.Add(fx);
    }

    private void AddSparks(Vector2 at)
    {
        var fx = new CpuParticles2D
        {
            Position = at,
            ZIndex = BaseZ + 199,
            Amount = 24,
            Lifetime = 1.2f,
            EmissionShape = CpuParticles2D.EmissionShapeEnum.Sphere,
            EmissionSphereRadius = 14f,
            Direction = Vector2.Up,
            Spread = 30f,
            Gravity = new Vector2(0, -40),
            InitialVelocityMin = 40f,
            InitialVelocityMax = 110f,
            ScaleAmountMin = 2f,
            ScaleAmountMax = 3f,
            Texture = PixelTexture(),
            TextureFilter = TextureFilterEnum.Nearest,
            ColorRamp = SparkRamp()
        };
        AddChild(fx);
        _celebrationFx.Add(fx);
    }

    private static Texture2D _pixel;
    private static Texture2D PixelTexture()
    {
        if (_pixel != null) return _pixel;
        var img = Image.CreateEmpty(2, 2, false, Image.Format.Rgba8);
        img.Fill(Colors.White);
        _pixel = ImageTexture.CreateFromImage(img);
        return _pixel;
    }

    private static Gradient Rainbow()
    {
        var g = new Gradient();
        g.Offsets = new float[] { 0f, 0.2f, 0.4f, 0.6f, 0.8f, 1f };
        g.Colors = new Color[]
        {
            new Color(0.95f, 0.3f, 0.3f), new Color(1f, 0.8f, 0.2f), new Color(0.4f, 0.85f, 0.35f),
            new Color(0.3f, 0.6f, 1f), new Color(0.85f, 0.45f, 0.95f), new Color(1f, 1f, 1f)
        };
        return g;
    }

    private static Gradient SparkRamp()
    {
        var g = new Gradient();
        g.Offsets = new float[] { 0f, 0.6f, 1f };
        g.Colors = new Color[] { new Color(1f, 0.95f, 0.6f), new Color(1f, 0.55f, 0.15f), new Color(1f, 0.3f, 0.1f, 0f) };
        return g;
    }

    // ===== ЗАГРУЗКА =====

    /// <summary>Путь к файлу лагеря: сначала папка набора тайлов локации, потом общая.</summary>
    private string Resolve(string rel)
    {
        if (!string.IsNullOrEmpty(_tileSet))
        {
            string own = $"{BaseDir}{_tileSet}/{rel}";
            if (ResourceLoader.Exists(own)) return own;
        }
        string common = BaseDir + rel;
        return ResourceLoader.Exists(common) ? common : null;
    }

    private Texture2D LoadTex(string rel)
    {
        string path = Resolve(rel);
        return path != null ? GD.Load<Texture2D>(path) : null;
    }

    /// <summary>Кадры prefix1.png, prefix2.png, ... пока файлы есть.</summary>
    private Texture2D[] LoadSeq(string prefix)
    {
        var list = new List<Texture2D>();
        for (int i = 1; i < 200; i++)
        {
            var tex = LoadTex($"{prefix}{i}.png");
            if (tex == null) break;
            list.Add(tex);
        }
        return list.ToArray();
    }

    /// <summary>Варианты анимаций по числу людей: [n] -> список вариантов.</summary>
    private Dictionary<int, List<Texture2D[]>> LoadGroup(string group, bool celebrate)
    {
        var result = new Dictionary<int, List<Texture2D[]>>();
        string folder = celebrate ? $"{group}/celebrate/" : $"{group}/";
        for (int n = 0; n <= MaxWorkers; n++)
        {
            var variants = new List<Texture2D[]>();
            for (int k = 1; k < 20; k++)
            {
                var seq = LoadSeq($"{folder}{n}_{k}_");
                if (seq.Length == 0) break;
                variants.Add(seq);
            }
            if (variants.Count > 0) result[n] = variants;
        }
        return result;
    }
}
