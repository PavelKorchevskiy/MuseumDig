using Godot;
using System;
using System.Collections.Generic;

public partial class DigSiteBackground : Node
{
    private const float TileWidth = 128f;
    private const float TileHeight = 74f;
    private const int PaddingTiles = 6;
    
    // === НОВОЕ: Эмпирическая корректировка для стыковки с игровым полем ===
    // Если поле "ниже и правее на один тайл", двигаем фон вверх и влево
    private static readonly Vector2 AlignmentOffset = new Vector2(64f, 64f);
    
    private Node2D _parent;
    private string _tileSet = "";   // набор тайлов локации, см. DigTileSet

    // Лагерь под нижним углом поля (см. DigCamp): фон продлеваем до него,
    // под лагерем — ровная земля без кустов и камней
    private List<Rect2> _campRects = new();
    private const int CampExtraTiles = 9;      // насколько дальше обычного рисуем фон в сторону лагеря
    private const float CampGroundMargin = 160f; // запас земли вокруг лагеря

    // Вокруг костра — обычная земля, без кустов и камней (радиус в клетках)
    private const int FireClearRadius = 1;
    private Vector2I _fireCell;

    /// <summary>
    /// coverRects — области мира, которые камера может показать (границы прокрутки с учётом
    /// минимального зума, вид на лагерь в конце раскопок). Они целиком закрываются плитками,
    /// чтобы за краем фона не было видно серой пустоты.
    /// </summary>
    public void Setup(Node2D parent, LocationDefinition location, IReadOnlyList<Rect2> coverRects = null)
    {
        _parent = parent;
        _tileSet = location.TileSet ?? "";
        
        int gridWidth = location.GridWidth;
        int gridHeight = location.GridHeight;
        _campRects = DigCamp.GetCampRects(gridWidth, gridHeight);
        _fireCell = FindCellAt(DigCamp.GetFireGround(gridWidth, gridHeight), gridWidth, gridHeight);

        // Диапазон клеток: обычная рамка + всё, что попадает в видимые камерой области
        int minGX = -PaddingTiles, minGY = -PaddingTiles;
        int maxGX = gridWidth + PaddingTiles + CampExtraTiles - 1;
        int maxGY = gridHeight + PaddingTiles + CampExtraTiles - 1;
        _coverRects.Clear();
        if (coverRects != null)
        {
            foreach (var rect in coverRects)
            {
                var grown = rect.Grow(TileWidth / 2f); // запас в полплитки
                _coverRects.Add(grown);
                foreach (var corner in new[] { grown.Position, grown.End,
                             new Vector2(grown.Position.X, grown.End.Y), new Vector2(grown.End.X, grown.Position.Y) })
                {
                    Vector2I cell = WorldToCell(corner);
                    minGX = Math.Min(minGX, cell.X - 2); maxGX = Math.Max(maxGX, cell.X + 2);
                    minGY = Math.Min(minGY, cell.Y - 2); maxGY = Math.Max(maxGY, cell.Y + 2);
                }
            }
        }

        // Фоновые тайлы
        for (int gx = minGX; gx <= maxGX; gx++)
        {
            for (int gy = minGY; gy <= maxGY; gy++)
            {
                if (gx >= 0 && gx < gridWidth && gy >= 0 && gy < gridHeight)
                    continue;

                // Обычная рамка вокруг поля, земля вокруг лагеря и всё, что может попасть в кадр
                bool usual = gx >= -PaddingTiles && gy >= -PaddingTiles
                             && gx < gridWidth + PaddingTiles && gy < gridHeight + PaddingTiles;
                if (!usual && !NearCamp(gx, gy, CampGroundMargin) && !IsInCoverRects(gx, gy))
                    continue;

                var bgTile = CreateBackgroundTile(gx, gy, gridWidth, gridHeight);
                _parent.AddChild(bgTile);

                // Высокий объект (дерево) поверх клетки — только за полем
                var prop = CreateTallProp(gx, gy, gridWidth, gridHeight, bgTile);
                if (prop != null) _parent.AddChild(prop);
            }
        }

        
        // Слой intact_1 по периметру ===
        AddPerimeterIntactTiles(gridWidth, gridHeight);

        // Забор по периметру (поверх intact_1)
        AddBorderFence(gridWidth, gridHeight);
        
        // Угловые тайлы (поверх всего)
        AddCornerFences(gridWidth, gridHeight);

        AddVignette();
    }

