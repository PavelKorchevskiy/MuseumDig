using Godot;
using System.Collections.Generic;

public static class GameData
{
    // ===== КАТАЛОГИ РЕСУРСОВ =====
    private static Dictionary<string, ResourceDefinition> _resources;
    private static Dictionary<string, CollectionDefinition> _collections;
    private static Dictionary<string, LocationDefinition> _locations;
    private static Dictionary<string, FossilExhibitDefinition> _fossilExhibits;

        private static Dictionary<string, TicketDefinition> _tickets = new();

    public static void Initialize()
    {
        if (_resources != null) return; // Уже инициализировано

        _resources = new Dictionary<string, ResourceDefinition>();
        _collections = new Dictionary<string, CollectionDefinition>();
        _locations = new Dictionary<string, LocationDefinition>();
        _fossilExhibits = new Dictionary<string, FossilExhibitDefinition>();

        RegisterFossils();
        RegisterFossilExhibits();
        RegisterMinerals();
        RegisterLocations();
        RegisterTickets();
        RegisterTicketsAsResources();

        GD.Print($"[GameData] Loaded: {_resources.Count} resources, {_collections.Count} collections, {_locations.Count} locations");
    }

    // ===== ГЕТТЕРЫ =====
    public static ResourceDefinition GetResource(string id) => _resources.TryGetValue(id, out var def) ? def : null;
    public static CollectionDefinition GetCollection(string id) => _collections.TryGetValue(id, out var def) ? def : null;
    public static LocationDefinition GetLocation(string id) => _locations.TryGetValue(id, out var def) ? def : null;
    
    public static List<LocationDefinition> GetAllLocations() => new List<LocationDefinition>(_locations.Values);
    public static List<CollectionDefinition> GetAllCollections() => new List<CollectionDefinition>(_collections.Values);

    // ===== ОКАМЕНЕЛОСТИ ИЗ ОСКОЛКОВ =====
    public static FossilExhibitDefinition GetFossilExhibit(string id) =>
        id != null && _fossilExhibits.TryGetValue(id, out var def) ? def : null;

    public static List<FossilExhibitDefinition> GetAllFossilExhibits() => new List<FossilExhibitDefinition>(_fossilExhibits.Values);

    public static FossilExhibitDefinition GetFossilExhibitByShard(string shardId) =>
        GetResource(shardId) is FossilShardDefinition shard ? GetFossilExhibit(shard.ExhibitId) : null;

    /// <summary>Окаменелость, осколки которой встречаются в конкрециях этой локации.</summary>
    public static FossilExhibitDefinition GetFossilExhibitForLocation(string locationId)
    {
        if (string.IsNullOrEmpty(locationId)) return null;
        foreach (var def in _fossilExhibits.Values)
        {
            if (def.LocationId == locationId) return def;
        }
        return null;
    }

        public static TicketDefinition GetTicket(string id)
    {
        return _tickets.TryGetValue(id, out var ticket) ? ticket : null;
    }

    public static bool IsTicket(string id)
    {
        return _tickets.ContainsKey(id);
    }

    public static List<TicketDefinition> GetAllTickets()
    {
        return new List<TicketDefinition>(_tickets.Values);
    }

    // ===== РЕГИСТРАЦИЯ ОКАМЕНЕЛОСТЕЙ =====
    private static void RegisterFossils()
    {
        // Группируем по коллекциям для удобства
        RegisterTriceratops();
        RegisterProtoceratops();
        RegisterVelociraptor();
        RegisterTherizinosaurus();
        RegisterIchthyosaurus();
        RegisterPlesiosaurus();
        RegisterAllosaurus();
        RegisterDilophosaurus();
        RegisterDimetrodon();
        RegisterStegosaurus();
        RegisterParasaurolophus();
        RegisterAnkylosaurus();
        RegisterSpinosaurus();
        RegisterCarcharodontosaurus();
        
        // Одиночные находки
        RegisterStandaloneFossils();
        RegisterConcretions();
    }

