using Godot;
using System.Collections.Generic;

/// <summary>
/// Окаменелость из осколков, выставленная в зале. Хранит текущую стадию (1..4).
/// TypeId = id окаменелости (trex_coprolite, fighting_dinosaurs, polycotylus).
/// </summary>
public partial class FossilExhibit : Furniture
{
    public string ExhibitId = "";
    public int Stage = 1;

    public FossilExhibit() { }

    public FossilExhibit(FossilExhibitDefinition def, int stage = 1)
    {
        ExhibitId = def.Id;
        TypeId = def.Id;
        DisplayName = def.LocalizedName;
        Size = def.Size;
        BuyPrice = 0; // «оплачен» осколками
        Stage = Mathf.Clamp(stage, 1, def.Stages);
    }

    public FossilExhibitDefinition Definition => GameData.GetFossilExhibit(ExhibitId);

    public bool IsComplete => Definition != null && Stage >= Definition.Stages;

    public override bool CanAccept(ResourceDefinition resource) => false;

    public override List<FoundItem> GetAllItems() => new List<FoundItem>();

    public override bool AddItem(FoundItem item) => false;

    public override FurnitureSaveData GetSaveData()
    {
        return new FurnitureSaveData
        {
            FurnitureType = "FossilExhibit",
            DisplayCaseItems = new List<FoundItem>(),
            FossilStage = Stage
        };
    }

    public override void LoadFromSaveData(FurnitureSaveData data)
    {
        if (data != null && data.FossilStage > 0) Stage = data.FossilStage;
    }
}