    private readonly List<Rect2> _coverRects = new();

    /// <summary>Картинка клетки (128x128 вокруг центра) задевает одну из видимых областей.</summary>
    private bool IsInCoverRects(int gx, int gy)
    {
        var cellRect = new Rect2(CellCenter(gx, gy) - new Vector2(64f, 64f), new Vector2(128f, 128f));
        foreach (var r in _coverRects)
            if (r.Intersects(cellRect)) return true;
        return false;
    }

    /// <summary>Клетка, в центр которой примерно попадает точка мира (обратная к CellCenter).</summary>
    private static Vector2I WorldToCell(Vector2 world)
    {
        Vector2 p = world - AlignmentOffset;
        float u = p.X / (TileWidth / 2f);                                     // gx - gy
        float v = (p.Y + (128f - TileHeight) / 2f) / (TileHeight / 2f);       // gx + gy
        return new Vector2I(Mathf.RoundToInt((u + v) / 2f), Mathf.RoundToInt((v - u) / 2f));
    }

    private Sprite2D CreateBackgroundTile(int gx, int gy, int gridWidth, int gridHeight)
    {
        var sprite = new Sprite2D();
        sprite.ZIndex = gx + gy;

        string path = PickBackgroundTile(gx, gy, gridWidth, gridHeight);
        
        if (ResourceLoader.Exists(path))
        {
            sprite.Texture = GD.Load<Texture2D>(path);
        }

        // Базовая позиция по формуле из Tile.UpdatePosition()
        float isoX = (gx - gy) * (TileWidth / 2f);
        float isoY = (gx + gy) * (TileHeight / 2f);
        float verticalOffset = (128f - TileHeight) / 2f;
        
        // === ПРИМЕНЯЕМ КОРРЕКТИРОВКУ ===
        sprite.Position = new Vector2(isoX, isoY - verticalOffset) + AlignmentOffset;

        int ring = GetRingDistance(gx, gy, gridWidth, gridHeight);
        
        if (ring >= PaddingTiles - 1 && NearCamp(gx, gy, 64f))
        {
            sprite.Modulate = new Color(1f, 1f, 1f, 1f); // земля лагеря не затухает
        }
        else if (ring >= PaddingTiles - 1)
        {
            // Дальние клетки не прозрачные (иначе сквозь них виден серый фон), а чуть темнее;
            // остальное затемнение к краям экрана даёт виньетка
            sprite.Modulate = new Color(0.85f, 0.85f, 0.85f, 1f);
        }
        else if (ring == 1)
        {
            sprite.Modulate = new Color(1f, 1f, 1f, 0.8f);
        }
        else
        {
            sprite.Modulate = new Color(1f, 1f, 1f, 1f);
        }

        return sprite;
    }

    // ===== ЧТО СТОИТ НА ФОНОВОЙ КЛЕТКЕ =====
    //
    // Всё зависит от того, какие файлы есть в наборе тайлов локации:
    //   back_N    — обычный фон (кусты, камни), есть у всех наборов;
    //   tree_N    — высокие объекты (деревья), картинка выше тайла; ставятся
    //               только ЗА полем, чтобы не закрывать плитки и рабочих;
    //   water_N, shallow_N, shore_N — море с одной дальней стороны поля:
    //               мокрый песок -> мелководье -> глубокая вода.
    // Если таких файлов в наборе нет, фон выглядит как раньше.

    // Доля дальних клеток, на которых растёт дерево
    private const int TreeChancePercent = 40;
    // Насколько основание дерева опущено ниже центра верхней грани клетки (px)
    private const float TreeFootOffset = 10f;

    /// <summary>Клетка за полем (сверху экрана): то, что на ней стоит, поле не закрывает.</summary>
    private static bool IsBehindField(int gx, int gy) => gx < 0 || gy < 0;

    /// <summary>
    /// Расстояние в сторону моря (дальняя правая сторона, gy &lt; 0): 0 — не море,
    /// 1 — ряд с забором, 2 — мокрый песок, 3 — мелководье, 4+ — глубокая вода.
    /// </summary>
    private int SeaDistance(int gy)
    {
        if (DigTileSet.Count(_tileSet, "water") == 0) return 0;
        return gy < 0 ? -gy : 0;
    }