    private static void RegisterParasaurolophus()
    {
        RegisterDinosaurCollection(
            colId: "parasaurolophus",
            displayName: "Parasaurolophus",
            description: "Parasaurolophus is a genus of hadrosaurid dinosaur with a long, backward-curving cranial crest. It lived in western North America about 76.5 to 73 million years ago; the first skeleton was found in Alberta, Canada, in 1920.",
            locationId: "canada",
            rarity: Rarity.Uncommon,
            size: new Vector2I(3, 3),
            parts: new[] { "skull", "body_front", "body_back", "tail" }
        );
    }

    private static void RegisterAnkylosaurus()
    {
        RegisterDinosaurCollection(
            colId: "ankylosaurus",
            displayName: "Ankylosaurus",
            description: "Ankylosaurus is a genus of armored dinosaur with a massive tail club. It lived at the very end of the Cretaceous, about 68 to 66 million years ago, in western North America, including Alberta, Canada.",
            locationId: "canada",
            rarity: Rarity.Rare,
            size: new Vector2I(3, 3),
            parts: new[] { "skull", "body_front", "body_back", "tail" }
        );
    }

    private static void RegisterSpinosaurus()
    {
        RegisterDinosaurCollection(
            colId: "spinosaurus",
            displayName: "Spinosaurus",
            description: "Spinosaurus is a genus of large semi-aquatic theropod with a tall sail on its back. It lived in North Africa about 100 to 94 million years ago; many of its remains come from the Kem Kem beds of Morocco.",
            locationId: "kemkem",
            rarity: Rarity.Epic,
            size: new Vector2I(5, 5),
            pieceSellPrice: 80,
            collectionSellPrice: 900,
            parts: new[] { "skull", "body_front", "body_back", "tail_front", "tail_back" }
        );
    }

    private static void RegisterCarcharodontosaurus()
    {
        RegisterDinosaurCollection(
            colId: "carcharodontosaurus",
            displayName: "Carcharodontosaurus",
            description: "Carcharodontosaurus, the \"shark-toothed lizard\", is one of the largest known carnivorous dinosaurs. It lived in North Africa about 100 to 94 million years ago alongside Spinosaurus.",
            locationId: "kemkem",
            rarity: Rarity.Rare,
            size: new Vector2I(5, 5),
            pieceSellPrice: 70,
            collectionSellPrice: 800,
            parts: new[] { "skull", "body_front", "body_back", "tail_front", "tail_back" }
        );
    }

    private static void RegisterTriceratops()
    {
        RegisterDinosaurCollection(
            colId: "triceratops",
            displayName: "Triceratops",
            description: "Triceratops is a genus of ceratopsian dinosaur that lived during the late Maastrichtian age of the Late Cretaceous period, about 69 to 66 million years ago on the island continent of Laramidia, now forming western North America.",
            locationId: "canada",
            rarity: Rarity.Uncommon,
            size: new Vector2I(3, 3)
        );
    }

    private static void RegisterProtoceratops()
    {
        RegisterDinosaurCollection(
            colId: "protoceratops",
            displayName: "Protoceratops",
            description: "Protoceratops is a genus of small protoceratopsid dinosaurs that lived in Asia during the Late Cretaceous, around 75 to 71 million years ago.",
            locationId: "gobi",
            rarity: Rarity.Rare,
            size: new Vector2I(2, 2)
        );
    }

    private static void RegisterVelociraptor()
    {
        RegisterDinosaurCollection(
            colId: "velociraptor",
            displayName: "Velociraptor",
            description: "Velociraptor is a genus of small dromaeosaurid dinosaurs that lived in Asia during the Late Cretaceous epoch, about 75 million to 71 million years ago.",
            locationId: "gobi",
            rarity: Rarity.Rare,
            size: new Vector2I(2, 2)
        );
    }

    private static void RegisterTherizinosaurus()
    {
        RegisterDinosaurCollection(
            colId: "therizinosaurus",
            displayName: "Therizinosaurus",
            description: "Therizinosaurus is a genus of very large therizinosaurid dinosaurs that lived during the Late Cretaceous period in what is now Asia.",
            locationId: "undoria",
            rarity: Rarity.Rare,
            size: new Vector2I(3, 3)
        );
    }

