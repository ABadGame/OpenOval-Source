namespace OpenOval;

/// <summary>
/// Runs a race the way an oval race is run: the field rolls off behind the pace car two-wide in grid order,
/// the pace car pulls down to the apron in the last turn of the final pace lap, the leader brings the field
/// to the line and the green flies there. Counts laps and running order, throws the checkered flag when the
/// leader completes the distance; everyone else finishes on their next crossing. One per race scene.
/// </summary>
public sealed class RaceDirector : Component
{
	public enum Phase { Pace, Green, Checkered }

	/// <summary>Use the menu's lap count (<see cref="RaceSettings.Laps"/>); off = use <see cref="Laps"/>.</summary>
	[Property] public bool UseRaceSettings { get; set; } = true;
	[Property] public int Laps { get; set; } = 10;
	[Property] public int PaceLaps { get; set; } = 1;
	[Property] public float PaceSpeed { get; set; } = 25f;       // m/s (~56 mph)
	[Property] public float PeelOffBeforeLine { get; set; } = 350f; // m: where the pace car drops to the apron

	public static RaceDirector Current { get; private set; }

	public Phase State { get; private set; } = Phase.Pace;
	public bool IsGreen => State != Phase.Pace;
	public int RaceLaps => UseRaceSettings ? RaceSettings.Laps : Laps;
	public float RowSpacing => Scene.GetAllComponents<FieldSpawner>().FirstOrDefault()?.RowSpacing ?? 9f;

	/// <summary>Where the field's formation is measured from: the pace car until it peels off, then a point rolling on at pace speed.</summary>
	public float PaceProgress { get; private set; }
	public bool PaceCarPeeled { get; private set; }

	/// <summary>Seconds since the green flag.</summary>
	public float RaceTime => IsGreen ? (float)_sinceGreen : 0f;

	/// <summary>Everyone racing, in running order (finishers first, by finishing order). The pace car isn't in it.</summary>
	public IReadOnlyList<Entry> Standings => _standings;

	public Entry Player => _entries.FirstOrDefault( e => e.Racer?.IsPlayer ?? false );

	public sealed class Entry
	{
		public OvalCar Car;
		public Racer Racer;
		public float Progress;       // metres since the start line; negative before the green
		public float LastS;
		public int FinishOrder;      // 0 = not finished
		public float FinishTime;
		public int Position;

		public bool Finished => FinishOrder > 0;
		public string Name => Racer?.DriverName ?? Car.GameObject.Name;
		public int Number => Racer?.Number ?? 0;
	}

	readonly List<Entry> _entries = new();
	readonly List<Entry> _standings = new();
	OvalTrack _track;
	AiDriver _paceCar;
	float _paceCarLastS;
	TimeSince _sinceGreen;
	int _finishers;

	protected override void OnEnabled() => Current = this;
	protected override void OnDisabled() { if ( Current == this ) Current = null; }

	protected override void OnStart() => _track = Scene.GetAllComponents<OvalTrack>().FirstOrDefault();

	/// <summary>Laps the car has completed (0 on the first lap).</summary>
	public int LapsCompleted( Entry e ) => _track is null || !IsGreen ? 0 : Math.Clamp( (int)MathF.Floor( e.Progress / _track.Length ), 0, RaceLaps );

	/// <summary>The lap the car is on, 1..RaceLaps.</summary>
	public int CurrentLap( Entry e ) => Math.Clamp( LapsCompleted( e ) + 1, 1, RaceLaps );

	public float ProgressOf( OvalCar car ) => _entries.FirstOrDefault( e => e.Car == car )?.Progress ?? 0f;

	protected override void OnFixedUpdate()
	{
		if ( _track is null ) return;
		TrackNewCars();
		var length = _track.Length;

		// Every car's distance, unwrapped. Under pace it all counts (it's measured from the grid);
		// once green only distance on the paved track does, and never more than a car can cover in a tick,
		// so cutting the infield or a reset jump earns nothing.
		foreach ( var e in _entries )
		{
			if ( !e.Car.IsValid() || e.Finished ) continue;
			var (s, offset) = _track.Project( e.Car.WorldPosition );
			var ds = Wrap( s - e.LastS );
			e.LastS = s;
			var paved = offset < _track.TrackWidth / 2f + 2f && offset > -(_track.TrackWidth / 2f + _track.ApronWidth + 2f);
			if ( IsGreen && !paved ) continue;
			var lapsBefore = LapsCompleted( e );
			e.Progress += Math.Clamp( ds, -5f, 120f * Time.Delta );

			if ( !IsGreen ) continue;
			var crossedLine = LapsCompleted( e ) > lapsBefore;
			if ( e.Progress >= RaceLaps * length || (State == Phase.Checkered && crossedLine) )
			{
				e.FinishOrder = ++_finishers;
				e.FinishTime = RaceTime;
				State = Phase.Checkered;
			}
		}

		if ( State == Phase.Pace ) RunPace( length );
		else DismissPaceCar();

		_standings.Clear();
		_standings.AddRange( _entries.Where( e => e.Car.IsValid() )
			.OrderBy( e => e.Finished ? e.FinishOrder : int.MaxValue )
			.ThenByDescending( e => e.Progress ) );
		for ( var i = 0; i < _standings.Count; i++ ) _standings[i].Position = i + 1;
	}

