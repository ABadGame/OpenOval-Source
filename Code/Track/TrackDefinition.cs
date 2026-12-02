namespace OpenOval;

/// <summary>
/// A track: everything that shapes an oval, saved as a .ootrack asset so new tracks (and track mods) need no code.
/// Distances in metres, angles in degrees. The race scene's <see cref="OvalTrack"/> takes these on at load.
/// </summary>
[AssetType( Name = "OpenOval Track", Extension = "ootrack", Category = "OpenOval" )]
public sealed class TrackDefinition : GameResource
{
	[Property] public string Title { get; set; } = "Untitled Oval";
	[Property] public string Location { get; set; } = "";

	[Property, Group( "Shape" )] public float StraightLength { get; set; } = 300f;
	[Property, Group( "Shape" )] public float TurnRadius { get; set; } = 160f;
	[Property, Group( "Shape" )] public float TrackWidth { get; set; } = 18f;
	[Property, Group( "Shape" )] public float TurnBanking { get; set; } = 24f;
	[Property, Group( "Shape" )] public float StraightBanking { get; set; } = 5f;
	[Property, Group( "Shape" )] public float BankTransitionLength { get; set; } = 120f;
	[Property, Group( "Shape" )] public float WallHeight { get; set; } = 1.2f;
	[Property, Group( "Shape" )] public float ApronWidth { get; set; } = 8f;

	[Property, Group( "Furniture" )] public int GrandstandRows { get; set; } = 36;

	/// <summary>Lap length along the centreline, metres.</summary>
	public float LengthMeters => 2f * StraightLength + 2f * MathF.PI * TurnRadius;
	public float LengthMiles => LengthMeters / 1609.344f;

	/// <summary>"1.0 mi · 24° banking" for menus.</summary>
	public string Summary => $"{LengthMiles:0.0##} mi · {TurnBanking:0}° banking";
}
