using Godot;
using System;
using System.Threading.Tasks;

public partial class Tile : Panel
{
    public Vector2I GridPosition { get; set; }
    
    // Состояние
    public TileStage Stage { get; set; } = TileStage.Intact;
    public TileAction Action { get; set; } = TileAction.None;
    
    // HP и прогресс
    public float MaxHP { get; set; }
    public float CurrentHP { get; set; }
    public float ExtractionProgress { get; set; }
    
    public TileLoot _loot;

    // Набор тайлов локации ("" — луг) и хеши для выбора вариантов из него.
    // Сколько вариантов у каждой стадии, определяется по файлам набора (DigTileSet).
    private string _tileSet = "";
    private int _hashIntact, _hashDug1, _hashDug2, _hashEmpty;

    // Визуальные элементы
    private Sprite2D _dirtSprite;
    private AnimatedSprite2D _diggerSprite;
    private AnimatedSprite2D _extractorSprite;

        private AnimatedSprite2D _bulldozerSprite;
    private Sprite2D _findingSprite;
    private Sprite2D _stickerSprite;
    private Sprite2D _glowSprite;
    private ToolArrow _toolArrow;
    private Tween _glowTween;
    private static Texture2D _glowTexture;
    private ProgressBar _progressBar;
    private Label _statusLabel;

    private const float TileWidth = 128f;
    private const float TileHeight = 74f;

    public override void _Ready()
    {
        var emptyStyle = new StyleBoxEmpty();
        AddThemeStyleboxOverride("panel", emptyStyle);

        CustomMinimumSize = new Vector2(128, 128);
        Size = new Vector2(128, 128);
        MouseFilter = MouseFilterEnum.Ignore;
        
        _dirtSprite = new Sprite2D();
        _dirtSprite.Position = new Vector2(64, 64);
        AddChild(_dirtSprite);

        _diggerSprite = new AnimatedSprite2D();
        _diggerSprite.Position = new Vector2(64, 64);
        _diggerSprite.ZIndex = 2;
        
        var diggerFrames = new SpriteFrames();
        diggerFrames.ClearAll();
        diggerFrames.AddAnimation("digging");
        diggerFrames.SetAnimationSpeed("digging", 8);
        diggerFrames.SetAnimationLoop("digging", true);
        
        _diggerSprite.SpriteFrames = diggerFrames;
        AddChild(_diggerSprite);
        _diggerSprite.Visible = false;

        _extractorSprite = new AnimatedSprite2D();
        _extractorSprite.Position = new Vector2(64, 64);
        _extractorSprite.ZIndex = 3;
        
        var extractorFrames = new SpriteFrames();
        extractorFrames.ClearAll();
        extractorFrames.AddAnimation("extracting");
        extractorFrames.SetAnimationSpeed("extracting", 8);
        extractorFrames.SetAnimationLoop("extracting", true);
        
        _extractorSprite.SpriteFrames = extractorFrames;
        AddChild(_extractorSprite);
        _extractorSprite.Visible = false;

        // Звук лопаты/кирки в момент удара о землю (кадр зависит от набора анимации)
        _diggerSprite.FrameChanged += () =>
        {
            if (_diggerSprite.Visible && _diggerSprite.IsPlaying()
                && _diggerSprite.Frame == HitFrame(DiggerHitFrames, _diggerSet, _diggerSprite))
                AudioManager.Instance?.PlayAt("shovel", _diggerSprite);
        };
        _extractorSprite.FrameChanged += () =>
        {
            if (_extractorSprite.Visible && _extractorSprite.IsPlaying()
                && _extractorSprite.Frame == HitFrame(ExtractorHitFrames, _extractorSet, _extractorSprite))
                AudioManager.Instance?.PlayAt("pickaxe", _extractorSprite);
        };

        // Золотое свечение под находкой, которую можно забрать. Добавляется
        // раньше спрайта находки, поэтому при том же ZIndex рисуется под ним.
        _glowSprite = new Sprite2D();
        _glowSprite.Texture = GetGlowTexture();
        _glowSprite.Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add };
        _glowSprite.ZIndex = 1;
        _glowSprite.Visible = false;
        AddChild(_glowSprite);

        // Стрелка "сюда можно применить выбранный инструмент"
        _toolArrow = new ToolArrow { ZIndex = 100, Visible = false };
        AddChild(_toolArrow);

        _findingSprite = new Sprite2D();
        _findingSprite.Position = new Vector2(64, 64);
        _findingSprite.ZIndex = 1;
        _findingSprite.Visible = false;
        AddChild(_findingSprite);