    private static void RegisterIchthyosaurus()
    {
        RegisterDinosaurCollection(
            colId: "ichthyosaurus",
            displayName: "Ichthyosaurus",
            description: "Ichthyosaurus is an extinct genus of ichthyosaurs from the Early Jurassic of Europe.",
            locationId: "undoria",
            rarity: Rarity.Rare,
            size: new Vector2I(2, 2)
        );
    }

    private static void RegisterPlesiosaurus()
    {
        RegisterDinosaurCollection(
            colId: "plesiosaurus",
            displayName: "Plesiosaurus",
            description: "Plesiosaurus is a genus of extinct, large marine sauropterygian reptile that lived during the Early Jurassic.",
            locationId: "undoria",
            rarity: Rarity.Rare,
            size: new Vector2I(3, 3),
            parts: new[] { "skull", "body_front", "body_back", "tail" }
        );
    }

     private static void RegisterAllosaurus()
    {
        RegisterDinosaurCollection(
            colId: "allosaurus",
            displayName: "Allosaurus",
            description: "Allosaurus is a genus of theropod dinosaur that lived 155 to 143 million years ago during the late Jurassic period.",
            locationId: "morrison",
            rarity: Rarity.Uncommon,
            size: new Vector2I(5, 5),
            parts: new[] { "skull", "body_front", "body_back", "tail_front", "tail_back" }
        );
    }

     private static void RegisterDilophosaurus()
    {
        RegisterDinosaurCollection(
            colId: "dilophosaurus",
            displayName: "Dilophosaurus",
            description: "Dilophosaurus is a genus of theropod dinosaurs that lived in what is now North America during the Early Jurassic, about 186 million years ago.",
            locationId: "canada",
            rarity: Rarity.Uncommon,
            size: new Vector2I(2, 2)
        );
    }

     private static void RegisterDimetrodon()
    {
        RegisterDinosaurCollection(
            colId: "dimetrodon",
            displayName: "Dimetrodon",
            description: "Dimetrodon is an extinct genus of sphenacodontid synapsid that lived during the Cisuralian to early Guadalupian epoch of the Permian period, around 294.1–271 million years ago.",
            locationId: "texas",
            rarity: Rarity.Uncommon,
            size: new Vector2I(2, 2)
        );
    }

     private static void RegisterStegosaurus()
    {
        RegisterDinosaurCollection(
            colId: "stegosaurus",
            displayName: "Stegosaurus",
            description: "Stegosaurus is a genus of extinct herbivorous four-legged armored dinosaurs from the Late Jurassic.",
            locationId: "morrison",
            rarity: Rarity.Uncommon,
            size: new Vector2I(5, 5),
            parts: new[] { "skull", "body_front", "body_back", "tail" }
        );
    }

    public static void RegisterStandaloneFossils()
{
    // === СУЩЕСТВУЮЩИЕ (обновлённые) ===
    _resources["dino_tooth"] = new FossilDefinition 
    { 
        Id = "dino_tooth", DisplayName = "Dinosaur Tooth", 
        Description = "A sharp tooth from an unknown dinosaur.", 
        Type = ResourceType.Tooth, Rarity = Rarity.Common,
        BaseSellPrice = 15,
        VariantCount = 2, CanExhibitAlone = true
    };
    
    _resources["dino_egg"] = new FossilDefinition 
    { 
        Id = "dino_egg", DisplayName = "Fossilized Dinosaur Egg", 
        Description = "A perfectly preserved dinosaur egg from the Gobi Desert.", 
        Type = ResourceType.Egg, Rarity = Rarity.Uncommon,
        BaseSellPrice = 40,
        VariantCount = 2, CanExhibitAlone = true
    };
    
    // === НОВЫЕ ===
    _resources["ammonite"] = new FossilDefinition 
    { 
        Id = "ammonite", DisplayName = "Ammonite Fossil", 
        Description = "A beautifully preserved spiral shell from the Jurassic sea.", 
        Type = ResourceType.Bone, Rarity = Rarity.Uncommon,
        BaseSellPrice = 35,
        VariantCount = 2, CanExhibitAlone = true
    };
    
    _resources["trilobite"] = new FossilDefinition 
    { 
        Id = "trilobite", DisplayName = "Trilobite Fossil", 
        Description = "An ancient marine arthropod from the Paleozoic era.", 
        Type = ResourceType.Bone, Rarity = Rarity.Rare,
        BaseSellPrice = 50,
        VariantCount = 2, CanExhibitAlone = true
    };
    
    _resources["amber"] = new FossilDefinition 
    { 
        Id = "amber", DisplayName = "Amber with Inclusion", 
        Description = "Fossilized tree resin with a trapped ancient insect.", 
        Type = ResourceType.Amber, Rarity = Rarity.Rare,
        BaseSellPrice = 80,
        VariantCount = 2, CanExhibitAlone = true
    };
}

