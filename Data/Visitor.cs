using Godot;
using System.Collections.Generic;
using System.Linq;

public enum VisitorState
{
    Wandering,
    Looking,
    Exiting
}

public partial class Visitor : Control
{
    // === ГЛОБАЛЬНАЯ СИСТЕМА ===
    private Vector2I _globalCell;
    private MuseumLayout _layout;
    private string _currentRoomId;

    private int _variantId = 1;

    private float GridOffsetX => MuseumConstants.GridOffsetX;
    private float GridOffsetY => MuseumConstants.GridOffsetY;

    // === ДВИЖЕНИЕ И ПУТЬ ===
    private List<Vector2I> _path = new();
    private int _pathIndex = 0;
    private float _moveTimer = 0f;
    private const float MoveInterval = 0.5f;

    // === СОСТОЯНИЯ ===
    private VisitorState _state = VisitorState.Wandering;
    private float _lookTimer = 0f;
    private const float LookDuration = 4.0f;
    private PlacedFurniture _lookingAt = null;

    // === ВРЕМЯ ВИЗИТА ===
    // Допущен ли посетитель в музей. false - музей был полон в момент спавна,
    // такой посетитель просто проходит по дорожке к другому её концу и уходит,
    // не заходя внутрь и не принося денег.
    public bool IsAdmitted { get; private set; } = true;

    // Базовая длительность визита (сек). Держим фиксированной для всех размеров музея,
    // чтобы увеличение лимита посетителей напрямую увеличивало пропускную способность
    // (см. VisitorManager.MinSpawnInterval/MaxSpawnInterval).
    public const float BaseVisitDuration = 60.0f;
    private float _personalVisitDuration = BaseVisitDuration;
    private float _visitDurationTimer = 0f;
    
    // === АНИМАЦИЯ И СПРАЙТ ===
    private TextureRect _sprite;
    private float _animTimer = 0f;
    private float _frameDuration = 0.3f;

    // === Внешности и число кадров берутся из файлов ===
    // Папки assets/museum/visitors/1, 2, 3… — подряд, пока есть walk_se_0.png.
    // Кадров в анимации столько, сколько файлов <состояние>_<направление>_N.png
    // (у старых посетителей по 4, у новых из генератора — сколько получилось).
    private const string VisitorsDir = "res://assets/museum/visitors/";
    private static int _variantCount = -1;
    private static readonly Dictionary<string, int> _frameCounts = new();

    // Ходьба: полный цикл шагов за 1 с при любом числе кадров (шаг на клетку — 0,5 с).
    // Ожидание и рассматривание: 0,2 с на кадр.
    private const float WalkCycleSeconds = 1.0f;
    private const float IdleFrameSeconds = 0.2f;

    private static int VariantCount()
    {
        if (_variantCount > 0) return _variantCount;
        int n = 0;
        while (n < 99 && ResourceLoader.Exists($"{VisitorsDir}{n + 1}/walk_se_0.png")) n++;
        _variantCount = Mathf.Max(1, n);
        return _variantCount;
    }

    private static string PickVisitorFolder()
    {
        return ((int)(GD.Randi() % (uint)VariantCount()) + 1).ToString();
    }

    private int FrameCount()
    {
        string key = $"{_visitorFolder}/{_currentState}_{_currentBaseDir}";
        if (!_frameCounts.TryGetValue(key, out int n))
        {
            n = 0;
            while (n < 64 && ResourceLoader.Exists($"{VisitorsDir}{key}_{n}.png")) n++;
            n = Mathf.Max(1, n);
            _frameCounts[key] = n;
        }
        return n;
    }
    private int _currentFrame = 0;
    private string _currentState = "idle";
    private string _currentBaseDir = "se";
    private bool _isFlipped = false;
    private string _visitorFolder = "1";

    private Vector2I _spawnPosition;

        public override void _Ready()
    {
        CustomMinimumSize = new Vector2(64, 64);
        MouseFilter = MouseFilterEnum.Ignore;
        
        _sprite = new TextureRect();
        _sprite.CustomMinimumSize = new Vector2(64, 64);
        _sprite.Size = new Vector2(64, 64);
        _sprite.StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered;
        _sprite.ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize;
        _sprite.MouseFilter = MouseFilterEnum.Ignore;
        
        _sprite.Visible = false; 
        
        AddChild(_sprite);
    }
    