        // Кость в земле (до извлечения): наклейка на верхнюю грань плитки
        _stickerSprite = new Sprite2D();
        _stickerSprite.ZIndex = 1;
        _stickerSprite.Visible = false;
        _stickerSprite.TextureFilter = TextureFilterEnum.Nearest;
        AddChild(_stickerSprite);

         _bulldozerSprite = new AnimatedSprite2D();
        _bulldozerSprite.ZIndex = 4; // Поверх всех остальных
        _bulldozerSprite.Visible = false;
        
        var bulldozerFrames = new SpriteFrames();
        bulldozerFrames.ClearAll();
        bulldozerFrames.AddAnimation("moving");
        bulldozerFrames.SetAnimationSpeed("moving", 12); // 12 FPS
        bulldozerFrames.SetAnimationLoop("moving", false); // Один прогон, не в цикле
        
        _bulldozerSprite.SpriteFrames = bulldozerFrames;
        AddChild(_bulldozerSprite);

        _progressBar = new ProgressBar();
        _progressBar.Size = new Vector2(100, 12);
        _progressBar.Position = new Vector2(14, 100);
        _progressBar.MaxValue = 100;
        _progressBar.Visible = false;
        AddChild(_progressBar);

        _statusLabel = new Label();
        _statusLabel.Size = new Vector2(128, 20);
        _statusLabel.Position = new Vector2(0, 0);
        _statusLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _statusLabel.AddThemeFontSizeOverride("font_size", 12);
        _statusLabel.Visible = false;
        AddChild(_statusLabel);

