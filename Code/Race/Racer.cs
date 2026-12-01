namespace OpenOval;

/// <summary>Who is driving a car, for the HUD and results. Fictional names only.</summary>
public sealed class Racer : Component
{
	[Property] public string DriverName { get; set; } = "You";
	[Property] public int Number { get; set; } = 7;

	public bool IsPlayer => GetComponent<PlayerDriver>( true ) is not null; // still "you" even if an AI is standing in
}