    public void Initialize(MuseumLayout layout, Vector2I startGlobalCell, string startRoomId)
    {
        IsAdmitted = true;
        _layout = layout;
        _globalCell = startGlobalCell;
        _currentRoomId = startRoomId;

        _visitorFolder = PickVisitorFolder();

        // GD.Print($"[Visitor] Спавн посетителя. Внешность: папка {_visitorFolder}");

        _path.Clear();
        _pathIndex = 0;
         _spawnPosition = startGlobalCell;

        // Разброс ±15%, чтобы посетители не уходили одной волной одновременно
        _personalVisitDuration = BaseVisitDuration * (float)GD.RandRange(0.85, 1.15);
        _visitDurationTimer = 0f;

        ApplyFrameToSprite();

        UpdateVisualPosition();
        FindNewWanderTarget();
    }

    /// <summary>
    /// Спавнит посетителя, которому не хватило места в музее: он не заходит внутрь
    /// и не платит за вход, а сразу идёт по дорожке к противоположному концу и исчезает там.
    /// </summary>
    public void InitializeTurnedAway(MuseumLayout layout, Vector2I startGlobalCell, Vector2I exitGlobalCell)
    {
        IsAdmitted = false;
        _layout = layout;
        _globalCell = startGlobalCell;
        _currentRoomId = null;

        _visitorFolder = PickVisitorFolder();

        _path.Clear();
        _pathIndex = 0;
        _spawnPosition = startGlobalCell;

        ApplyFrameToSprite();
        UpdateVisualPosition();

        _state = VisitorState.Exiting;
        _path = FindPath(_globalCell, exitGlobalCell);
        _pathIndex = 0;

        if (_path.Count == 0)
        {
            GD.PrintErr("[Visitor] Музей полон, но путь к другому концу дорожки не найден! Удаляю посетителя.");
            QueueFree();
        }
    }

    public override void _Process(double delta)
    {
        float fDelta = (float)delta;

        // Фиксированное время визита: считаем только для допущенных в музей
        // и только пока они не идут к выходу.
        if (IsAdmitted && _state != VisitorState.Exiting)
        {
            _visitDurationTimer += fDelta;
            if (_visitDurationTimer >= _personalVisitDuration)
            {
                StartExiting();
            }
        }

        switch (_state)
        {
            case VisitorState.Wandering:
                ProcessWandering(fDelta);
                break;
            case VisitorState.Looking:
                ProcessLooking(fDelta);
                break;
            case VisitorState.Exiting:
                ProcessExiting(fDelta);
                break;
        }

        UpdateAnimation(fDelta);
        ApplyRoomVisibility();
    }
    
        private void UpdateVisualPosition()
    {
        var isoPos = IsoUtils.GridToIso(_globalCell.X, _globalCell.Y);

        // 1. Точка на тайле, к которой привязываем персонажа.
        // Было: IsoUtils.TileHeight (самый низ ромба).
        // Стало: IsoUtils.TileHeight * 0.65f 
        // (Это поднимает точку привязки на ~35% вверх, визуально поднимая персонажа на треть тайла)
        float tileFootX = IsoUtils.TileWidth / 2f;
        float tileFootY = IsoUtils.TileHeight * 0.65f; // <-- ГЛАВНОЕ ИЗМЕНЕНИЕ

        // 2. Точка на спрайте (где у картинки находятся "ноги").
        // 32 - центр по ширине. 52 - чуть выше самого низа картинки 
        // (компенсирует прозрачность снизу, если она есть).
        float spriteFootX = 32f;
        float spriteFootY = 52f; 

        // 3. Вычисляем итоговую позицию
        Position = new Vector2(
            GridOffsetX + isoPos.X + tileFootX - spriteFootX,
            GridOffsetY + isoPos.Y + tileFootY - spriteFootY
        );

        // 4. Z-индекс: Пол = 0, Посетитель = 2, Стена = 5.
        // Оставляем +2, чтобы они корректно прятались за стенами неактивных комнат.
        ZIndex = IsoUtils.GetZOrder(_globalCell.X, _globalCell.Y) + 4;
    }

