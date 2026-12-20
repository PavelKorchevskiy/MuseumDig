using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Территория вокруг музея: трава, дорожки, площадь с фонтаном у входа,
/// арка, туи и деревья.
///
/// Вход (сверху вниз по экрану, от двери главного зала):
///   дорожка 2×2 → арка → площадь 8×8 с фонтаном 4×4 в центре.
///   Длинная дорога вдоль музея проходит через середину площади; фонтан
///   стоит прямо на её линии, посетители обходят его по площади.
///
/// Трава вокруг музея шириной BorderThickness клеток. Ширина считается от
/// размера экрана и минимального зума камеры так, чтобы камера никогда не
/// показывала пустой фон за травой (см. CameraController.ClampToGrass).
/// </summary>
public partial class MuseumBackground : Node2D
{
    private const string GrassPath = "res://assets/museum/background/grass/";
    private const string WayPath = "res://assets/museum/background/way/";
    private const string FloorPath = "res://assets/museum/floor/";
    private const string DecorPath = "res://assets/museum/background/decor/";
    private const string ArchPath = "res://assets/museum/doors/main.png";
    private const int GrassVariantCount = 5;
    private const int WayVariantCount = 8;

    // === Трава ===
    private const int MinBorderThickness = 20;
    /// <summary>Запас травы (в клетках) за краем экрана при самом дальнем зуме у угла музея.</summary>
    private const int CameraMarginCells = 3;

    /// <summary>Ширина травы вокруг музея (клеток). Считается в Setup.</summary>
    public static int BorderThickness { get; private set; } = MinBorderThickness;

    /// <summary>Клетки травы: X и Y от Position включительно до End не включая.</summary>
    public static Rect2I GrassRect { get; private set; }
    public static bool GrassReady { get; private set; }

    // === Вход: ряды считаются от двери главного зала вниз ===
    private const int EntranceWidth = 2;                     // ширина прохода, клеток
    private const int FloorPatchRows = 2;                    // пол между музеем и аркой
    private const int ArchRowOffset = FloorPatchRows;        // ряд, на котором стоит арка
    private const int PlazaTopOffset = ArchRowOffset + 1;    // площадь сразу за аркой
    private const int PlazaSize = 8;                         // площадь 8×8
    private const int FountainSize = 4;                      // фонтан 4×4 в её центре
    // Дорога проходит через середину площади (по линии фонтана)
    private const int WayLengthFromEntrance = PlazaTopOffset + PlazaSize / 2 - 1;
    private const int HorizontalWayWidth = 2;

    // Точки картинок, которые ставятся на землю (в пикселях исходного файла)
    private static readonly Vector2 ArchAnchor = new Vector2(130f, 210f);    // между основаниями колонн
    private const int FountainFrameSize = 256;
    private const float FountainFps = 8f;
    private static readonly Vector2 FountainAnchor = new Vector2(128f, 198f); // центр основания чаши
    private const int ThujaVariantCount = 2;
    private static readonly Vector2 ThujaAnchor = new Vector2(89f, 167f);    // центр каменного кольца

    private float GridOffsetX => MuseumConstants.GridOffsetX;
    private float GridOffsetY => MuseumConstants.GridOffsetY;

    // Проходимые клетки вне здания: дорога, площадь, ряд арки и пол у входа
    private static readonly HashSet<Vector2I> _wayTiles = new HashSet<Vector2I>();
    private static readonly HashSet<Vector2I> _floorPatch = new HashSet<Vector2I>();
    private static readonly HashSet<Vector2I> _fountainCells = new HashSet<Vector2I>();
    // То, что не должны закрывать кроны деревьев: залы, вход, площадь
    private static readonly HashSet<Vector2I> _protectedCells = new HashSet<Vector2I>();
    private static readonly HashSet<Vector2I> _roomCells = new HashSet<Vector2I>();
    private readonly List<Vector2I> _treeCells = new List<Vector2I>();

    public void Setup(Museum museum)
    {
        ZIndex = -100;

        BorderThickness = ComputeBorderThickness();

        Vector2I entrance = FindEntrancePosition();
        GenerateWay(entrance);
        GenerateGrass();

        AddEntranceDecor(entrance);
        AddTrees();

        CameraController.Current?.RecalculateBounds();
    }

