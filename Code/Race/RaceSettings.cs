namespace OpenOval;

/// <summary>
/// What the player picked in the menu, carried into the race. Saved between sessions.
/// AI difficulty lives on <see cref="AiDriver.Strength"/> and wheel mode on <see cref="DriverInput.WheelMode"/>.
/// </summary>
public static class RaceSettings
{
	public const string MenuScene = "scenes/menu.scene";
	public const string RaceScene = "scenes/minimal.scene";
	public const int MaxOpponents = 39;

	[ConVar( "oo_opponents", ConVarFlags.Saved, Min = 0, Max = MaxOpponents, Help = "Number of AI cars in a quick race." )]
	public static int Opponents { get; set; } = 15;

	/// <summary>Leave whatever scene we're in for a fresh race, un-paused.</summary>
	public static void StartRace( Scene from )
	{
		from.TimeScale = 1;
		from.LoadFromFile( RaceScene );
	}

	public static void ToMenu( Scene from )
	{
		from.TimeScale = 1;
		from.LoadFromFile( MenuScene );
	}
}