    private void ApplyRoomVisibility()
    {
        if (_layout == null || _sprite == null) return;
        
        // Получаем коэффициент затемнения (0.35 = темный, 1.0 = яркий)
        float darkness = GetRoomDarkness(_currentRoomId);
        
        // Применяем затемнение к RGB, альфа всегда 1.0 (непрозрачный)
        _sprite.Modulate = new Color(darkness, darkness, darkness, 1.0f);
    }

     /// <summary>
    /// Возвращает коэффициент затемнения для комнаты (аналог GetRoomDarkness в GlobalRoomViewUI)
    /// </summary>
    private float GetRoomDarkness(string roomId)
    {
        if (string.IsNullOrEmpty(roomId)) return 1.0f;
        
        if (roomId == MuseumLayout.Instance.ActiveRoomId) 
            return 1.0f; // Активная комната — полная яркость
        
        var activeRoom = MuseumLayout.Instance.GetRoom(MuseumLayout.Instance.ActiveRoomId);
        if (activeRoom != null && activeRoom.AdjacentRoomIds.Contains(roomId))
        {
            return 0.6f; // Соседняя комната — 60% яркости
        }

        return 0.35f; // Далекая комната — 35% яркости
    }
    
     private void UpdateCurrentRoom()
    {
        if (_globalCell.X < 0 || _globalCell.X >= MuseumLayout.GridWidth ||
            _globalCell.Y < 0 || _globalCell.Y >= MuseumLayout.GridHeight)
        {
            // Посетитель на дорожке, вне музея — комната не меняется
            return;
        }

        int roomIdx = _layout.RoomIndex[_globalCell.X, _globalCell.Y];
        if (roomIdx >= 0 && roomIdx < _layout.Rooms.Count)
        {
            string newRoomId = _layout.Rooms[roomIdx].Id;
            if (newRoomId != _currentRoomId)
            {
                _currentRoomId = newRoomId;
                ApplyRoomVisibility();
            }
        }
    }
    
    private void ProcessWandering(float delta)
    {
        _moveTimer += delta;

        if (_moveTimer >= MoveInterval)
        {
            _moveTimer = 0f;
            MoveAlongPath();
        }
    }
    
    private void ProcessLooking(float delta)
    {
        _lookTimer += delta;
        if (_lookTimer >= LookDuration)
        {
            FinishLooking();
        }
    }
    
    private void ProcessExiting(float delta)
    {
        if (_currentState != "walk")
        {
            _currentState = "walk";
            _currentFrame = 0;
            _animTimer = 0f;
            ApplyFrameToSprite();
        }
        
        _moveTimer += delta;
        if (_moveTimer >= MoveInterval)
        {
            _moveTimer = 0f;
            MoveAlongPath();
        }
    }
    
       private void MoveAlongPath()
    {
        if (_pathIndex >= _path.Count)
        {
            if (_state == VisitorState.Exiting)
            {
                QueueFree();
                return;
            }
            FindNewWanderTarget();
            return;
        }
        
        Vector2I nextCell = _path[_pathIndex];
        
        // 1. Определяем направление СРАЗУ при получении новой клетки
        DetermineDirection(nextCell);
        
        _globalCell = nextCell;
        _pathIndex++;
        
        UpdateVisualPosition();
        UpdateCurrentRoom();
        CheckForFurniture();
        
        // 2. Обновляем визуальное состояние
        if (_state != VisitorState.Looking)
        {
            bool wasWalking = (_currentState == "walk");
            _currentState = "walk";
            
            // ВАЖНО: Применяем новую текстуру и FlipH НЕМЕДЛЕННО, 
            // чтобы направление всегда совпадало с движением
            ApplyFrameToSprite();
            
            // Сбрасываем счетчик кадров в ноль ТОЛЬКО если посетитель только что начал идти 
            // (был в состоянии idle). Если он уже шел, не сбрасываем, чтобы анимация не дергалась.
            if (!wasWalking)
            {
                _currentFrame = 0;
                _animTimer = 0f;
            }
        }
    }
    