    /// <summary>
    /// Ширина травы, при которой камера на самом дальнем зуме может показать
    /// любой угол музея с запасом и при этом не выйти за траву.
    /// Видимая область камеры в клетках сетки: по горизонтали hw/64, по
    /// вертикали hh/32 (полуразмеры экрана в мировых пикселях).
    /// </summary>
    private int ComputeBorderThickness()
    {
        Vector2 visible = GetViewport().GetVisibleRect().Size;
        float minZoom = Mathf.Max(CameraController.Current?.MinZoom.X ?? 0.5f, 0.1f);
        float hw = visible.X / 2f / minZoom;
        float hh = visible.Y / 2f / minZoom;
        int need = Mathf.CeilToInt(Mathf.Max(hw / IsoUtils.TileWidth, hh / IsoUtils.TileHeight)) + CameraMarginCells;
        int border = Math.Max(MinBorderThickness, need);
        GD.Print($"[MuseumBackground] Экран {visible}, мин. зум {minZoom} → трава {border} клеток вокруг музея");
        return border;
    }

    /// <summary>Непрерывные координаты сетки → мировые пиксели (без GridOffset).
    /// Точка (x, y) — верхняя вершина ромба клетки (x, y); центр клетки — (x+0.5, y+0.5).</summary>
    private static Vector2 GridToScreen(float gx, float gy)
    {
        return new Vector2((gx - gy) * IsoUtils.TileWidth / 2f + IsoUtils.TileWidth / 2f,
                           (gx + gy) * IsoUtils.TileHeight / 2f);
    }

    private struct TreePlacement
    {
        public int GridX;       // X координата основания (в клетках сетки)
        public int GridY;       // Y координата основания (в клетках сетки)
        public Vector2 Offset;  // Дополнительное смещение в пикселях (для точной настройки)
        public int Variant;     // Вариант дерева: 1, 2 или 3 (0 = случайный)
    }

    // === МАССИВ ДЕРЕВЬЕВ — РЕДАКТИРУЙТЕ ЗДЕСЬ ===
    // Количество = длина массива. Чтобы добавить дерево — добавьте новую строку.
    // Чтобы убрать — удалите строку.
    private static readonly TreePlacement[] TreePlacements = new TreePlacement[]
    {
        // Левая сторона (западнее музея)
        new TreePlacement { GridX = -10, GridY = 36, Offset = Vector2.Zero, Variant = 0 },
        new TreePlacement { GridX = -8,  GridY = 41, Offset = Vector2.Zero, Variant = 0 },
        new TreePlacement { GridX = -5,  GridY = 48, Offset = Vector2.Zero, Variant = 0 },
        new TreePlacement { GridX = -12, GridY = 54, Offset = Vector2.Zero, Variant = 0 },
        new TreePlacement { GridX = -7,  GridY = 22, Offset = Vector2.Zero, Variant = 0 },
        new TreePlacement { GridX = -11, GridY = 8,  Offset = Vector2.Zero, Variant = 0 },

        // Правая сторона (восточнее музея)
        new TreePlacement { GridX = 64,  GridY = 12, Offset = Vector2.Zero, Variant = 0 },
        new TreePlacement { GridX = 67,  GridY = 26, Offset = Vector2.Zero, Variant = 0 },
        new TreePlacement { GridX = 63,  GridY = 38, Offset = Vector2.Zero, Variant = 0 },
        new TreePlacement { GridX = 66,  GridY = 46, Offset = Vector2.Zero, Variant = 0 },

        // Нижняя часть (южнее развилки)
        new TreePlacement { GridX = 10,  GridY = 61, Offset = Vector2.Zero, Variant = 0 },
        new TreePlacement { GridX = 25,  GridY = 60, Offset = Vector2.Zero, Variant = 0 },
        new TreePlacement { GridX = 20,  GridY = 66, Offset = Vector2.Zero, Variant = 0 },
        new TreePlacement { GridX = 33,  GridY = 64, Offset = Vector2.Zero, Variant = 0 },
        new TreePlacement { GridX = 45,  GridY = 63, Offset = Vector2.Zero, Variant = 0 },
        new TreePlacement { GridX = 60,  GridY = 59, Offset = Vector2.Zero, Variant = 0 },
        new TreePlacement { GridX = 53,  GridY = 67, Offset = Vector2.Zero, Variant = 0 },

    };