    // ===== РЕГИСТРАЦИЯ МИНЕРАЛОВ =====
    private static void RegisterMinerals()
    {
        _resources["gold_nugget"] = new MineralDefinition { Id = "gold_nugget", DisplayName = "Gold Nugget", Description = "A shiny piece of gold.", Type = ResourceType.Gold, Rarity = Rarity.Common, BaseSellPrice = 25, MinDropAmount = 1, MaxDropAmount = 3 };
        _resources["precious_gem"] = new MineralDefinition { Id = "precious_gem", DisplayName = "Precious Gem", Description = "A sparkling gemstone.", Type = ResourceType.Gem, Rarity = Rarity.Uncommon, BaseSellPrice = 60, MinDropAmount = 1, MaxDropAmount = 1 };
    }

    private static void RegisterFossilExhibits()
    {
        // Сколько осколков на каждой картинке-«куче» (assets/museum/items/fossils/<id>/shards):
        // копролит 8 (по 2 на стадию), «Сражающиеся динозавры» 24 (по 6), плезиозавр 20 (по 5).
        // Размер — по подставке на картинке (у плит она вытянута вдоль одной оси).
        // Картинки выровнены так, что нижний угол подставки — по центру холста.
        RegisterFossilExhibit("trex_coprolite", "canada", totalShards: 8, size: new Vector2I(2, 2),
            rarity: Rarity.Uncommon, shardPrice: 20, shardName: "T. rex Coprolite Shard",
            dustScale: 1.0f, dustOffset: new Vector2(13, -15));
        RegisterFossilExhibit("fighting_dinosaurs", "gobi", totalShards: 24, size: new Vector2I(2, 4),
            rarity: Rarity.Epic, shardPrice: 30, shardName: "Fighting Dinosaurs Shard",
            dustScale: 1.5f, dustOffset: new Vector2(32, -11));
        RegisterFossilExhibit("polycotylus", "undoria", totalShards: 20, size: new Vector2I(5, 2),
            rarity: Rarity.Rare, shardPrice: 25, shardName: "Polycotylus Slab Shard",
            dustScale: 1.7f, dustOffset: new Vector2(-43, -19));
    }

    private static void RegisterFossilExhibit(string id, string locationId, int totalShards, Vector2I size,
        Rarity rarity, int shardPrice, string shardName, float dustScale, Vector2 dustOffset)
    {
        string shardId = $"{id}_shard";
        _fossilExhibits[id] = new FossilExhibitDefinition
        {
            Id = id,
            NameKey = $"fossil.{id}.name",
            DescriptionKey = $"fossil.{id}.desc",
            LocationId = locationId,
            ShardId = shardId,
            TotalShards = totalShards,
            Stages = 4,
            Size = size,
            Rarity = rarity,
            DustScale = dustScale,
            DustOffset = dustOffset
        };
        _resources[shardId] = new FossilShardDefinition
        {
            Id = shardId,
            DisplayName = shardName,
            Description = $"A fragment of an exhibit. Collect {totalShards} to complete it.",
            Type = ResourceType.Bone,
            Rarity = Rarity.Common,
            BaseSellPrice = shardPrice,
            ExhibitId = id
        };
    }

