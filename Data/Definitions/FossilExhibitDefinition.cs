using Godot;

/// <summary>
/// Экспонат-окаменелость, который собирается из осколков (копролит, «Сражающиеся
/// динозавры», плита с плезиозавром). В отличие от скелета его можно выставить
/// не до конца собранным: у него 4 стадии (25/50/75/100 %), каждая стоит
/// TotalShards / Stages осколков.
///
/// Картинки лежат в assets/museum/items/fossils/&lt;Id&gt;/:
///   stand.png          — подставка без окаменелости;
///   stage_1..4.png     — окаменелость без подставки на 25/50/75/100 %
///                        (тот же холст, что у stand.png, — просто кладутся сверху);
///   front.png          — крепления, которые лежат поверх плиты (может отсутствовать);
///   full.png           — целый экспонат (для справки, в игре не используется);
///   icon.png           — иконка осколков на складе (можно просто заменить файл);
///   shards/1..N.png    — осколки по порядку, начиная с нижнего левого из «кучи».
/// </summary>
public partial class FossilExhibitDefinition : Resource
{
    public const string AssetsRoot = "res://assets/museum/items/fossils";

    public string Id = "";
    public string NameKey = "";        // ключ локализации названия
    public string DescriptionKey = "";
    public string LocationId = "";
    public string ShardId = "";        // id осколка на складе
    public int TotalShards = 8;
    public int Stages = 4;
    public Vector2I Size = new(2, 2);
    public Rarity Rarity = Rarity.Uncommon;

    /// <summary>Масштаб анимации пыли (кадр 128 px) поверх экспоната.</summary>
    public float DustScale = 1f;

    /// <summary>Смещение центра анимации пыли от центра картинки (центр самой окаменелости).</summary>
    public Vector2 DustOffset = Vector2.Zero;

    public int ShardsPerStage => Mathf.Max(1, TotalShards / Mathf.Max(1, Stages));

    public string Folder => $"{AssetsRoot}/{Id}";
    public string StandPath => $"{Folder}/stand.png";
    public string FrontPath => $"{Folder}/front.png";
    public string IconPath => $"{Folder}/icon.png";
    public string StagePath(int stage) => $"{Folder}/stage_{Mathf.Clamp(stage, 1, Stages)}.png";
    public string ShardPath(int index1) => $"{Folder}/shards/{index1}.png";

    public string LocalizedName => LocalizationManager.Tr(NameKey);
}