        UpdateVisuals();
    }

    // ===== ИНИЦИАЛИЗАЦИЯ =====

    public void Initialize(int x, int y, float baseHp, float hpGrowth, string locationId, bool rollLoot = true)
    {
        GridPosition = new Vector2I(x, y);
        MaxHP = (float)Math.Round(baseHp * Math.Pow(hpGrowth, y));
        CurrentHP = MaxHP;
        ExtractionProgress = 0;

        DiggingManager.Instance.RegisterTile(this);

        _tileSet = DigTileSet.ForLocation(locationId);
        GenerateVariants();
        LootRolled = rollLoot;
        if (rollLoot)
        {
            RollLoot(locationId);
        }
        
        UpdatePosition();
        UpdateVisuals();
    }

    public override void _ExitTree()
    {
        DiggingManager.Instance.UnregisterTile(this);
    }

      /// Кость, которую нужно извлечь. Видна на Dug1 и Dug2.
    public bool HasExtractableFinding =>
        _loot != null &&
        _loot.IsBone &&
        !_loot.Collected &&
        Stage >= _loot.RevealedAtStage &&
        Stage != TileStage.FullyDug;
    
    /// Находка, которую можно собрать кликом. Обычные находки видны на Dug1,
    /// Dug2, FullyDug. Кость становится собираемой только после извлечения:
    /// извлекатель переводит плитку в FullyDug, и кость остаётся лежать на ней.
    public bool HasCollectableFinding =>
        _loot != null &&
        !_loot.Collected &&
        Stage >= _loot.RevealedAtStage &&
        (!_loot.IsBone || Stage == TileStage.FullyDug);

    /// <summary>Бросался ли уже для плитки случайный лут (сохраняется).</summary>
    public bool LootRolled { get; set; }

    /// <summary>Бросить лут сейчас — для плиток, созданных во время обучения.</summary>
    public void RollLootNow(string locationId)
    {
        LootRolled = true;
        RollLoot(locationId);
        UpdateVisuals();
    }

    private void RollLoot(string locationId)
    {
        var location = GameData.GetLocation(locationId);
        if (location == null) return;

        foreach (var entry in location.LootTable)
        {
            // Режим разработчика: кости выпадают в 5 раз чаще
            float chance = entry.DropChance;
            if (DevMode.Instance.HighDropChance && entry.Resource is FossilDefinition boneDef && boneDef.Type == ResourceType.Bone)
            {
                chance = Mathf.Min(1f, chance * 5f);
            }

            if (GD.Randf() < chance)
            {
                string resourceId = entry.Resource.Id;
                int amount = 1;
                
                if (entry.Resource is MineralDefinition mineral)
                {
                    amount = GD.RandRange(mineral.MinDropAmount, mineral.MaxDropAmount);
                }
                
                // Определяем, является ли это костью
                bool isBone = entry.Resource is FossilDefinition fossil 
                              && fossil.Type == ResourceType.Bone;
                
                // Определяем стадию обнаружения
                TileStage revealedAt;
                if (isBone)
                {
                    // Кости видны только на Dug1 или Dug2
                    revealedAt = GD.Randf() < 0.5f ? TileStage.Dug1 : TileStage.Dug2;
                }
                else
                {
                    // Находки могут быть на любой стадии
                    float roll = GD.Randf();
                    if (roll < 0.33f)
                        revealedAt = TileStage.Dug1;
                    else if (roll < 0.66f)
                        revealedAt = TileStage.Dug2;
                    else
                        revealedAt = TileStage.FullyDug;
                }
                
                _loot = new TileLoot
                {
                    ResourceId = resourceId,
                    Amount = amount,
                    IsBone = isBone,
                    RevealedAtStage = revealedAt,
                    Collected = false
                };
                
                return;
            }
        }
    }

    // ===== ЛОГИКА КОПАНИЯ =====

    public void ApplyDiggingDamage(float damage)
    {
        if (Action != TileAction.Digging) return;
        if (Stage == TileStage.FullyDug) return;
        
        // Нельзя копать, если есть кость — нужно извлечь
        if (HasExtractableFinding) return;

        CurrentHP -= damage;

        if (CurrentHP <= 0)
        {
            CurrentHP = 0;
            Action = TileAction.None;
            AdvanceStage();
        }

        UpdateVisuals();
        SaveSystem.Instance?.MarkDirty();
    }

    /// Переход на следующую стадию раскопок
    private void AdvanceStage()
    {
        switch (Stage)
        {
            case TileStage.Intact:
                Stage = TileStage.Dug1;
                break;
            case TileStage.Dug1:
                Stage = TileStage.Dug2;
                break;
            case TileStage.Dug2:
                Stage = TileStage.FullyDug;
                QuestSystem.Instance.OnTileFullyDug();
                break;
        }
        
        // Сбрасываем HP для новой стадии
        CurrentHP = MaxHP;
        MaxHP *= 1.15f;
        
        // Логируем обнаружение лута
        if (HasExtractableFinding)
        {
            GD.Print($"[Tile] 🦴 Обнаружена кость: {_loot.ResourceId} (стадия {Stage})");
        }
        else if (HasCollectableFinding)
        {
            GD.Print($"[Tile] 💎 Обнаружена находка: {_loot.ResourceId} (стадия {Stage})");
        }
    }

    // ===== ЛОГИКА ИЗВЛЕЧЕНИЯ (кости) =====

    public void ApplyExtractionProgress(float progress)
    {
        if (Action != TileAction.Extracting) return;
        if (!HasExtractableFinding) return;

        ExtractionProgress += progress;

        if (ExtractionProgress >= MaxHP)
        {
            ExtractionProgress = 0;
            Action = TileAction.None;
            
            if (_loot != null)
            {
                GD.Print($"[Tile] 🦴 Извлечено: {_loot.ResourceId} x{_loot.Amount} — лежит на плитке, ждёт сбора");
            }

            // После извлечения плитка выкопана до конца, а кость остаётся лежать
            // на ней (HasCollectableFinding) — в инвентарь она попадёт по тапу,
            // как конкреции и золото (см. CollectFinding).
            Stage = TileStage.FullyDug;
            QuestSystem.Instance.OnTileFullyDug();

            UpdateVisuals();
            SaveSystem.Instance?.MarkDirty();
        }
    }

    // ===== СБОР НАХОДОК (клик) =====

    public void CollectFinding()
    {
        if (!HasCollectableFinding) return;
        if (_loot == null) return;

        // Запоминаем, как находка выглядит на экране, до того как спрайт спрячется:
        // отсюда стартует анимация полёта в верхнюю плашку.
        Texture2D flyTexture = _findingSprite.Texture;
        Transform2D onScreen = _findingSprite.GetGlobalTransformWithCanvas();
        float flySize = flyTexture != null ? flyTexture.GetWidth() * onScreen.Scale.X : 48f;
        string resourceId = _loot.ResourceId;

        _loot.WasNew = InventorySystem.Instance.AddItem(_loot.ResourceId, _loot.Amount);
        if (_loot.WasNew) AudioManager.Instance?.Play("rare_find");
        GD.Print($"[Tile] ✅ Собрана находка: {_loot.ResourceId} x{_loot.Amount}{(_loot.WasNew ? " (NEW)" : "")}");

        if (_loot.IsBone) QuestSystem.Instance.OnBoneExtracted(); // кость попала на склад

        _loot.Collected = true;
        Action = TileAction.None;
        
        // Тайл остаётся в текущей стадии
        
        UpdateVisuals();
        SaveSystem.Instance?.MarkDirty();

        // Счётчик в плашке обновится, когда находка до неё долетит
        var digSite = GetParent() as DigSite;
        digSite?.PlayLootFlyAnimation(flyTexture, onScreen.Origin, flySize, resourceId,
            isFinal: !TutorialSystem.Instance.ControlsLoot && digSite.IsFieldComplete());
    }

    // ===== ЭКСКАВАТОР =====

        // === ИЗМЕНЕНО: async void -> async Task<bool> ===
    public async Task<bool> TryUseExcavator()
    {
        if (Stage != TileStage.Intact) return false;
        if (Action != TileAction.None) return false;

        int cost = ExcavatorCost;
        if (!Wallet.Instance.SpendCoins(cost))
        {
            GD.Print("[Tile] Недостаточно монет для экскаватора!");
            return false; // Возвращаем false при неудаче
        }

        // === Запускаем анимацию экскаватора ===
        LoadBulldozerAnimation();
        
        float startX = 108f;  // 128 - 20 (отступ справа)
        float endX = 20f;     // 0 + 20 (отступ слева)
        float centerY = 34f;  // 64 - 30 (поднято выше)
                
        _bulldozerSprite.Position = new Vector2(startX, centerY);
        _bulldozerSprite.Visible = true;
        _bulldozerSprite.Play("moving");
        AudioManager.Instance?.PlayFor("bulldozer", _bulldozerSprite, 1.1f, 0.35f);
        
        var tween = CreateTween();
        tween.TweenProperty(_bulldozerSprite, "position:x", endX, 1.0f); 
        
        await ToSignal(tween, "finished");
        
        _bulldozerSprite.Visible = false;
        _bulldozerSprite.Stop();
        
        // === Меняем стадию ===
        Stage = TileStage.Dug1;
        CurrentHP = MaxHP;
        MaxHP *= 1.15f;
        
        if (HasExtractableFinding)
        {
            GD.Print($"[Tile] 🚜 Экскаватор обнаружил кость: {_loot.ResourceId}");
        }
        else if (HasCollectableFinding)
        {
            GD.Print($"[Tile] 🚜 Экскаватор обнаружил находку: {_loot.ResourceId}");
        }
        else
        {
            GD.Print("[Tile] 🚜 Экскаватор снял верхний слой. Ничего не найдено.");
        }

        UpdateVisuals();
        SaveSystem.Instance?.MarkDirty();
        
        return true; // Возвращаем true при успехе
    }

    // ===== ВИЗУАЛ =====

    public void UpdateVisuals()
    {
        // Статичный спрайт земли
        string texturePath = GetTextureForStage();
        if (!string.IsNullOrEmpty(texturePath) && ResourceLoader.Exists(texturePath))
        {
            _dirtSprite.Texture = GD.Load<Texture2D>(texturePath);
        } else
    {
        // === НОВОЕ: Если текстура не найдена, логируем и ставим дефолт ===
        GD.PrintErr($"[Tile] ⚠️ Текстура не найдена: '{texturePath}' для Stage={Stage}. Ставлю дефолт.");
        string fallback = Stage == TileStage.FullyDug 
            ? "res://assets/tiles/empty_1.png" 
            : "res://assets/tiles/intact_1.png";
        if (ResourceLoader.Exists(fallback))
        {
            _dirtSprite.Texture = GD.Load<Texture2D>(fallback);
        }
    }

        // Анимация копателя
        if (Action == TileAction.Digging)
        {
            LoadDiggerAnimation();
            _diggerSprite.Play("digging");
            _diggerSprite.Visible = true;
            
            float diggerY = Stage switch
            {
                TileStage.Intact => 20f,
                TileStage.Dug1 => 30f,
                TileStage.Dug2 => 45f,
                _ => 30f
            };
            _diggerSprite.Position = new Vector2(64, diggerY);
        }
        else
        {
            _diggerSprite.Stop();
            _diggerSprite.Visible = false;
        }

        // Анимация извлекателя
        if (Action == TileAction.Extracting)
        {
            LoadExtractorAnimation();
            _extractorSprite.Play("extracting");
            _extractorSprite.Visible = true;
            
            float extractorY = Stage switch
            {
                TileStage.Dug1 => 30f,
                TileStage.Dug2 => 45f,
                _ => 35f
            };
            _extractorSprite.Position = new Vector2(64, extractorY);
        }
        else
        {
            _extractorSprite.Stop();
            _extractorSprite.Visible = false;
        }

        // Прогресс-бар
        if (Action == TileAction.Digging || Action == TileAction.Extracting)
        {
            _progressBar.Visible = true;
            if (Action == TileAction.Digging)
            {
                _progressBar.Value = (1f - CurrentHP / MaxHP) * 100f;
            }
            else if (Action == TileAction.Extracting)
            {
                _progressBar.Value = (ExtractionProgress / MaxHP) * 100f;
            }
        }
        else
        {
            _progressBar.Visible = false;
        }

        // Кость ещё в земле — наклейка "кость в раскопе" на верхней грани
        string stickerPath = HasExtractableFinding ? FossilStickers.Find(_loot.ResourceId, _tileSet, HashCoordinates(GridPosition.X, GridPosition.Y, 13)) : null;
        // Наклейка — это картинка плитки 128×128 с пятном земли. Старые картинки
        // кости в той же папке dig/ (другого размера) показываются по-старому.
        Texture2D stickerTex = stickerPath != null ? GD.Load<Texture2D>(stickerPath) : null;
        if (stickerTex != null && (stickerTex.GetWidth() != 128 || stickerTex.GetHeight() != 128))
        {
            stickerTex = null;
            stickerPath = null;
        }
        if (stickerPath != null)
        {
            _stickerSprite.Texture = stickerTex;
            // Пятно земли на наклейке — по центру холста 128×128; ставим его
            // в центр верхней грани текущей стадии
            _stickerSprite.Position = TopFaceCenter;
            _stickerSprite.Visible = true;
        }
        else
        {
            _stickerSprite.Visible = false;
        }

        // Находка (кость или собираемый предмет)
        if (stickerPath != null)
        {
            _findingSprite.Visible = false;
        }
        else if ((HasExtractableFinding || HasCollectableFinding) && _loot != null)
        {
            // Извлечённая кость лежит на плитке уже "чистой" — её обычным
            // спрайтом, а не видом "в земле"
            string findingPath = (_loot.IsBone && Stage == TileStage.FullyDug)
                ? GetResourceIconPath(_loot.ResourceId)
                : GetDigTextureForFinding(_loot.ResourceId);
            if (ResourceLoader.Exists(findingPath))
            {
                _findingSprite.Texture = GD.Load<Texture2D>(findingPath);
                _findingSprite.Visible = true;
                
                float targetSize = 64f / 1.5f;
                float raiseOffset = 10f;
                
                if (_findingSprite.Texture.GetWidth() > targetSize)
                {
                    float scale = targetSize / _findingSprite.Texture.GetWidth();
                    _findingSprite.Scale = new Vector2(scale, scale);
                }
                else
                {
                    _findingSprite.Scale = new Vector2(1f / 1.5f, 1f / 1.5f);
                }
                
                _findingSprite.Position = new Vector2(64, 64 - raiseOffset);
            }
        }
        else
        {
            _findingSprite.Visible = false;
        }

        // Свечение — только у того, что уже можно забрать тапом
        SetGlowActive(HasCollectableFinding && _findingSprite.Visible);

        // Значки кирки/молотка над плиткой убраны: по рабочему и так видно,
        // что на плитке идёт работа
        _statusLabel.Visible = false;
    }

    // ===== ЗОЛОТОЕ СВЕЧЕНИЕ =====

    /// <summary>
    /// Мягкое круглое пятно (радиальный градиент от золотого к прозрачному).
    /// Генерируется кодом один раз на все плитки — отдельная картинка не нужна.
    /// </summary>
    private static Texture2D GetGlowTexture()
    {
        if (_glowTexture != null) return _glowTexture;

        var gradient = new Gradient();
        gradient.Offsets = new float[] { 0f, 0.35f, 1f };
        gradient.Colors = new Color[]
        {
            new Color(1.0f, 0.92f, 0.55f, 0.95f),
            new Color(1.0f, 0.78f, 0.20f, 0.55f),
            new Color(1.0f, 0.70f, 0.10f, 0.0f)
        };

        _glowTexture = new GradientTexture2D
        {
            Gradient = gradient,
            Width = 128,
            Height = 128,
            Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new Vector2(0.5f, 0.5f),
            FillTo = new Vector2(1.0f, 0.5f)
        };
        return _glowTexture;
    }

    private void SetGlowActive(bool active)
    {
        if (_glowSprite == null) return;

        if (!active)
        {
            _glowTween?.Kill();
            _glowTween = null;
            _glowSprite.Visible = false;
            return;
        }

        _glowSprite.Position = _findingSprite.Position;
        if (_glowSprite.Visible && _glowTween != null) return; // уже пульсирует

        _glowSprite.Visible = true;

        // Пятно чуть сплюснуто по вертикали — под изометрию плитки
        var small = new Vector2(0.78f, 0.60f);
        var big = new Vector2(1.00f, 0.78f);
        _glowSprite.Scale = small;
        _glowSprite.Modulate = new Color(1f, 1f, 1f, 0.65f);

        _glowTween = CreateTween().SetLoops();
        _glowTween.SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        _glowTween.TweenProperty(_glowSprite, "scale", big, 0.8f);
        _glowTween.Parallel().TweenProperty(_glowSprite, "modulate:a", 1.0f, 0.8f);
        _glowTween.TweenProperty(_glowSprite, "scale", small, 0.8f);
        _glowTween.Parallel().TweenProperty(_glowSprite, "modulate:a", 0.65f, 0.8f);
    }

    private string GetTextureForStage()
    {
        string path = Stage switch
        {
            TileStage.Dug1 => DigTileSet.Variant(_tileSet, "dug1", _hashDug1),
            TileStage.Dug2 => DigTileSet.Variant(_tileSet, "dug2", _hashDug2),
            TileStage.FullyDug => DigTileSet.Variant(_tileSet, "empty", _hashEmpty),
            _ => DigTileSet.Variant(_tileSet, "intact", _hashIntact)
        };
        
        // === ДИАГНОСТИКА ===
        if (!ResourceLoader.Exists(path))
        {
            GD.PrintErr($"[Tile] ❌ Текстура не найдена: {path} (Stage={Stage}, набор='{_tileSet}')");
        }
        
        return path;
    }

    private string GetDigTextureForFinding(string resourceId)
    {
        var resource = GameData.GetResource(resourceId);
        
        if (resource is FossilDefinition fossil && !string.IsNullOrEmpty(fossil.CollectionId))
        {
            string partName = fossil.Id.Replace($"{fossil.CollectionId}_", "");
            
            string specificPath = $"res://assets/museum/items/{fossil.CollectionId}/dig/{partName}.png";
            if (ResourceLoader.Exists(specificPath)) return specificPath;
            
            string commonPath = $"res://assets/tiles/common/{partName}.png";
            if (ResourceLoader.Exists(commonPath)) return commonPath;
        }
        else
        {
            string commonPath = $"res://assets/tiles/common/{resourceId}.png";
            if (ResourceLoader.Exists(commonPath)) return commonPath;
        }
        
        return GetResourceIconPath(resourceId);
    }

    private string GetResourceIconPath(string resourceId)
    {
        var resource = GameData.GetResource(resourceId);
        
        if (resource is ConcretionDefinition)
        {
            string shortName = resourceId.Replace("_concretion", "");
            return $"res://assets/museum/items/common/concretion/{shortName}_1.png";
        }

        var collection = GameData.GetCollection(resourceId);
        if (collection != null) return collection.TexturePath;

        if (resource is FossilDefinition fossil && !string.IsNullOrEmpty(fossil.CollectionId))
        {
            string partName = fossil.Id.Replace($"{fossil.CollectionId}_", "");
            return $"res://assets/museum/items/{fossil.CollectionId}/{partName}.png";
        }

        if (resource is FossilDefinition standaloneFossil && standaloneFossil.VariantCount > 1)
        {
            string variantPath = $"res://assets/museum/items/common/{resourceId}/1.png";
            if (ResourceLoader.Exists(variantPath)) return variantPath;
        }

        string commonPath = $"res://assets/museum/items/common/{resourceId}.png";
        if (ResourceLoader.Exists(commonPath)) return commonPath;

        return "res://icon.svg";
    }

    // Какой набор анимации загружен в спрайт рабочего (чтобы не грузить заново)
    private string _loadedDiggerKey = "";
    private string _loadedExtractorKey = "";

    // Номер загруженного набора анимации — по нему выбирается кадр звука удара
    private int _diggerSet = 1;
    private int _extractorSet = 1;

    // Кадр (с 0), на котором лопата/кирка касается земли, для каждого набора.
    // Звук лопаты начинается чуть раньше касания: пик хруста — через ~0.25 с от начала файла.
    private static readonly System.Collections.Generic.Dictionary<int, int> DiggerHitFrames = new() { [1] = 7, [2] = 5 };
    private static readonly System.Collections.Generic.Dictionary<int, int> ExtractorHitFrames = new() { [1] = 5, [2] = 6 };

    private static int HitFrame(System.Collections.Generic.Dictionary<int, int> table, int set, AnimatedSprite2D sprite)
    {
        if (table.TryGetValue(set, out int frame)) return frame;
        // Новый набор без настройки — примерно на 60% цикла
        int count = sprite.SpriteFrames.GetFrameCount(sprite.Animation);
        return Mathf.Max(0, (int)(count * 0.6f));
    }

    private void LoadDiggerAnimation()
    {
        int set = WorkerAnimations.PickSet(WorkerAnimations.Digger, _tileSet, HashCoordinates(GridPosition.X, GridPosition.Y, 7));
        _diggerSet = set;
        string key = $"{_tileSet}|{set}";
        if (_loadedDiggerKey == key) return;

        WorkerAnimations.Fill(_diggerSprite.SpriteFrames, "digging", WorkerAnimations.Digger, _tileSet, set);
        _loadedDiggerKey = key;
    }

    private void LoadExtractorAnimation()
    {
        int set = WorkerAnimations.PickSet(WorkerAnimations.Extractor, _tileSet, HashCoordinates(GridPosition.X, GridPosition.Y, 8));
        _extractorSet = set;
        string key = $"{_tileSet}|{set}";
        if (_loadedExtractorKey == key) return;

        WorkerAnimations.Fill(_extractorSprite.SpriteFrames, "extracting", WorkerAnimations.Extractor, _tileSet, set);
        _loadedExtractorKey = key;
    }

        private void LoadBulldozerAnimation()
    {
        var spriteFrames = _bulldozerSprite.SpriteFrames;
        
        if (spriteFrames.GetFrameCount("moving") >= 8)
        {
            return;
        }

        spriteFrames.Clear("moving");

        for (int i = 1; i <= 8; i++)
        {
            string framePath = $"res://assets/dig/bulldozer/1_{i}.png";
            if (ResourceLoader.Exists(framePath))
            {
                var texture = GD.Load<Texture2D>(framePath);
                spriteFrames.AddFrame("moving", texture);
            }
        }
    }

       private void UpdatePosition()
    {
        float isoX = (GridPosition.X - GridPosition.Y) * (TileWidth / 2f);
        float isoY = (GridPosition.X + GridPosition.Y) * (TileHeight / 2f);
        float verticalOffset = (128f - TileHeight) / 2f;
        
        Position = new Vector2(isoX, isoY - verticalOffset);
        ZIndex = GridPosition.X + GridPosition.Y;
        
        // === ОТЛАДКА: выводим позицию для сравнения ===
        if (GridPosition.X == 0 && GridPosition.Y == 0) // Первый тайл поля
        {
            GD.Print($"[Tile] Тайл ({GridPosition.X},{GridPosition.Y}): позиция = {Position}");
        }
    }

    // ===== СТРЕЛКА ДОСТУПНОСТИ =====

    // Высота боковой стенки плитки по стадиям (как в наборах тайлов)
    private int SideHeight => Stage switch
    {
        TileStage.Dug1 => 30,
        TileStage.Dug2 => 20,
        TileStage.FullyDug => 10,
        _ => 40
    };

    /// <summary>
    /// Центр верхней грани плитки в её локальных координатах. Картинка 128x128
    /// выровнена по центру спрайта, грань — ромб 128x64 над стенкой.
    /// </summary>
    private Vector2 TopFaceCenter => new Vector2(64f, (128 - 64 - SideHeight) / 2f + 32f);

    public override void _Process(double delta)
    {
        bool show = CanApplyCurrentTool();
        if (_toolArrow.Visible != show) _toolArrow.Visible = show;
        if (show) _toolArrow.Position = TopFaceCenter + new Vector2(0, -6f);
    }

    private bool CanApplyCurrentTool()
    {
        var tool = DiggingUI.Instance?.SelectedTool;
        if (tool == null) return false;

        switch (tool)
        {
            case WorkerType.Digger:
                // Можно копать, если нет кости (кость блокирует копание) и есть свободный копатель
                return (Stage == TileStage.Intact || Stage == TileStage.Dug1 || Stage == TileStage.Dug2)
                    && Action == TileAction.None
                    && !HasExtractableFinding
                    && DiggingManager.Instance.GetActiveDiggersCount() < DiggingManager.Instance.GetMaxDiggers();

            case WorkerType.Extractor:
                // Извлекатель работает только с костями
                return HasExtractableFinding
                    && Action == TileAction.None
                    && DiggingManager.Instance.GetActiveExtractorsCount() < DiggingManager.Instance.GetMaxExtractors();

            case WorkerType.Excavator:
                return Stage == TileStage.Intact && Action == TileAction.None
                    && DiggingManager.Instance.IsExcavatorUnlocked()
                    && Wallet.Instance.GetCoins() >= ExcavatorCost;
                
            default:
                return false;
        }
    }

    // ===== ПРИМЕНЕНИЕ ИНСТРУМЕНТА =====

    private const int ExcavatorCost = 100;

    public void ApplySelectedTool()
    {
        var selectedTool = DiggingUI.Instance?.SelectedTool;
        if (selectedTool == null) return;

        // Та же проверка, что решает, показывать ли стрелку: если стрелки над
        // плиткой нет, инструмент к ней и не применяется (раньше подсветка и
        // применение проверяли разное — плитка зеленела, а работа не начиналась)
        if (!CanApplyCurrentTool()) return;

        if (selectedTool == WorkerType.Digger)
        {
            if (DiggingManager.Instance.GetActiveDiggersCount() >= DiggingManager.Instance.GetMaxDiggers())
            {
                GD.Print("[Tile] ⚠️ Достигнут лимит копателей!");
                return;
            }

            if (Stage == TileStage.Intact || Stage == TileStage.Dug1 || Stage == TileStage.Dug2)
            {
                if (HasExtractableFinding)
                {
                    GD.Print("[Tile] ⚠️ Сначала извлеките кость!");
                    return;
                }
                
                // Обучение: что лежит под плиткой, решается в момент первого копка
                TutorialSystem.Instance.OnTileDigStarted(this);

                Action = TileAction.Digging;
                QuestSystem.Instance.OnDiggerAssigned();
                UpdateVisuals();

                // Пока есть свободные копатели, инструмент остаётся выбранным:
                // следующего можно отправить тапом по новой плитке, не нажимая
                // кнопку ещё раз. Выбор снимается, когда заняты все.
                if (DiggingManager.Instance.GetActiveDiggersCount() >= DiggingManager.Instance.GetMaxDiggers())
                {
                    DiggingUI.Instance.ClearSelection();
                }
            }
        }
        else if (selectedTool == WorkerType.Extractor)
        {
            if (DiggingManager.Instance.GetActiveExtractorsCount() >= DiggingManager.Instance.GetMaxExtractors())
            {
                GD.Print("[Tile] ⚠️ Достигнут лимит извлекателей!");
                return;
            }

            if (HasExtractableFinding)
            {
                Action = TileAction.Extracting;
                UpdateVisuals();

                // То же для извлекателей: выбор держится, пока есть свободные
                if (DiggingManager.Instance.GetActiveExtractorsCount() >= DiggingManager.Instance.GetMaxExtractors())
                {
                    DiggingUI.Instance.ClearSelection();
                }
            }
            else
            {
                GD.Print("[Tile] ⚠️ Здесь нет кости для извлечения");
            }
        }
        else if (selectedTool == WorkerType.Excavator)
        {
            UseExcavatorAsync();
        }
    }

        private async void UseExcavatorAsync()
    {
        bool success = await TryUseExcavator();
        if (success)
        {
            DiggingUI.Instance?.ClearSelection();
        }
    }

    // ===== ГЕОМЕТРИЯ =====

    public bool IsPointInsideShape(Vector2 point)
    {
        Vector2 localPoint = point - Position;
        // Ромб верхней грани там, где он нарисован: раньше центр был в (64, 64),
        // на 20 px ниже грани нетронутой плитки, и тап по верхней части грани
        // попадал в соседнюю плитку
        Vector2 center = TopFaceCenter;
        
        float halfWidth = 64f;
        float halfHeight = 32f;
        
        float dx = Mathf.Abs(localPoint.X - center.X);
        float dy = Mathf.Abs(localPoint.Y - center.Y);
        
        return (dx / halfWidth) + (dy / halfHeight) <= 1.0f;
    }

        /// <summary>
    /// Детерминированный хеш координат. Всегда возвращает одно и то же значение
    /// для одних и тех же (x, y, salt), что гарантирует стабильность вариантов
    /// при перезагрузке сохранения.
    /// </summary>
    private static int HashCoordinates(int x, int y, int salt)
    {
        // Хеш на основе простых чисел (классический приём из процедурной генерации)
        long hash = x * 73856093L ^ y * 19349663L ^ salt * 83492791L;
        
        // Берём младшие биты и делаем положительными
        return Mathf.Abs((int)(hash & 0x7FFFFFFF));
    }

    /// <summary>
    /// Вычисляет варианты текстур на основе позиции тайла.
    /// Вызывается один раз при инициализации или загрузке.
    /// </summary>
    private void GenerateVariants()
    {
        // === ДИАГНОСТИКА ===
        GD.Print($"[Tile] GenerateVariants: GridPosition = ({GridPosition.X}, {GridPosition.Y})");
        
        // Хеш от координат: у одной и той же плитки вариант всегда один и тот же
        _hashIntact = HashCoordinates(GridPosition.X, GridPosition.Y, 0);
        _hashDug1 = HashCoordinates(GridPosition.X, GridPosition.Y, 1);
        _hashDug2 = HashCoordinates(GridPosition.X, GridPosition.Y, 2);
        _hashEmpty = HashCoordinates(GridPosition.X, GridPosition.Y, 3);
    }

    public void RegenerateVariants()
    {
        GenerateVariants();
    }
}