    private static void RegisterConcretions()
{
    // Конкреция с обычными находками
    _resources["common_concretion"] = new ConcretionDefinition
    {
        Id = "common_concretion", 
        DisplayName = "Stone Concretion", 
        Description = "A round stone that might contain something interesting.",
        Type = ResourceType.Concretion, 
        Rarity = Rarity.Common,
        BaseSellPrice = 10,
        HitsToOpen = 5,
        PossibleContents = new List<LootEntry>()
        {
            new LootEntry { Resource = GetResource("ammonite"), DropChance = 0.5f },
            new LootEntry { Resource = GetResource("dino_tooth"), DropChance = 0.2f }
        }
    };
    
    // Конкреция с редкими находками
    _resources["rare_concretion"] = new ConcretionDefinition
    {
        Id = "rare_concretion", 
        DisplayName = "Precious Concretion", 
        Description = "A strange stone that feels unusually heavy.",
        Type = ResourceType.Concretion, 
        Rarity = Rarity.Rare,
        BaseSellPrice = 30,
        HitsToOpen = 8,
        PossibleContents = new List<LootEntry>()
        {
            new LootEntry { Resource = GetResource("trilobite"), DropChance = 0.4f }
        }
    };
}

    // ===== РЕГИСТРАЦИЯ ЛОКАЦИЙ =====
    // LootTable задаёт, ЧТО можно найти на локации. Как часто — решает LootRoller
    // (одинаково для всех локаций): находка в каждой пятой плитке; из находок
    // 25 % конкреции (пятая часть из них — редкие), 15 % ценности, 60 % кости.
    // Числа у костей и конкреций больше не используются; у ценностей (золото,
    // камни, янтарь, яйца) — это их пропорция внутри своих 15 %.
    private static void RegisterLocations()
    {
        _locations["canada"] = new LocationDefinition
        {
            Id = "canada", DisplayName = "Canada (Alberta)", Description = "Dinosaur Provincial Park. Land of horned giants.",
            TileSet = "autumn",
            GridWidth = 3, GridHeight = 4,
            // BaseTileHp = 1 -> стадия плитки копается ~6 секунд (скорость копателя 10/60 HP в секунду)
            BaseTileHp = 1, TileHpGrowthPerRow = 1.15f,
            LootTable = new List<LootEntry>()
            {
                // Кости разыгрываются по порядку до первого выпавшего, поэтому
                // динозавры чередуются: так каждый получает похожую долю находок
                CreateLoot("triceratops_skull", 0.08f), CreateLoot("parasaurolophus_skull", 0.08f),
                CreateLoot("ankylosaurus_skull", 0.08f), CreateLoot("dilophosaurus_skull", 0.08f),
                CreateLoot("triceratops_body", 0.08f), CreateLoot("parasaurolophus_body_front", 0.08f),
                CreateLoot("ankylosaurus_body_front", 0.08f), CreateLoot("dilophosaurus_body", 0.08f),
                CreateLoot("triceratops_tail", 0.08f), CreateLoot("parasaurolophus_body_back", 0.08f),
                CreateLoot("ankylosaurus_body_back", 0.08f), CreateLoot("dilophosaurus_tail", 0.08f),
                CreateLoot("parasaurolophus_tail", 0.08f), CreateLoot("ankylosaurus_tail", 0.08f),
                 CreateLoot("gold_nugget", 0.12f), CreateLoot("precious_gem", 0.04f),
                // Конкреции
            CreateLoot("common_concretion", 0.15f),
            CreateLoot("rare_concretion", 0.05f),
            
            // Янтарь
            CreateLoot("amber", 0.03f)
            }
        };

        _locations["gobi"] = new LocationDefinition
        {
            Id = "gobi", DisplayName = "Gobi Desert", Description = "Mongolia/China. The graveyard of dinosaurs.",
            TileSet = "desert",
            GridWidth = 4, GridHeight = 4, BaseTileHp = 5, TileHpGrowthPerRow = 1.20f,
            LootTable = new List<LootEntry>()
            {
                CreateLoot("protoceratops_skull", 0.025f), CreateLoot("protoceratops_body", 0.025f), CreateLoot("protoceratops_tail", 0.025f),
                CreateLoot("velociraptor_skull", 0.02f), CreateLoot("velociraptor_body", 0.02f), CreateLoot("velociraptor_tail", 0.02f),
                CreateLoot("therizinosaurus_skull", 0.015f), CreateLoot("therizinosaurus_body", 0.015f), CreateLoot("therizinosaurus_tail", 0.015f),
                CreateLoot("dino_egg", 0.06f), CreateLoot("gold_nugget", 0.12f), CreateLoot("precious_gem", 0.05f),
                // Конкреции
            CreateLoot("common_concretion", 0.15f),
            CreateLoot("rare_concretion", 0.05f),
            
            // Янтарь
            CreateLoot("amber", 0.03f)
            }
        };

        _locations["undoria"] = new LocationDefinition
        {
            Id = "undoria", DisplayName = "Undoria Geopark", Description = "Ulyanovsk, Russia. Jurassic sea fossils on the Volga.",
            TileSet = "beach",
            GridWidth = 4, GridHeight = 4, BaseTileHp = 5, TileHpGrowthPerRow = 1.20f,
            LootTable = new List<LootEntry>()
            {
                CreateLoot("ichthyosaurus_skull", 0.025f), CreateLoot("ichthyosaurus_body", 0.025f), CreateLoot("ichthyosaurus_tail", 0.025f),
                CreateLoot("plesiosaurus_skull", 0.02f), CreateLoot("plesiosaurus_body_front", 0.02f),
                CreateLoot("plesiosaurus_body_back", 0.02f), CreateLoot("plesiosaurus_tail", 0.02f),
                CreateLoot("gold_nugget", 0.12f), CreateLoot("precious_gem", 0.05f),
                // Конкреции
            CreateLoot("common_concretion", 0.15f),
            CreateLoot("rare_concretion", 0.05f),
            
            // Янтарь
            CreateLoot("amber", 0.03f)
            }
        };

        _locations["texas"] = new LocationDefinition
{
    Id = "texas", 
    TileSet = "desert",
    DisplayName = "Texas Red Beds", 
    Description = "Seymour, Texas. Permian period fossils in the ancient red clay deposits.",
    GridWidth = 6, 
    GridHeight = 6, 
    BaseTileHp = 8, 
    TileHpGrowthPerRow = 1.35f,
    Rarity = Rarity.Legendary,
    LootTable = new List<LootEntry>()
    {
        // Dimetrodon collection (rare)
        CreateLoot("dimetrodon_skull", 0.03f), 
        CreateLoot("dimetrodon_body", 0.03f), 
        CreateLoot("dimetrodon_tail", 0.03f),
        
        // Resources
        CreateLoot("gold_nugget", 0.15f), 
        CreateLoot("precious_gem", 0.06f),
        // Конкреции
            CreateLoot("common_concretion", 0.15f),
            CreateLoot("rare_concretion", 0.05f),
            
            // Янтарь
            CreateLoot("amber", 0.03f)
    }
};

    _locations["morrison"] = new LocationDefinition
{
    Id = "morrison", 
    TileSet = "steppe",
    DisplayName = "Morrison Formation", 
    Description = "Colorado & Utah, USA. Late Jurassic period. One of the richest dinosaur fossil sites in the world.",
    GridWidth = 5, 
    GridHeight = 5, 
    BaseTileHp = 4, 
    TileHpGrowthPerRow = 1.50f,
    LootTable = new List<LootEntry>()
    {
        // Стегозавр (4 части) и аллозавр (5 частей) чередуются: кости
        // разыгрываются по порядку до первого выпавшего
        CreateLoot("stegosaurus_skull", 0.02f),      CreateLoot("allosaurus_skull", 0.025f),
        CreateLoot("stegosaurus_body_front", 0.02f), CreateLoot("allosaurus_body_front", 0.025f),
        CreateLoot("stegosaurus_body_back", 0.02f),  CreateLoot("allosaurus_body_back", 0.025f),
        CreateLoot("stegosaurus_tail", 0.02f),       CreateLoot("allosaurus_tail_front", 0.025f),
                                                     CreateLoot("allosaurus_tail_back", 0.025f),

        // Premium resources
        CreateLoot("gold_nugget", 0.15f), 
        CreateLoot("precious_gem", 0.08f),
        CreateLoot("dino_egg", 0.05f),
        // Конкреции
        CreateLoot("common_concretion", 0.15f),
        CreateLoot("rare_concretion", 0.05f)
    }
};

        _locations["kemkem"] = new LocationDefinition
        {
            Id = "kemkem",
            TileSet = "desert",
            DisplayName = "Kem Kem Beds",
            Description = "Morocco, Sahara. Cretaceous river sands where Spinosaurus and Carcharodontosaurus hunted.",
            GridWidth = 6,
            GridHeight = 6,
            BaseTileHp = 8,
            TileHpGrowthPerRow = 1.35f,
            Rarity = Rarity.Epic,
            LootTable = new List<LootEntry>()
            {
                // Два крупных хищника, по 5 частей; чередуются, чтобы доли были равными
                CreateLoot("spinosaurus_skull", 0.025f), CreateLoot("carcharodontosaurus_skull", 0.025f),
                CreateLoot("spinosaurus_body_front", 0.025f), CreateLoot("carcharodontosaurus_body_front", 0.025f),
                CreateLoot("spinosaurus_body_back", 0.025f), CreateLoot("carcharodontosaurus_body_back", 0.025f),
                CreateLoot("spinosaurus_tail_front", 0.025f), CreateLoot("carcharodontosaurus_tail_front", 0.025f),
                CreateLoot("spinosaurus_tail_back", 0.025f), CreateLoot("carcharodontosaurus_tail_back", 0.025f),

                CreateLoot("gold_nugget", 0.15f),
                CreateLoot("precious_gem", 0.07f),
                // Конкреции
                CreateLoot("common_concretion", 0.15f),
                CreateLoot("rare_concretion", 0.05f)
            }
        };
    }


