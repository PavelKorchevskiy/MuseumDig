public class FoundItem
{
	public string ResourceId { get; set; }
	public int Amount { get; set; }

	/// <summary>
	/// Какая картинка выбрана для находки в витрине (1..N, см. ExhibitSprites).
	/// 0 — не выбрана (старые сохранения), показывается первая.
	/// </summary>
	public int Variant { get; set; } = 0;
	
	public FoundItem(string resourceId, int amount = 1)
	{
		ResourceId = resourceId;
		Amount = amount;
	}
}