    // Путь к папке с деревьями
    private const string TreePath = "res://assets/museum/background/decor/tree";
    private const int TreeVariantCount = 3;

    private Vector2I FindEntrancePosition()
    {
        var mainHall = MuseumLayout.Instance.GetRoom("main_hall");
        if (mainHall == null) return new Vector2I(0, 0);

        int ox = mainHall.GlobalOffset.X;
        int oy = mainHall.GlobalOffset.Y;
        int southY = oy + mainHall.Height;

        var southDoors = new List<int>();
        for (int x = ox - 1; x <= ox + mainHall.Width; x++)
        {
            if (x >= 0 && x < MuseumLayout.GridWidth &&
                southY >= 0 && southY < MuseumLayout.GridHeight &&
                MuseumLayout.Instance.Grid[x, southY] == TileType.Door)
            {
                southDoors.Add(x);
            }
        }

        if (southDoors.Count == 0)
            return new Vector2I(ox + mainHall.Width / 2, southY);

        int centerX = (southDoors[0] + southDoors[southDoors.Count - 1]) / 2;
        return new Vector2I(centerX, southY);
    }

    private (bool ok, int minX, int maxX, int minY, int maxY) GetMuseumBounds()
    {
        int minX = int.MaxValue, maxX = int.MinValue;
        int minY = int.MaxValue, maxY = int.MinValue;

        foreach (var room in MuseumLayout.Instance.Rooms)
        {
            int ox = room.GlobalOffset.X;
            int oy = room.GlobalOffset.Y;

            minX = Math.Min(minX, ox);
            maxX = Math.Max(maxX, ox + room.Width - 1);
            minY = Math.Min(minY, oy);
            maxY = Math.Max(maxY, oy + room.Height - 1);
        }

        if (minX == int.MaxValue)
            return (false, 0, 0, 0, 0);

        return (true, minX, maxX, minY, maxY);
    }


    private static Rect2I GetPlazaRect(Vector2I entrance)
    {
        int left = entrance.X + EntranceWidth / 2 - PlazaSize / 2;
        return new Rect2I(left, entrance.Y + PlazaTopOffset, PlazaSize, PlazaSize);
    }

    private static Rect2I GetFountainRect(Vector2I entrance)
    {
        var plaza = GetPlazaRect(entrance);
        int inset = (PlazaSize - FountainSize) / 2;
        return new Rect2I(plaza.Position.X + inset, plaza.Position.Y + inset, FountainSize, FountainSize);
    }

    private void GenerateWay(Vector2I entrance)
    {
        _wayTiles.Clear();
        _floorPatch.Clear();
        _fountainCells.Clear();
        _protectedCells.Clear();
        _roomCells.Clear();

        var bounds = GetMuseumBounds();
        if (!bounds.ok) return;

        int ex = entrance.X;
        int ey = entrance.Y;

        // Клетки залов (в том числе закрытых)
        foreach (var room in MuseumLayout.Instance.Rooms)
            for (int x = room.GlobalOffset.X; x < room.GlobalOffset.X + room.Width; x++)
                for (int y = room.GlobalOffset.Y; y < room.GlobalOffset.Y + room.Height; y++)
                    _roomCells.Add(new Vector2I(x, y));

        // === 1. Проход от двери до арки (плитка дорожки) ===
        for (int dy = 0; dy < FloorPatchRows; dy++)
            for (int w = 0; w < EntranceWidth; w++)
            {
                var cell = new Vector2I(ex + w, ey + dy);
                _wayTiles.Add(cell);
                _floorPatch.Add(cell);
            }

        // === 2. Ряд арки ===
        for (int w = 0; w < EntranceWidth; w++)
            _wayTiles.Add(new Vector2I(ex + w, ey + ArchRowOffset));

        // === 3. Площадь, фонтан в центре (под фонтаном не ходят) ===
        var plaza = GetPlazaRect(entrance);
        var fountain = GetFountainRect(entrance);
        for (int x = plaza.Position.X; x < plaza.End.X; x++)
            for (int y = plaza.Position.Y; y < plaza.End.Y; y++)
            {
                var cell = new Vector2I(x, y);
                if (fountain.HasPoint(cell)) _fountainCells.Add(cell);
                else _wayTiles.Add(cell);
            }

        // === 4. Дорога вдоль музея на всю длину травы, через середину площади ===
        int roadY = ey + WayLengthFromEntrance;
        for (int x = bounds.minX - BorderThickness; x <= bounds.maxX + BorderThickness; x++)
            for (int w = 0; w < HorizontalWayWidth; w++)
            {
                var cell = new Vector2I(x, roadY + w);
                if (!_fountainCells.Contains(cell)) _wayTiles.Add(cell);
            }

        // === То, что не должны закрывать деревья ===
        _protectedCells.UnionWith(_roomCells);
        _protectedCells.UnionWith(_floorPatch);
        for (int x = ex - 1; x <= ex + EntranceWidth; x++)          // арка шире прохода
            _protectedCells.Add(new Vector2I(x, ey + ArchRowOffset));
        for (int x = plaza.Position.X - 1; x <= plaza.End.X; x++)   // площадь и туи по бокам
            for (int y = plaza.Position.Y; y < plaza.End.Y; y++)
                _protectedCells.Add(new Vector2I(x, y));

        GD.Print($"[MuseumBackground] Вход: ({ex},{ey}), дорога на y={roadY}, проходимых клеток: {_wayTiles.Count}");
    }