    private bool HasTreeAt(int gx, int gy, int gridWidth, int gridHeight)
    {
        if (DigTileSet.Count(_tileSet, "tree") == 0) return false;
        if (!IsBehindField(gx, gy)) return false;
        if (SeaDistance(gy) >= 2) return false;                             // в воде деревья не растут
        if (GetRingDistance(gx, gy, gridWidth, gridHeight) < 2) return false; // ряд с забором оставляем чистым
        return HashCoordinates(gx, gy, 400) % 100 < TreeChancePercent;
    }

    private string PickBackgroundTile(int gx, int gy, int gridWidth, int gridHeight)
    {
        int hash = HashCoordinates(gx, gy, 100);

        int sea = SeaDistance(gy);
        if (sea >= 4) return DigTileSet.Variant(_tileSet, "water", hash);
        if (sea == 3) return DigTileSet.Variant(_tileSet, DigTileSet.Count(_tileSet, "shallow") > 0 ? "shallow" : "water", hash);
        if (sea == 2 && DigTileSet.Count(_tileSet, "shore") > 0) return DigTileSet.Variant(_tileSet, "shore", hash);

        // Под деревом и под лагерем — ровная земля, а не тайл с кустами и камнями
        if (HasTreeAt(gx, gy, gridWidth, gridHeight)) return DigTileSet.Variant(_tileSet, "intact", hash);
        if (NearCamp(gx, gy, 0f)) return DigTileSet.Variant(_tileSet, "intact", hash);
        if (Math.Max(Math.Abs(gx - _fireCell.X), Math.Abs(gy - _fireCell.Y)) <= FireClearRadius)
            return DigTileSet.Variant(_tileSet, "intact", hash);

        // Вариант выбирается среди всех back_N, которые есть в наборе
        return DigTileSet.Variant(_tileSet, "back", hash);
    }

    /// <summary>
    /// Дерево на фоновой клетке. Картинка может быть любой высоты: её низ
    /// ставится на середину верхней грани клетки.
    /// </summary>
    private Sprite2D CreateTallProp(int gx, int gy, int gridWidth, int gridHeight, Sprite2D groundTile)
    {
        if (!HasTreeAt(gx, gy, gridWidth, gridHeight)) return null;

        string path = DigTileSet.Variant(_tileSet, "tree", HashCoordinates(gx, gy, 500));
        if (!ResourceLoader.Exists(path)) return null;

        var texture = GD.Load<Texture2D>(path);
        var sprite = new Sprite2D();
        sprite.Texture = texture;
        sprite.ZIndex = groundTile.ZIndex;       // добавлен позже тайла — рисуется поверх него
        sprite.Modulate = groundTile.Modulate;   // то же затухание к краям, что у земли
        sprite.FlipH = HashCoordinates(gx, gy, 600) % 2 == 0; // немного разнообразия

        // Центр верхней грани клетки: у тайла 128x128 со стенкой 40 px это 20 px выше центра холста
        Vector2 topFaceCenter = groundTile.Position + new Vector2(0f, -20f);
        sprite.Position = topFaceCenter + new Vector2(0f, TreeFootOffset - texture.GetHeight() / 2f);

        return sprite;
    }

    /// <summary>Центр клетки в координатах DigSite (как у Tile).</summary>
    private static Vector2 CellCenter(int gx, int gy)
    {
        return new Vector2((gx - gy) * (TileWidth / 2f), (gx + gy) * (TileHeight / 2f) - (128f - TileHeight) / 2f) + AlignmentOffset;
    }

    /// <summary>Клетка, на верхней грани которой лежит точка (ближайшая по центру грани).</summary>
    private static Vector2I FindCellAt(Vector2 point, int gridWidth, int gridHeight)
    {
        var best = new Vector2I(gridWidth, gridHeight);
        float bestDist = float.MaxValue;
        for (int gx = -PaddingTiles; gx < gridWidth + PaddingTiles + CampExtraTiles; gx++)
            for (int gy = -PaddingTiles; gy < gridHeight + PaddingTiles + CampExtraTiles; gy++)
            {
                // Центр верхней грани: у тайла 128x128 со стенкой 40 px — на 20 px выше центра
                Vector2 top = CellCenter(gx, gy) + new Vector2(0f, -20f);
                float d = top.DistanceSquaredTo(point);
                if (d < bestDist) { bestDist = d; best = new Vector2I(gx, gy); }
            }
        return best;
    }

    private bool NearCamp(int gx, int gy, float margin)
    {
        Vector2 c = CellCenter(gx, gy);
        foreach (var r in _campRects)
            if (r.Grow(margin).HasPoint(c)) return true;
        return false;
    }