       public void FindNewWanderTarget()
    {
        if (_layout == null) return;
        List<Vector2I> walkableCells = new List<Vector2I>();
        
        // === НОВОЕ: Расширяем область поиска, чтобы включить дорожку ===
        int searchMinX = -30;
        int searchMaxX = MuseumLayout.GridWidth + 30;
        int searchMinY = -30;
        int searchMaxY = MuseumLayout.GridHeight + 30;

        for (int x = searchMinX; x < searchMaxX; x++)
        {
            for (int y = searchMinY; y < searchMaxY; y++)
            {
                var cell = new Vector2I(x, y);
                
                // Проверяем проходимость (пол музея ИЛИ дорожка)
                if (!IsWalkable(cell)) continue;

                // Пропускаем закрытые комнаты
                if (x >= 0 && x < MuseumLayout.GridWidth && 
                    y >= 0 && y < MuseumLayout.GridHeight)
                {
                    int roomIdx = _layout.RoomIndex[x, y];
                    if (roomIdx >= 0 && roomIdx < _layout.Rooms.Count)
                    {
                        if (!_layout.Rooms[roomIdx].IsUnlocked) continue;
                    }
                }

                walkableCells.Add(cell);
            }
        }

        if (walkableCells.Count == 0) return;

        Vector2I target;
        int attempts = 0;
        do
        {
            target = walkableCells[GD.RandRange(0, walkableCells.Count - 1)];
            attempts++;
        } 
        while (target == _globalCell && attempts < 20);

        _path = FindPath(_globalCell, target);
        _pathIndex = 0;
    }
    
     private List<Vector2I> FindPath(Vector2I start, Vector2I goal)
    {
        var queue = new Queue<Vector2I>();
        var cameFrom = new Dictionary<Vector2I, Vector2I>();
        
        queue.Enqueue(start);
        cameFrom[start] = start;

        Vector2I[] directions = new Vector2I[]
        {
            new Vector2I(1, 0), new Vector2I(-1, 0),
            new Vector2I(0, 1), new Vector2I(0, -1)
        };
        // Случайный порядок соседей: из равных по длине путей выбирается
        // случайный — например, фонтан на площади обходят то слева, то справа.
        for (int i = directions.Length - 1; i > 0; i--)
        {
            int j = (int)(GD.Randi() % (uint)(i + 1));
            (directions[i], directions[j]) = (directions[j], directions[i]);
        }

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            if (current == goal) break;

            foreach (var dir in directions)
            {
                var next = new Vector2I(current.X + dir.X, current.Y + dir.Y);
                
                // === НОВОЕ: Проверяем проходимость с учётом дорожки ===
                if (!IsWalkable(next)) continue;

                if (_layout.IsGlobalCellOccupiedByFurniture(next))
                {
                    continue;
                }

                if (!cameFrom.ContainsKey(next))
                {
                    queue.Enqueue(next);
                    cameFrom[next] = current;
                }
            }
        }

        var path = new List<Vector2I>();
        if (!cameFrom.ContainsKey(goal)) return path;