    // ===== УТИЛИТЫ =====
    private static LootEntry CreateLoot(string resourceId, float chance)
    {
        return new LootEntry { Resource = _resources[resourceId], DropChance = chance };
    }

    // Части скелета: id → подпись. По умолчанию — череп, тело, хвост.
    private static readonly string[] DefaultParts = { "skull", "body", "tail" };
    private static readonly Dictionary<string, (string Name, string Genitive)> PartNames = new()
    {
        ["skull"] = ("Череп", "Окаменелый череп"),
        ["body"] = ("Тело", "Окаменелое туловище"),
        ["body_front"] = ("Тело, перед", "Передняя часть туловища"),
        ["body_back"] = ("Тело, зад", "Задняя часть туловища"),
        ["tail"] = ("Хвост", "Окаменелый хвост"),
        ["tail_front"] = ("Хвост, начало", "Начало хвоста"),
        ["tail_back"] = ("Хвост, конец", "Конец хвоста"),
    };

        private static void RegisterDinosaurCollection(
        string colId, 
        string displayName, 
        string description, 
        string locationId, 
        Rarity rarity,
        Vector2I size,
        int pieceSellPrice = 50,
        int collectionSellPrice = 500,
        string[] parts = null)
    {
        parts ??= DefaultParts;

        // 1. Части скелета (по умолчанию 3: череп, тело, хвост; у крупных — до 5)
        var pieces = new List<FossilDefinition>();
        for (int i = 0; i < parts.Length; i++)
        {
            var (name, longName) = PartNames.TryGetValue(parts[i], out var n) ? n : (parts[i], parts[i]);
            var piece = new FossilDefinition
            {
                Id = $"{colId}_{parts[i]}",
                DisplayName = $"{displayName} ({name})",
                Description = $"{longName} {displayName}.",
                Type = ResourceType.Bone,
                Rarity = rarity,
                BaseSellPrice = pieceSellPrice,
                CollectionId = colId,
                PieceIndex = i,
                TotalPieces = parts.Length,
                CanExhibitAlone = false
            };
            _resources[piece.Id] = piece;
            pieces.Add(piece);
        }

        // 2. Создаем и регистрируем саму Коллекцию
        _collections[colId] = new CollectionDefinition
        {
            Id = colId,
            DisplayName = displayName,
            Description = description,
            LocationId = locationId,
            Rarity = rarity,
            CollectionBonus = rarity == Rarity.Uncommon ? 2.0f : 2.5f, // Умное значение по умолчанию
            Size = size,
            TexturePath = $"res://assets/museum/items/{colId}/full.png", // Автоматический путь!
            Pieces = pieces
        };

        // 3. Регистрируем собранную коллекцию как отдельный предмет инвентаря
        _resources[colId] = new FossilDefinition 
        { 
            Id = colId, 
            DisplayName = $"{displayName}", 
            Description = $"Полный скелет {displayName}, готовый к установке в зале.", 
            Type = ResourceType.Bone, 
            Rarity = rarity,
            BaseSellPrice = collectionSellPrice,
            CollectionId = "",
            PieceIndex = -1, 
            TotalPieces = 1, 
            CanExhibitAlone = true,
            IsCollection = true
        };
    }