    private void GenerateGrass()
    {
        var bounds = GetMuseumBounds();
        if (!bounds.ok) return;

        int minX = bounds.minX - BorderThickness;
        int maxX = bounds.maxX + BorderThickness;
        int minY = bounds.minY - BorderThickness;
        int maxY = bounds.maxY + BorderThickness;

        GrassRect = new Rect2I(minX, minY, maxX - minX + 1, maxY - minY + 1);
        GrassReady = true;

        // Сначала собираем список клеток травы (без создания узлов)
        var grassCells = new List<Vector2I>();
        for (int y = minY; y <= maxY; y++)
        {
            for (int x = minX; x <= maxX; x++)
            {
                var cell = new Vector2I(x, y);
                if (_roomCells.Contains(cell)) continue;
                if (_wayTiles.Contains(cell) || _fountainCells.Contains(cell)) continue;

                grassCells.Add(cell);
            }
        }
        RenderGroundLayer(grassCells, GrassPath, GrassVariantCount);

        // Потом плитка: дорога, площадь (и под фонтаном), ряд арки.
        // Под полом у входа тоже кладём плитку — пол рисуется поверх.
        var wayCells = new List<Vector2I>();
        foreach (var cell in _wayTiles)
            if (!_roomCells.Contains(cell)) wayCells.Add(cell);
        wayCells.AddRange(_fountainCells);
        RenderGroundLayer(wayCells, WayPath, WayVariantCount);

        GD.Print($"[MuseumBackground] Трава: {grassCells.Count} клеток, плитка: {wayCells.Count} клеток. Узлов фона создано: {GetChildCount()}");
    }

