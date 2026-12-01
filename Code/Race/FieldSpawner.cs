namespace OpenOval;

/// <summary>
/// At the start of play, lines the field up two-wide behind the start/finish line: AI copies of the
/// player's car in their own colours, names and numbers, with the player at the back.
/// </summary>
public sealed class FieldSpawner : Component
{
	/// <summary>Use the count chosen in the menu (<see cref="RaceSettings.Opponents"/>); off = use <see cref="Opponents"/>.</summary>
	[Property] public bool UseRaceSettings { get; set; } = true;
	[Property, Range( 0, 39 )] public int Opponents { get; set; } = 15;
	[Property] public float RowSpacing { get; set; } = 9f;       // m between grid rows
	[Property] public float FirstRowBehind { get; set; } = 12f;  // m from the start line back to the front row

	static readonly Color[] Paints =
	{
		new( 0.05f, 0.25f, 0.85f ), new( 1f, 0.75f, 0.05f ), new( 0.05f, 0.6f, 0.2f ), new( 0.95f, 0.95f, 0.95f ),
		new( 0.1f, 0.1f, 0.12f ), new( 1f, 0.4f, 0.05f ), new( 0.5f, 0.1f, 0.7f ), new( 0.1f, 0.75f, 0.85f ),
		new( 0.9f, 0.1f, 0.5f ), new( 0.55f, 0.55f, 0.6f ), new( 0.35f, 0.2f, 0.1f ), new( 0.7f, 0.9f, 0.1f ),
	};

	// Made-up names; none is meant to be a real driver.
	static readonly string[] Names =
	{
		"J. Carver", "M. Delgado", "T. Whitfield", "R. Okafor", "D. Lindqvist", "C. Brannon", "A. Moreau", "K. Hollis",
		"S. Vance", "B. Ashby", "L. Petrov", "W. Quaid", "N. Ferraz", "G. Holloway", "P. Strand", "E. Calloway",
		"H. Nakamura", "V. Ortega", "F. Dunmore", "O. Kessler", "Z. Marlowe", "I. Brightwater", "Y. Castellano", "U. Rhodes",
		"R. Tillman", "J. Abernathy", "M. Sato", "D. Fairbanks", "C. Redmond", "A. Lowry", "K. Duvall", "T. Mercer",
		"S. Okonkwo", "B. Halvorsen", "L. Graves", "W. Pemberton", "N. Ricci", "G. Faulkner", "P. Lachance",
	};

	protected override void OnStart()
	{
		// Template car: the player's, or in a scene with no player (the menu backdrop) the first car there.
		var player = Scene.GetAllComponents<PlayerDriver>().FirstOrDefault()?.GameObject;
		var template = player ?? Scene.GetAllComponents<OvalCar>().FirstOrDefault()?.GameObject;
		var count = UseRaceSettings ? RaceSettings.Opponents : Opponents;
		var track = Scene.GetAllComponents<OvalTrack>().FirstOrDefault();
		if ( template is null || track is null ) return;

		var random = new Random( 1234 ); // same field every run, so testing is repeatable
		var playerNumber = player?.GetComponent<Racer>()?.Number ?? -1;
		var numbers = Enumerable.Range( 2, 98 ).Where( n => n != playerNumber ).OrderBy( _ => random.Next() ).ToList();

		for ( var i = 0; i < count; i++ )
		{
			var (pos, rot, lane) = GridSlot( track, i );
			var ai = template.Clone( new Transform( pos, rot ) );
			ai.Name = $"AI {i + 1}";
			ai.GetComponent<PlayerDriver>()?.Destroy();

			var driver = ai.GetComponent<AiDriver>() ?? ai.AddComponent<AiDriver>();
			driver.Track = track;
			driver.Skill = 0.9f + (float)random.NextDouble() * 0.08f;
			driver.PreferredLane = lane;
			driver.GridRow = i / 2;

			var racer = ai.GetComponent<Racer>() ?? ai.AddComponent<Racer>();
			racer.DriverName = Names[i % Names.Length];
			racer.Number = numbers[i % numbers.Count];

			if ( ai.GetComponentInChildren<CarBody>() is { } body )
			{
				body.PaintColor = Paints[i % Paints.Length];
				body.Rebuild();
			}
		}

		// The player takes the slot behind the last AI car.
		if ( player is not null && UseRaceSettings )
		{
			var (pos, rot, _) = GridSlot( track, count );
			player.WorldPosition = pos;
			player.WorldRotation = rot;
			if ( player.GetComponent<OvalCar>()?.Body is { } body ) { body.Velocity = 0; body.AngularVelocity = 0; }
		}

		if ( Scene.GetAllComponents<RaceDirector>().Any() ) SpawnPaceCar( template, track );
	}

	/// <summary>A white car with yellow trim, a car length ahead of the front row, between its two lanes.</summary>
	void SpawnPaceCar( GameObject template, OvalTrack track )
	{
		const float M = CarPhysics.InchesPerMeter;
		var s = track.StartLineS - FirstRowBehind + RowSpacing;
		var lane = (AiDriver.LaneFractions[0] + AiDriver.LaneFractions[1]) / 2f;
		var (_, heading) = track.Centerline( s );
		var pos = track.WorldTransform.PointToWorld( (track.SurfacePoint( s, track.TrackWidth * lane ) + Vector3.Up * 0.65f) * M );

		var pace = template.Clone( new Transform( pos, track.WorldRotation * Rotation.LookAt( heading ) ) );
		pace.Name = "Pace Car";
		pace.GetComponent<PlayerDriver>()?.Destroy();
		pace.GetComponent<Racer>()?.Destroy();
		pace.GetComponent<LapTimer>()?.Destroy();
		pace.AddComponent<PaceCar>();

		var driver = pace.GetComponent<AiDriver>() ?? pace.AddComponent<AiDriver>();
		driver.Track = track;
		driver.Skill = 0.9f;
		driver.PreferredLane = lane;

		if ( pace.GetComponentInChildren<CarBody>() is { } body )
		{
			body.PaintColor = new Color( 0.95f, 0.95f, 0.95f );
			body.TrimColor = new Color( 1f, 0.8f, 0.1f );
			body.Rebuild();
		}
	}

	/// <summary>Grid slot 0 is the pole (front row, inside); slots go two-wide, row by row, back from the line.</summary>
	(Vector3 Position, Rotation Rotation, float Lane) GridSlot( OvalTrack track, int slot )
	{
		const float M = CarPhysics.InchesPerMeter;
		var row = slot / 2;
		var lane = slot % 2 == 0 ? AiDriver.LaneFractions[0] : AiDriver.LaneFractions[1];
		var s = track.StartLineS - FirstRowBehind - row * RowSpacing;
		var (_, heading) = track.Centerline( s );
		var pos = track.WorldTransform.PointToWorld( (track.SurfacePoint( s, track.TrackWidth * lane ) + Vector3.Up * 0.65f) * M );
		return (pos, track.WorldRotation * Rotation.LookAt( heading ), lane);
	}
}