    private int GetRingDistance(int gx, int gy, int gridWidth, int gridHeight)
    {
        int distLeft = Math.Max(0, -gx);
        int distRight = Math.Max(0, gx - gridWidth + 1);
        int distTop = Math.Max(0, -gy);
        int distBottom = Math.Max(0, gy - gridHeight + 1);
        return Math.Max(Math.Max(distLeft, distRight), Math.Max(distTop, distBottom));
    }

    private static int HashCoordinates(int x, int y, int salt)
    {
        long hash = x * 73856093L ^ y * 19349663L ^ salt * 83492791L;
        return Mathf.Abs((int)(hash & 0x7FFFFFFF));
    }

    private void AddVignette()
    {
        var vignette = new CanvasLayer();
        vignette.Layer = 5;

        var colorRect = new ColorRect();
        colorRect.AnchorRight = 1;
        colorRect.AnchorBottom = 1;
        colorRect.MouseFilter = Control.MouseFilterEnum.Ignore;

        var shaderCode = @"
shader_type canvas_item;

void fragment() {
    vec2 uv = UV * 2.0 - 1.0;
    float dist = length(uv);
    float vignette = smoothstep(0.4, 1.4, dist);
    COLOR = vec4(0.0, 0.0, 0.0, vignette * 0.7);
}";

        var shader = new Shader();
        shader.Code = shaderCode;
        
        var material = new ShaderMaterial();
        material.Shader = shader;
        colorRect.Material = material;

        vignette.AddChild(colorRect);
        _parent.AddChild(vignette);
    }

    private void AddBorderFence(int gridWidth, int gridHeight)
    {
        string borderPath = DigTileSet.Single(_tileSet, "border.png");
        if (!ResourceLoader.Exists(borderPath))
        {
            GD.PrintErr("[Background] border.png не найден!");
            return;
        }
        
        var borderTexture = GD.Load<Texture2D>(borderPath);

        // 4 границы: (startX, startY, endX, endY, flipH)
        var borders = new (int startX, int startY, int endX, int endY, bool flipH)[]
        {
            // Северная граница: y = -1, x от 0 до gridWidth-1
            (0, -1, gridWidth - 1, -1, false),
            
            // Восточная граница: x = gridWidth, y от 0 до gridHeight-1
            (gridWidth, 0, gridWidth, gridHeight - 1, true),
            
            // Южная граница: y = gridHeight, x от 0 до gridWidth-1
            (0, gridHeight, gridWidth - 1, gridHeight, false),
            
            // Западная граница: x = -1, y от 0 до gridHeight-1
            (-1, 0, -1, gridHeight - 1, true),
        };

        foreach (var (startX, startY, endX, endY, flipH) in borders)
        {
            // === ИСПРАВЛЕНО: используем Math.Sign для корректного определения шага ===
            int stepX = Math.Sign(endX - startX);  // Было: endX >= startX ? 1 : -1
            int stepY = Math.Sign(endY - startY);  // Было: endY >= startY ? 1 : -1
            
            int x = startX;
            int y = startY;
            int iterations = 0;
            const int maxIterations = 100; // Защита от бесконечного цикла
            
            while (iterations < maxIterations)
            {
                AddBorderTile(x, y, flipH, borderTexture);
                
                if (x == endX && y == endY) break;
                
                x += stepX;
                y += stepY;
                iterations++;
            }
            
            if (iterations >= maxIterations)
            {
                GD.PrintErr($"[Background] ⚠️ Превышен лимит итераций для границы ({startX},{startY}) → ({endX},{endY})");
            }
        }
    }

private void AddBorderTile(int gx, int gy, bool flipH, Texture2D texture)
    {
        var sprite = new Sprite2D();
        sprite.Texture = texture;
        sprite.FlipH = flipH;
        
        // === ИЗМЕНЕНО: +1 поверх intact_1 (было +1, но теперь это корректно) ===
        sprite.ZIndex = gx + gy + 1;

        float isoX = (gx - gy) * (TileWidth / 2f);
        float isoY = (gx + gy) * (TileHeight / 2f);
        float verticalOffset = (128f - TileHeight) / 2f;
        
        sprite.Position = new Vector2(isoX, isoY - verticalOffset) + AlignmentOffset;
        
        _parent.AddChild(sprite);
    }