        private static void RegisterTickets()
    {
        _tickets["ticket_canada"] = new TicketDefinition
        {
            Id = "ticket_canada",
            DisplayName = "Билет: Canada (Alberta)",
            Description = "Стандартный доступ к Dinosaur Provincial Park.",
            TargetLocationId = "canada",
            ShopPrice = 500,
            IsSellable = true
        };

        _tickets["ticket_morrison"] = new TicketDefinition
        {
            Id = "ticket_morrison",
            DisplayName = "Билет: Morrison Formation",
            Description = "Доступ к богатым залежам поздней Юры.",
            TargetLocationId = "morrison",
            ShopPrice = 1000,
            IsSellable = false
        };

        _tickets["ticket_gobi"] = new TicketDefinition
        {
            Id = "ticket_gobi",
            DisplayName = "Билет: Gobi Desert",
            Description = "Экспедиция на кладбище динозавров.",
            TargetLocationId = "gobi",
            ShopPrice = 2000,
            IsSellable = false
        };

        _tickets["ticket_undoria"] = new TicketDefinition
        {
            Id = "ticket_undoria",
            DisplayName = "Билет: Undoria Geopark",
            Description = "Исследование юрских морских окаменелостей.",
            TargetLocationId = "undoria",
            ShopPrice = 5000,
            IsSellable = true
        };

        _tickets["ticket_kemkem"] = new TicketDefinition
        {
            Id = "ticket_kemkem",
            DisplayName = "Билет: Kem Kem Beds",
            Description = "Экспедиция в Сахару за спинозавром и кархародонтозавром.",
            TargetLocationId = "kemkem",
            ShopPrice = 6000,
            IsSellable = true
        };

        _tickets["ticket_texas"] = new TicketDefinition
        {
            Id = "ticket_texas",
            DisplayName = "Билет: Texas Red Beds",
            Description = "ЭКСКЛЮЗИВ: Доступ к редким находкам Перми. Не продается.",
            TargetLocationId = "texas",
            ShopPrice = 0, // Не продается
            IsSellable = false
        };
    }

        /// <summary>
    /// Регистрирует билеты как ResourceDefinition, чтобы инвентарь мог с ними работать.
    /// Это дублирование данных, но необходимо для совместимости с InventorySystem.
    /// </summary>
    private static void RegisterTicketsAsResources()
    {
        foreach (var ticket in _tickets.Values)
        {
            // Создаем ResourceDefinition на основе TicketDefinition
            var resource = new ResourceDefinition
            {
                Id = ticket.Id,
                DisplayName = ticket.DisplayName,
                Description = ticket.Description,
                BaseSellPrice = 0, // Билеты не продаются
                Rarity = Rarity.Common, // Или можно сделать Rarity.Legendary для Texas
            };
            
            _resources[ticket.Id] = resource;
        }
        
        GD.Print($"[GameData] ✅ Зарегистрировано {_tickets.Count} билетов как ресурсов для инвентаря");
    }
}