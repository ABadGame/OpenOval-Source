namespace OpenOval;

/// <summary>
/// At the start of play, fills the grid with AI copies of the player's car, two-wide on the front
/// straight ahead of the player, each in its own colour and home lane.
/// </summary>
public sealed class FieldSpawner : Component
{
	/// <summary>Use the count chosen in the menu (<see cref="RaceSettings.Opponents"/>); off = use <see cref="Opponents"/>.</summary>
	[Property] public bool UseRaceSettings { get; set; } = true;
	[Property, Range( 0, 39 )] public int Opponents { get; set; } = 15;
	[Property] public float RowSpacing { get; set; } = 9f; // m between grid rows
	[Property] public float FirstRowAhead { get; set; } = 15f; // m from the start line to the back of the AI grid

	static readonly Color[] Paints =
	{
		new( 0.05f, 0.25f, 0.85f ), new( 1f, 0.75f, 0.05f ), new( 0.05f, 0.6f, 0.2f ), new( 0.95f, 0.95f, 0.95f ),
		new( 0.1f, 0.1f, 0.12f ), new( 1f, 0.4f, 0.05f ), new( 0.5f, 0.1f, 0.7f ), new( 0.1f, 0.75f, 0.85f ),
		new( 0.9f, 0.1f, 0.5f ), new( 0.55f, 0.55f, 0.6f ), new( 0.35f, 0.2f, 0.1f ), new( 0.7f, 0.9f, 0.1f ),
	};

	protected override void OnStart()
	{
		// Template car: the player's, or in a scene with no player (the menu backdrop) the first car there.
		var player = Scene.GetAllComponents<PlayerDriver>().FirstOrDefault()?.GameObject
			?? Scene.GetAllComponents<OvalCar>().FirstOrDefault()?.GameObject;
		var count = UseRaceSettings ? RaceSettings.Opponents : Opponents;
		var track = Scene.GetAllComponents<OvalTrack>().FirstOrDefault();
		if ( player is null || track is null ) return;

		const float M = CarPhysics.InchesPerMeter;
		var random = new Random( 1234 ); // same field every run, so testing is repeatable

		for ( var i = 0; i < count; i++ )
		{
			// Front row is furthest ahead; cars in row r sit inside (even) or outside (odd).
			var row = (count - 1 - i) / 2;
			var s = track.StartLineS + FirstRowAhead + row * RowSpacing;
			// Grid columns are the AI's low and middle lanes, so nobody has to cut across the field at the start.
			var lane = i % 2 == 0 ? AiDriver.LaneFractions[0] : AiDriver.LaneFractions[1];
			var across = track.TrackWidth * lane;
			var (_, heading) = track.Centerline( s );
			var pos = track.WorldTransform.PointToWorld( (track.SurfacePoint( s, across ) + Vector3.Up * 0.65f) * M );
			var rot = track.WorldRotation * Rotation.LookAt( heading );

			var ai = player.Clone( new Transform( pos, rot ) );
			ai.Name = $"AI {i + 1}";
			ai.GetComponent<PlayerDriver>()?.Destroy();

			var driver = ai.GetComponent<AiDriver>() ?? ai.AddComponent<AiDriver>();
			driver.Track = track;
			driver.Skill = 0.9f + (float)random.NextDouble() * 0.08f;
			driver.PreferredLane = lane;

			if ( ai.GetComponentInChildren<CarBody>() is { } body )
			{
				body.PaintColor = Paints[i % Paints.Length];
				body.Rebuild();
			}
		}
	}
}