    private void AddCornerFences(int gridWidth, int gridHeight)
    {
        string topCornerPath = DigTileSet.Single(_tileSet, "border_edge.png");
        string sideCornerPath = DigTileSet.Single(_tileSet, "border_edge_side.png");
        
        if (!ResourceLoader.Exists(topCornerPath) || !ResourceLoader.Exists(sideCornerPath))
        {
            GD.PrintErr("[Background] Не найдены текстуры углов!");
            return;
        }
        
        var topCornerTexture = GD.Load<Texture2D>(topCornerPath);
        var sideCornerTexture = GD.Load<Texture2D>(sideCornerPath);

        // 4 угла: (gx, gy, texture, flipH)
        // Верхние углы — используют border_edge.png без изменений
        // Нижний левый — border_edge_side.png без изменений
        // Нижний правый — border_edge_side.png с отражением по горизонтали
        var corners = new (float gx, float gy, Texture2D texture, bool flipH, bool FlipV)[]
        {
            // Северо-западный угол (верх-лево)
            (-1, -1, topCornerTexture, false, false),
            
            // Северо-восточный угол (верх-право)
            (gridWidth, -1, sideCornerTexture, true, false),
            
            // Юго-западный угол (низ-лево)
            (-1, gridHeight, sideCornerTexture, false, false),
            
            // Юго-восточный угол (низ-право) — отражён по горизонтали
            (gridWidth - 0.6f, gridHeight - 0.6f, topCornerTexture, false, true),
        };

        foreach (var (gx, gy, texture, flipH, FlipV) in corners)
        {
            AddCornerTile(gx, gy, texture, flipH, FlipV);
        }
    }

    private void AddCornerTile(float gx, float gy, Texture2D texture, bool flipH, bool FlipV)
    {
        var sprite = new Sprite2D();
        sprite.Texture = texture;
        sprite.FlipH = flipH;
        sprite.FlipV = FlipV;
        sprite.RotationDegrees = 0f;
        
        // Z-индекс выше забора, чтобы угол был поверх
        sprite.ZIndex = (int)(gx + gy + 2);

        float isoX = (gx - gy) * (TileWidth / 2f);
        float isoY = (gx + gy) * (TileHeight / 2f);
        float verticalOffset = (128f - TileHeight) / 2f;
        
        sprite.Position = new Vector2(isoX, isoY - verticalOffset) + AlignmentOffset;
        
        _parent.AddChild(sprite);
    }

        private void AddPerimeterIntactTiles(int gridWidth, int gridHeight)
    {
        string intactPath = DigTileSet.Single(_tileSet, "intact_1.png");
        if (!ResourceLoader.Exists(intactPath))
        {
            GD.PrintErr("[Background] intact_1.png не найден!");
            return;
        }
        
        var intactTexture = GD.Load<Texture2D>(intactPath);

        // Собираем все позиции по периметру (границы + углы)
        var perimeterPositions = new List<(int gx, int gy)>();
        
        // Северная граница
        for (int gx = 0; gx < gridWidth; gx++)
            perimeterPositions.Add((gx, -1));
        
        // Восточная граница
        for (int gy = 0; gy < gridHeight; gy++)
            perimeterPositions.Add((gridWidth, gy));
        
        // Южная граница
        for (int gx = 0; gx < gridWidth; gx++)
            perimeterPositions.Add((gx, gridHeight));
        
        // Западная граница
        for (int gy = 0; gy < gridHeight; gy++)
            perimeterPositions.Add((-1, gy));
        
        // 4 угла
        perimeterPositions.Add((-1, -1));
        perimeterPositions.Add((gridWidth, -1));
        perimeterPositions.Add((-1, gridHeight));
        perimeterPositions.Add((gridWidth, gridHeight));

        // Размещаем тайл intact_1 в каждой позиции
        foreach (var (gx, gy) in perimeterPositions)
        {
            var sprite = new Sprite2D();
            sprite.Texture = intactTexture;
            
            // Тот же Z-индекс, что и у фоновых тайлов (одинаковый уровень)
            sprite.ZIndex = gx + gy;

            float isoX = (gx - gy) * (TileWidth / 2f);
            float isoY = (gx + gy) * (TileHeight / 2f);
            float verticalOffset = (128f - TileHeight) / 2f;
            
            sprite.Position = new Vector2(isoX, isoY - verticalOffset) + AlignmentOffset;
            
            _parent.AddChild(sprite);
        }
    }
}