    private bool IsInsideAnyRoom(int x, int y)
    {
        foreach (var room in MuseumLayout.Instance.Rooms)
        {
            int ox = room.GlobalOffset.X;
            int oy = room.GlobalOffset.Y;

            if (x >= ox && x < ox + room.Width &&
                y >= oy && y < oy + room.Height)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Рисует набор клеток. Группировка по текстуре оставлена только чтобы
    /// не грузить один и тот же файл (GD.Load) по многу раз подряд -
    /// сам узел по-прежнему создаётся на каждую клетку (см. CreateSpriteTiles),
    /// но это Sprite2D, а не Control/TextureRect: без раскладки интерфейса,
    /// обработки ввода и темы - именно это было причиной тормозов, а не
    /// количество узлов само по себе. Одинаковые соседние Sprite2D с общей
    /// текстурой и материалом Godot и так объединяет в один draw call
    /// (2D canvas batching), так что по производительности это всё ещё
    /// на порядки легче, чем тысячи TextureRect.
    /// </summary>
    private void RenderGroundLayer(List<Vector2I> cells, string basePath, int variantCount)
    {
        var groups = new Dictionary<string, List<Vector2I>>();

        foreach (var cell in cells)
        {
            string path = ResolveVariantPath(cell.X, cell.Y, basePath, variantCount);
            if (path == null) continue;

            if (!groups.TryGetValue(path, out var list))
            {
                list = new List<Vector2I>();
                groups[path] = list;
            }
            list.Add(cell);
        }

        foreach (var kvp in groups)
        {
            CreateSpriteTiles(kvp.Key, kvp.Value);
        }
    }

    /// <summary>
    /// Выбирает файл текстуры для клетки — та же детерминированная логика,
    /// что была в старом AddTile: один и тот же хеш координат всегда даёт
    /// один и тот же вариант, поэтому расположение травы не меняется между
    /// перезапусками и не "мерцает" при перестройке сцены.
    /// </summary>
    private string ResolveVariantPath(int gx, int gy, string basePath, int variantCount)
    {
        int variant = (HashCoordinates(gx, gy, 200) % variantCount) + 1;
        string path = $"{basePath}{variant}.png";

        if (!ResourceLoader.Exists(path))
        {
            path = $"{basePath}1.png";
            if (!ResourceLoader.Exists(path)) return null;
        }
        return path;
    }

    /// <summary>
    /// Создаёт по одному Sprite2D на клетку этой группы (все клетки здесь уже
    /// используют одну и ту же текстуру-вариант). Из текстуры берётся только
    /// верхняя ромбовидная "крышка" тайла, которая в натуральную величину равна
    /// клетке 64×32 - ровно как у плиток пола, поэтому сетки травы, дорожки и
    /// пола совпадают. Якорь - верхний левый угол клетки (Centered = false).
    /// От MultiMeshInstance2D/QuadMesh отказался: это 3D-примитив, у его UV
    /// в 2D-контексте возможен вертикальный флип, который не проверить без
    /// запуска движка - а Sprite2D ведёт себя предсказуемо и доказанно работает
    /// (тот же узел уже используется для пола).
    /// </summary>
    private void CreateSpriteTiles(string texturePath, List<Vector2I> cells)
    {
        if (cells.Count == 0) return;

        var texture = GD.Load<Texture2D>(texturePath);

        // === Берём только "крышку" тайла, без боковых стенок ===
        // Тайлы нарисованы объёмными: сверху зелёная ромбовидная крышка, под ней
        // коричневые боковые стенки (земля). Файл при этом квадратный (64×64) и
        // вокруг рисунка есть прозрачные поля (у травы по 11px сверху и снизу).
        //
        // Если рисовать весь рисунок целиком, коричневые стенки лезут в соседние
        // клетки и выглядят как коричневые зазоры между травой. Поэтому:
        //   1) находим прямоугольник непрозрачных пикселей (GetUsedRect);
        //   2) отрезаем от него сверху ровно крышку - изометрический ромб,
        //      у которого высота вдвое меньше ширины (64×32 для этих текстур).
        // Соседние тайлы при правильном порядке отрисовки (ZIndex ниже) полностью
        // накрывают стенки друг друга, поэтому коричневое остаётся только по
        // внешнему краю газона, где соседей нет.
        Rect2 region = new Rect2(0, 0, texture.GetWidth(), texture.GetHeight());

        var image = texture.GetImage();
        if (image != null)
        {
            if (image.IsCompressed() && image.Decompress() != Error.Ok)
            {
                image = null;
            }

            if (image != null)
            {
                var used = image.GetUsedRect();
                if (used.Size.X > 0 && used.Size.Y > 0)
                {
                    // Высота крышки = половина её ширины (пропорция изометрии 2:1)
                    float capHeight = Mathf.Min(used.Size.X / 2f, used.Size.Y);
                    region = new Rect2(used.Position.X, used.Position.Y, used.Size.X, capHeight);
                }
            }
        }

        // Крышка по размеру уже равна клетке (64×32), так что масштаб выходит 1:1.
        // Формула оставлена общей на случай текстур другого разрешения.
        Vector2 scale = new Vector2(
            IsoUtils.TileWidth / region.Size.X,
            IsoUtils.TileHeight / region.Size.Y
        );

        foreach (var cell in cells)
        {
            var isoPos = IsoUtils.GridToIso(cell.X, cell.Y);
            Vector2 topLeft = new Vector2(GridOffsetX + isoPos.X, GridOffsetY + isoPos.Y);

            var sprite = new Sprite2D();
            sprite.Texture = texture;
            sprite.RegionEnabled = true;   // рисуем только непрозрачную часть файла
            sprite.RegionRect = region;
            sprite.Centered = false;       // Position = верхний левый угол клетки
            sprite.Position = topLeft;
            sprite.Scale = scale;

            // Как и раньше у пола (ZIndex = GetZOrder(x,y)), но со сдвигом -100,
            // чтобы фон гарантированно оставался позади пола/стен/мебели.
            sprite.ZIndex = -100 + IsoUtils.GetZOrder(cell.X, cell.Y);

            AddChild(sprite);

            AddCoordinateLabel(cell.X, cell.Y, topLeft);
        }
    }

    private static int HashCoordinates(int x, int y, int salt)
    {
        long hash = x * 73856093L ^ y * 19349663L ^ salt * 83492791L;
        return Mathf.Abs((int)(hash & 0x7FFFFFFF));
    }


    /// <summary>
    /// Возвращает две точки концов параллельной дорожки (левый и правый).
    /// </summary>
    public static (Vector2I leftEnd, Vector2I rightEnd) GetWayEndPoints()
    {
        int minX = int.MaxValue, maxX = int.MinValue;
        int entranceY = 0;

        var mainHall = MuseumLayout.Instance.GetRoom("main_hall");
        if (mainHall != null)
        {
            entranceY = mainHall.GlobalOffset.Y + mainHall.Height + WayLengthFromEntrance;
        }

        foreach (var room in MuseumLayout.Instance.Rooms)
        {
            int ox = room.GlobalOffset.X;
            minX = Math.Min(minX, ox);
            maxX = Math.Max(maxX, ox + room.Width - 1);
        }

        if (minX == int.MaxValue)
            return (new Vector2I(0, 0), new Vector2I(0, 0));

        int leftEndX = minX - BorderThickness;
        int rightEndX = maxX + BorderThickness;

        return (
            new Vector2I(leftEndX, entranceY),
            new Vector2I(rightEndX, entranceY)
        );
    }

    public static bool IsWayTile(int x, int y)
    {
        return _wayTiles.Contains(new Vector2I(x, y));
    }

    // ===================== Вход: пол, арка, фонтан, туи =====================

    private void AddEntranceDecor(Vector2I entrance)
    {
        int ex = entrance.X;
        int ey = entrance.Y;

        // Пол между музеем и аркой больше не рисуем: там обычная плитка дорожки
        // (клетки остаются проходимыми — они в _wayTiles).

        // --- Арка: посередине прохода, колонны по краям ---
        int archRow = ey + ArchRowOffset;
        if (ResourceLoader.Exists(ArchPath))
        {
            Vector2 ground = GridToScreen(ex + EntranceWidth / 2f, archRow + 0.5f);
            AddChild(new Sprite2D
            {
                Texture = GD.Load<Texture2D>(ArchPath),
                Centered = false,
                Position = new Vector2(GridOffsetX, GridOffsetY) + ground - ArchAnchor,
                ZAsRelative = false,
                // как посетитель на правой клетке прохода: кто под аркой — за ней,
                // кто уже на площади — перед ней
                ZIndex = IsoUtils.GetZOrder(ex + EntranceWidth - 1, archRow) + 4,
            });
        }
        else GD.PrintErr($"[MuseumBackground] Арка не найдена: {ArchPath}");

        // --- Фонтан: анимация из листа кадров 256×256 ---
        AddFountain(GetFountainRect(entrance));

        // --- Туи парами в углах площади, по обе стороны дороги ---
        var plaza = GetPlazaRect(entrance);
        int[] columns = { plaza.Position.X - 1, plaza.End.X };
        int[] rows = { plaza.Position.Y, plaza.Position.Y + 1, plaza.End.Y - 2, plaza.End.Y - 1 };
        int n = 0;
        foreach (int x in columns)
            foreach (int y in rows)
                AddThuja(new Vector2I(x, y), (n++ % ThujaVariantCount) + 1);
    }

    private void AddFountain(Rect2I rect)
    {
        string path = DecorPath + "fountain.png";
        if (!ResourceLoader.Exists(path))
        {
            GD.PrintErr($"[MuseumBackground] Фонтан не найден: {path}");
            return;
        }

        var sheet = GD.Load<Texture2D>(path);
        int cols = Math.Max(1, sheet.GetWidth() / FountainFrameSize);
        int rowsCount = Math.Max(1, sheet.GetHeight() / FountainFrameSize);

        var frames = new SpriteFrames();
        frames.SetAnimationSpeed("default", FountainFps);
        frames.SetAnimationLoop("default", true);
        for (int r = 0; r < rowsCount; r++)
            for (int c = 0; c < cols; c++)
                frames.AddFrame("default", new AtlasTexture
                {
                    Atlas = sheet,
                    Region = new Rect2(c * FountainFrameSize, r * FountainFrameSize, FountainFrameSize, FountainFrameSize),
                });

        Vector2 ground = GridToScreen(rect.Position.X + rect.Size.X / 2f, rect.Position.Y + rect.Size.Y / 2f);
        var sprite = new AnimatedSprite2D
        {
            SpriteFrames = frames,
            Centered = false,
            Position = new Vector2(GridOffsetX, GridOffsetY) + ground - FountainAnchor,
            ZAsRelative = false,
            // по центру фонтана: посетители за ним (верх площади) — позади,
            // перед ним (низ площади) — впереди
            ZIndex = (rect.Position.X + rect.Position.Y + rect.End.X - 1 + rect.End.Y - 1) / 2 + 4,
        };
        AddChild(sprite);
        sprite.Play("default");
    }

    private void AddThuja(Vector2I cell, int variant)
    {
        string path = $"{DecorPath}thuja_{variant}.png";
        if (!ResourceLoader.Exists(path)) path = $"{DecorPath}thuja_1.png";
        if (!ResourceLoader.Exists(path)) return;

        Vector2 ground = GridToScreen(cell.X + 0.5f, cell.Y + 0.5f);
        AddChild(new Sprite2D
        {
            Texture = GD.Load<Texture2D>(path),
            Centered = false,
            Position = new Vector2(GridOffsetX, GridOffsetY) + ground - ThujaAnchor,
            ZAsRelative = false,
            ZIndex = IsoUtils.GetZOrder(cell.X, cell.Y) + 5,
        });
        _treeCells.Add(cell);
    }

    // ===================== Деревья =====================

    // Дерево высотой ~7–8 клеток: крона закрывает всё, что на экране выше
    // основания примерно на TreeCoverRows рядов и на TreeCoverCols столбцов в стороны.
    private const int TreeCoverRows = 15;
    private const int TreeCoverCols = 4;

    // Остальные деревья: по сетке с шагом TreeGridStep и случайным сдвигом
    // внутри каждой ячейки — плотность ровная, без пустых пятен и без рядов.
    private const int TreeGridStep = 6;
    private const int TreeMinDistance = 3;
    private const int TreeSkipPercent = 12;   // часть ячеек оставляем пустыми — живее
    private const int TreeAttempts = 3;       // попыток найти место в ячейке

    private void AddTrees()
    {
        int manual = 0;
        for (int i = 0; i < TreePlacements.Length; i++)
        {
            var placement = TreePlacements[i];
            if (!IsValidTreePosition(placement.GridX, placement.GridY) ||
                IsTooCloseToTree(placement.GridX, placement.GridY))
                continue;

            AddTree(placement, i);
            manual++;
        }

        int extra = AddGridTrees();
        GD.Print($"[MuseumBackground] Деревья: вручную {manual} из {TreePlacements.Length}, по сетке {extra}");
    }

    private int AddGridTrees()
    {
        if (!GrassReady) return 0;
        var r = GrassRect;
        int added = 0;

        for (int gy = r.Position.Y + 1; gy < r.End.Y - 1; gy += TreeGridStep)
        {
            for (int gx = r.Position.X + 1; gx < r.End.X - 1; gx += TreeGridStep)
            {
                int h = HashCoordinates(gx, gy, 777);
                if (h % 100 < TreeSkipPercent) continue;

                for (int attempt = 0; attempt < TreeAttempts; attempt++)
                {
                    int ha = HashCoordinates(gx, gy, 900 + attempt);
                    int x = gx + ha % TreeGridStep;
                    int y = gy + (ha / TreeGridStep) % TreeGridStep;
                    if (x >= r.End.X - 1 || y >= r.End.Y - 1) continue;
                    if (!IsValidTreePosition(x, y) || IsTooCloseToTree(x, y)) continue;

                    AddTree(new TreePlacement { GridX = x, GridY = y, Offset = Vector2.Zero, Variant = 0 },
                            TreePlacements.Length + added);
                    added++;
                    break;
                }
            }
        }
        return added;
    }

    private bool IsTooCloseToTree(int x, int y)
    {
        foreach (var t in _treeCells)
            if (Math.Abs(t.X - x) < TreeMinDistance && Math.Abs(t.Y - y) < TreeMinDistance)
                return true;
        return false;
    }

    /// <summary>
    /// Можно ли поставить дерево: не на дорожке/площади/в зале, и крона не
    /// закрывает залы, пол у входа, арку и площадь с фонтаном. Деревья ниже
    /// дороги вдали от музея могут стоять вплотную к ней.
    /// </summary>
    private bool IsValidTreePosition(int x, int y)
    {
        var cell = new Vector2I(x, y);
        if (_wayTiles.Contains(cell) || _fountainCells.Contains(cell) || _roomCells.Contains(cell))
            return false;

        // Клетка P видна «под кроной», если она в пределах TreeCoverCols столбцов
        // (столбец = x - y) и не выше основания больше чем на TreeCoverRows рядов
        // (ряд = x + y). Перебираем такие клетки и ищем защищённые.
        int col = x - y;
        int sum = x + y;
        for (int s = sum - TreeCoverRows; s <= sum + 1; s++)
        {
            for (int c = col - TreeCoverCols; c <= col + TreeCoverCols; c++)
            {
                if (((s + c) & 1) != 0) continue;   // у клетки x+y и x-y одной чётности
                if (_protectedCells.Contains(new Vector2I((s + c) / 2, (s - c) / 2)))
                    return false;
            }
        }
        return true;
    }

    /// <summary>
    /// Отрисовывает одно дерево. Основание — центр клетки, Z — как у объектов
    /// на этой клетке +5: дерево рисуется перед посетителями (у них +4) на своей
    /// клетке и на всех клетках выше по экрану.
    /// </summary>
    private void AddTree(TreePlacement placement, int index)
    {
        int variant = placement.Variant;
        if (variant <= 0 || variant > TreeVariantCount)
            variant = (HashCoordinates(placement.GridX, placement.GridY, 300 + index) % TreeVariantCount) + 1;

        string path = $"{TreePath}{variant}.png";
        if (!ResourceLoader.Exists(path))
        {
            GD.PrintErr($"[MuseumBackground] Дерево не найдено: {path}");
            return;
        }

        var texture = GD.Load<Texture2D>(path);
        float treeWidth = texture.GetWidth();
        float treeHeight = texture.GetHeight();
        var isoPos = IsoUtils.GridToIso(placement.GridX, placement.GridY);

        AddChild(new Sprite2D
        {
            Texture = texture,
            Centered = false,
            Position = new Vector2(
                GridOffsetX + isoPos.X + IsoUtils.TileWidth / 2f - treeWidth / 2f + placement.Offset.X,
                GridOffsetY + isoPos.Y + IsoUtils.TileHeight - treeHeight + placement.Offset.Y),
            ZAsRelative = false,
            ZIndex = IsoUtils.GetZOrder(placement.GridX, placement.GridY) + 5,
        });
        _treeCells.Add(new Vector2I(placement.GridX, placement.GridY));
    }

        /// <summary>
    /// Создаёт Label с координатами над тайлом (только в DevMode).
    /// </summary>
    private void AddCoordinateLabel(int gx, int gy, Vector2 tilePosition)
    {
        if (!DevMode.Instance.ShowGridCoords) return;

        var label = new Label();
        label.Text = $"{gx},{gy}";
        label.AddThemeFontSizeOverride("font_size", 10);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;

        // Чёрный контур для читаемости на любом фоне
        label.AddThemeColorOverride("font_color", Colors.White);
        label.AddThemeColorOverride("font_outline_color", Colors.Black);
        label.AddThemeConstantOverride("outline_size", 2);

        // Позиция: над центром тайла
        label.Position = new Vector2(
            tilePosition.X + IsoUtils.TileWidth / 2f - 20f, // -20 = половина ширины Label
            tilePosition.Y - 5f
        );
        label.CustomMinimumSize = new Vector2(40, 15);

        // Z-индекс выше тайлов фона
        label.ZIndex = IsoUtils.GetZOrder(gx, gy) + 20;

        AddChild(label);
    }
}