        var step = goal;
        while (step != start)
        {
            path.Add(step);
            step = cameFrom[step];
        }
        path.Reverse();
        return path;
    }

    /// <summary>
    /// Проверяет, является ли клетка проходимой (пол музея ИЛИ дорожка).
    /// </summary>
    private bool IsWalkable(Vector2I cell)
    {
        // Сначала проверяем дорожку (она может быть за пределами сетки музея)
        if (MuseumBackground.IsWayTile(cell.X, cell.Y))
            return true;

        // Затем проверяем сетку музея
        if (cell.X < 0 || cell.X >= MuseumLayout.GridWidth ||
            cell.Y < 0 || cell.Y >= MuseumLayout.GridHeight)
            return false;

        var tile = _layout.Grid[cell.X, cell.Y];
        return tile == TileType.Floor || tile == TileType.Door;
    }

    // === ИСПРАВЛЕННЫЙ МЕТОД ПРОВЕРКИ МЕБЕЛИ ===
    private void CheckForFurniture()
    {
        if (_state != VisitorState.Wandering) return;

        var allRooms = MuseumLayout.Instance.Rooms;
        if (allRooms == null) return;
        
        // 1. Берем старый Room (чтобы получить список мебели)
        Room currentRoom = allRooms.Find(r => r.Id == _currentRoomId);
        if (currentRoom == null) return;

        // 2. Берем новый RoomConfig из Layout (чтобы получить GlobalOffset)
        var roomConfig = _layout.GetRoom(_currentRoomId);
        if (roomConfig == null) return;

        // 3. Переводим глобальные координаты посетителя в локальные для этой комнаты
        Vector2I localCell = new Vector2I(
            _globalCell.X - roomConfig.GlobalOffset.X,
            _globalCell.Y - roomConfig.GlobalOffset.Y
        );

        foreach (var placed in currentRoom.PlacedFurnitureList)
        {
            bool isInteresting = false;
            if (placed.Furniture is CollectionExhibit) isInteresting = true; 
            else if (placed.Furniture is FossilExhibit) isInteresting = true;
            else if (placed.Furniture is DisplayCase) isInteresting = placed.GetAllItems().Count > 0; 

            if (!isInteresting) continue;

            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    if (dx == 0 && dy == 0) continue;

                    int checkX = localCell.X + dx;
                    int checkY = localCell.Y + dy;

                    if (checkX >= placed.Position.X && checkX < placed.Position.X + placed.Size.X &&
                        checkY >= placed.Position.Y && checkY < placed.Position.Y + placed.Size.Y)
                    {
                        if (GD.Randf() < 0.5f) 
                        {
                            StartLooking(placed, localCell);
                            return;
                        }
                    }
                }
            }
        }
    }
    
    private void StartLooking(PlacedFurniture furniture, Vector2I localVisitorCell)
    {
        _state = VisitorState.Looking;
        _currentState = "look";
        _currentFrame = 0;
        _animTimer = 0f;
        _lookTimer = 0f;
        _lookingAt = furniture;
        _path.Clear();
        _pathIndex = 0;
        
        Vector2I exhibitCenter = new Vector2I(
            furniture.Position.X + furniture.Size.X / 2,
            furniture.Position.Y + furniture.Size.Y / 2
        );
        
        DetermineDirectionLocal(exhibitCenter, localVisitorCell);
        ApplyFrameToSprite();
    }
    
    private void FinishLooking()
    {
        TryDropTicket();
        _state = VisitorState.Wandering;
        _currentState = "idle";
        _currentFrame = 0;
        _animTimer = 0f;
        _lookingAt = null;

        ApplyFrameToSprite();
        FindNewWanderTarget();
    }

     private void StartExiting()
    {
        _state = VisitorState.Exiting;
        _path.Clear();
        _pathIndex = 0;

        // === НОВОЕ: Идём туда же, где заспавнились ===
        Vector2I targetGlobal = _spawnPosition;

        GD.Print($"[Visitor] Начинаю выход из музея. Цель: ({targetGlobal.X},{targetGlobal.Y})");

        _path = FindPath(_globalCell, targetGlobal);
        _pathIndex = 0;

        if (_path.Count == 0)
        {
            GD.PrintErr("[Visitor] Путь к выходу не найден! Удаляю посетителя.");
            QueueFree();
        }
    }
    
    private void UpdateAnimation(float delta)
    {
        _animTimer += delta;
        int frames = FrameCount();
        _frameDuration = _currentState == "walk" ? WalkCycleSeconds / frames : IdleFrameSeconds;
        if (_animTimer >= _frameDuration)
        {
            _animTimer = 0f;
            _currentFrame = (_currentFrame + 1) % frames;
            ApplyFrameToSprite();
        }
    }
    
        private void ApplyFrameToSprite()
    {
        if (_sprite == null) return;

        string stateDir = _currentBaseDir;
        // У разных анимаций разное число кадров: номер не должен выйти за край
        _currentFrame %= FrameCount();
        string texturePath = $"res://assets/museum/visitors/{_visitorFolder}/{_currentState}_{stateDir}_{_currentFrame}.png";

        if (ResourceLoader.Exists(texturePath))
        {
            _sprite.Texture = GD.Load<Texture2D>(texturePath);
            _sprite.FlipH = _isFlipped;
            _sprite.Visible = true;
        }
        else
        {
            // ВАЖНО: Логируем отсутствующие спрайты. 
            // Если вы видите эту ошибку в консоли, значит в папке нет нужного файла, 
            // и именно из-за этого раньше включалась неправильная подмена направления.
            GD.PrintErr($"[Visitor] ⚠️ Отсутствует спрайт: {texturePath}. Проверьте папку assets!");
            
            // Временная заглушка, чтобы игра не крашилась и не показывала неправильное направление
            string fallbackPath = $"res://assets/museum/visitors/{_visitorFolder}/walk_se_0.png";
            if (ResourceLoader.Exists(fallbackPath))
            {
                _sprite.Texture = GD.Load<Texture2D>(fallbackPath);
                _sprite.FlipH = false;
            }
        }
    }

        private void TryDropTicket()
    {
        if (VisitorManager.Instance == null) return;
        
        bool shouldDrop = VisitorManager.Instance.RollTicketDrop();
        if (!shouldDrop) return;

        // Вся логика выбора локации теперь в LocationSystem
        string dropLocationId = LocationSystem.Instance.SelectRandomTicketLocation();
        
        if (!string.IsNullOrEmpty(dropLocationId))
        {
            SpawnDroppedTicketInWorld(dropLocationId);
        }
    }

        private void SpawnDroppedTicketInWorld(string locationId)
    {
        var ticket = new DroppedTicket();
        
        // 1. СНАЧАЛА добавляем в сцену. Именно здесь сработает _Ready() 
        // и создадутся экземпляры _sprite и _collision.
        GetTree().CurrentScene.AddChild(ticket);
        
        // 2. ТОЛЬКО ПОТОМ вызываем Setup, когда узел уже полностью инициализирован
        ticket.Setup($"ticket_{locationId}", Position);
        
        // GD.Print($"[Visitor] 🎫 Выронил билет: ticket_{locationId}");
    }

    public void AddToSceneTree()
    {
        var currentScene = Engine.GetMainLoop() as SceneTree;
        currentScene?.CurrentScene?.AddChild(this);
    }

        private void DetermineDirection(Vector2I target)
    {
        int dx = target.X - _globalCell.X;
        int dy = target.Y - _globalCell.Y;

        // Строгие неравенства для избежания конфликтов при dx=0 или dy=0
        if (dx > 0 && dy > 0)      { _currentBaseDir = "se"; _isFlipped = true; }  // Вниз-вправо
        else if (dx < 0 && dy > 0) { _currentBaseDir = "se"; _isFlipped = false; } // Вниз-влево
        else if (dx > 0 && dy < 0) { _currentBaseDir = "ne"; _isFlipped = false; } // Вверх-вправо
        else if (dx < 0 && dy < 0) { _currentBaseDir = "ne"; _isFlipped = true; }  // Вверх-влево
        
        // Обработка движения строго по осям (выбираем наиболее подходящую базу)
        else if (dx > 0 && dy == 0) { _currentBaseDir = "se"; _isFlipped = true; }  // Строго вправо
        else if (dx < 0 && dy == 0) { _currentBaseDir = "ne"; _isFlipped = true; } // Строго влево
        else if (dx == 0 && dy > 0) { _currentBaseDir = "se"; _isFlipped = false; } // Строго вниз
        else if (dx == 0 && dy < 0) { _currentBaseDir = "ne"; _isFlipped = false; } // Строго вверх
    }

    private void DetermineDirectionLocal(Vector2I target, Vector2I current)
    {
        int dx = target.X - current.X;
        int dy = target.Y - current.Y;

        if (dx > 0 && dy > 0)      { _currentBaseDir = "se"; _isFlipped = true; }
        else if (dx < 0 && dy > 0) { _currentBaseDir = "se"; _isFlipped = false; }
        else if (dx > 0 && dy < 0) { _currentBaseDir = "ne"; _isFlipped = false; }
        else if (dx < 0 && dy < 0) { _currentBaseDir = "ne"; _isFlipped = true; }
        
        else if (dx > 0 && dy == 0) { _currentBaseDir = "se"; _isFlipped = true; }
        else if (dx < 0 && dy == 0) { _currentBaseDir = "ne"; _isFlipped = true; }
        else if (dx == 0 && dy > 0) { _currentBaseDir = "se"; _isFlipped = false; }
        else if (dx == 0 && dy < 0) { _currentBaseDir = "ne"; _isFlipped = false; }
    }
}