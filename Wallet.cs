using Godot;

public partial class Wallet : Node
{
	public static Wallet Instance { get; private set; }
	
	private int _coins = 0;
	
	public override void _Ready()
	{
		Instance = this;
	}
	
	/// <summary>
	/// Начислить монеты. playSound=false — без звона монет (билеты посетителей,
	/// доход за время отсутствия): эти начисления идут часто или в фоне.
	/// </summary>
	public void AddCoins(int amount, bool playSound = true)
	{
		_coins += amount;
		if (playSound && amount > 0) AudioManager.Instance?.Play("coins");
		// GD.Print($"Added {amount} coins. Total: {_coins}");
		// SaveSystem.Instance?.MarkDirty(); // Помечаем, что нужно сохранить
	}
	
	public bool SpendCoins(int amount)
	{
		if (_coins >= amount)
		{
			_coins -= amount;
			GD.Print($"Spent {amount} coins. Remaining: {_coins}");
			SaveSystem.Instance?.MarkDirty();
			return true;
		}
		GD.Print($"Not enough coins! Need {amount}, have {_coins}");
		return false;
	}
	
	public int GetCoins() => _coins;
	
	// Для загрузки из сохранения
	public void SetCoins(int coins)
	{
		_coins = coins;
		GD.Print($"Loaded coins: {_coins}");
	}
}
