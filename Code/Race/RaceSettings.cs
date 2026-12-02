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

	[ConVar( "oo_track", ConVarFlags.Saved, Help = "Track asset path for a quick race, e.g. tracks/copper_valley.ootrack." )]
	public static string TrackPath { get; set; } = "tracks/copper_valley.ootrack";

	/// <summary>Every track installed (shipped or modded), shortest first.</summary>
	public static List<TrackDefinition> AllTracks => ResourceLibrary.GetAll<TrackDefinition>().Select( Fresh ).OrderBy( t => t.LengthMeters ).ToList();

	static readonly Dictionary<string, long> RefreshedAtSize = new();

	/// <summary>
	/// Where the .ootrack source is on disk (the editor, or a modder's loose file), re-read it when it changes.
	/// The editor's resource library kept stale default copies of newly added/edited tracks until restart.
	/// </summary>
	static TrackDefinition Fresh( TrackDefinition def )
	{
		var path = def.ResourcePath;
		if ( string.IsNullOrEmpty( path ) || !FileSystem.Mounted.FileExists( path ) ) return def;
		var size = FileSystem.Mounted.FileSize( path );
		if ( RefreshedAtSize.TryGetValue( path, out var seen ) && seen == size ) return def;
		try
		{
			def.Deserialize( System.Text.Json.Nodes.JsonNode.Parse( FileSystem.Mounted.ReadAllText( path ) ).AsObject() );
			RefreshedAtSize[path] = size;
		}
		catch ( Exception e ) { Log.Warning( $"Couldn't read track {path}: {e.Message}" ); }
		return def;
	}

	/// <summary>The chosen track, or the first one available if that path is missing.</summary>
	public static TrackDefinition Track => AllTracks.FirstOrDefault( t => t.ResourcePath == TrackPath ) ?? AllTracks.FirstOrDefault();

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
