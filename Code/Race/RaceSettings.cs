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

	/// <summary>Race distance choices offered in the menu.</summary>
	public static readonly int[] LapChoices = { 3, 5, 10, 25, 50, 100, 200 };

	[ConVar( "oo_laps", ConVarFlags.Saved, Min = 1, Max = 500, Help = "Race length in laps." )]
	public static int Laps { get; set; } = 10;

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