	void RunPace( float length )
	{
		var formationEnd = PaceLaps * length; // the line at the end of the pace laps

		if ( _paceCar.IsValid() && !PaceCarPeeled )
		{
			// The pace car leads; the field's formation follows it.
			var (s, _) = _track.Project( _paceCar.WorldPosition );
			PaceProgress += Math.Clamp( Wrap( s - _paceCarLastS ), -5f, 120f * Time.Delta );
			_paceCarLastS = s;
			_paceCar.SpeedCap = PaceSpeed;

			if ( PaceProgress >= formationEnd - PeelOffBeforeLine )
			{
				// Pull down onto the apron and let the field go by.
				PaceCarPeeled = true;
				_paceCar.LaneOverride = -0.3f;
				_paceCar.SpeedCap = PaceSpeed * 0.7f;
			}
		}
		else
		{
			// Leader controls the pace to the line.
			PaceProgress += PaceSpeed * Time.Delta;
		}

		// Green when the leader reaches the line at the end of the pace laps.
		var leader = _entries.Where( e => e.Car.IsValid() ).MaxBy( e => e.Progress );
		if ( PaceCarPeeled && leader is not null && leader.Progress >= formationEnd )
		{
			foreach ( var e in _entries ) e.Progress -= formationEnd; // race distance counts from here
			State = Phase.Green;
			_sinceGreen = 0;
		}
	}

	/// <summary>After the green, the pace car drives off into the infield and parks.</summary>
	void DismissPaceCar()
	{
		if ( !_paceCar.IsValid() ) return;
		_paceCar.LaneOverride = -1.6f;
		_paceCar.SpeedCap = RaceTime < 6f ? 12f : 0f;
	}

	/// <summary>Cars are spawned at start; pick up any we haven't seen, measured from the start line.</summary>
	void TrackNewCars()
	{
		foreach ( var car in Scene.GetAllComponents<OvalCar>() )
		{
			if ( car.GetComponent<PaceCar>() is not null )
			{
				if ( _paceCar is null && car.GetComponent<AiDriver>() is { } pace )
				{
					_paceCar = pace;
					(_paceCarLastS, _) = _track.Project( car.WorldPosition );
					PaceProgress = FromLine( _paceCarLastS );
				}
				continue;
			}
			if ( _entries.Any( e => e.Car == car ) ) continue;
			var (s, _) = _track.Project( car.WorldPosition );
			_entries.Add( new Entry { Car = car, Racer = car.GetComponent<Racer>(), Progress = FromLine( s ), LastS = s } );
		}

		// Cars are moved onto the grid after we first see them; until anyone moves, keep re-measuring.
		if ( State == Phase.Pace && PaceProgress < 0f && _entries.All( e => e.Car.Body.Velocity.Length < 20f ) )
		{
			foreach ( var e in _entries ) { (e.LastS, _) = _track.Project( e.Car.WorldPosition ); e.Progress = FromLine( e.LastS ); }
			if ( _paceCar.IsValid() ) { (_paceCarLastS, _) = _track.Project( _paceCar.WorldPosition ); PaceProgress = FromLine( _paceCarLastS ); }
		}
	}

	float Wrap( float ds ) => ((ds % _track.Length) + _track.Length * 1.5f) % _track.Length - _track.Length / 2f;

	/// <summary>Signed distance from the start line to lap position s: negative just behind it, positive just past.</summary>
	float FromLine( float s ) => Wrap( s - _track.StartLineS );

	/// <summary>"+1.234" behind the winner, "+2 laps", or the winner's race time.</summary>
	public string Gap( Entry e )
	{
		var leader = _standings.FirstOrDefault();
		if ( leader is null ) return "";
		if ( e == leader ) return e.Finished ? FormatTime( e.FinishTime ) : "";
		var lapsDown = LapsCompleted( leader ) - LapsCompleted( e );
		if ( lapsDown > 0 ) return $"+{lapsDown} lap{(lapsDown == 1 ? "" : "s")}";
		return e.Finished && leader.Finished ? $"+{e.FinishTime - leader.FinishTime:0.000}" : "";
	}

	public static string FormatTime( float seconds ) => TimeSpan.FromSeconds( seconds ).ToString( @"m\:ss\.fff" );
}
