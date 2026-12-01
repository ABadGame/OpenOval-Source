namespace OpenOval;

/// <summary>Put on the car. Times laps each time it crosses the track's start/finish line.</summary>
public sealed class LapTimer : Component
{
	[Property] public OvalTrack Track { get; set; }

	public int LapsCompleted { get; private set; }
	public float? LastLap { get; private set; }
	public float? BestLap { get; private set; }
	public float CurrentLap => _started ? _lapStart : 0f;
	public float TrackLengthMeters => Track?.Length ?? 0f;

	TimeSince _lapStart;
	bool _started;
	Vector3 _lastPos;

	protected override void OnStart()
	{
		Track ??= Scene.GetAllComponents<OvalTrack>().FirstOrDefault();
		_lastPos = WorldPosition;
	}

	protected override void OnFixedUpdate()
	{
		var pos = WorldPosition;
		if ( Track is not null && Track.CrossedStartLine( _lastPos, pos ) )
		{
			// The first crossing starts the clock: a standing start from the line isn't a lap.
			if ( _started )
			{
				LastLap = _lapStart;
				BestLap = BestLap is null ? LastLap : MathF.Min( BestLap.Value, LastLap.Value );
				LapsCompleted++;
			}
			_started = true;
			_lapStart = 0;
		}
		_lastPos = pos;
	}

	/// <summary>Average lap speed in mph, the way ovals quote lap times.</summary>
	public float LapMph( float seconds ) => seconds > 0 ? TrackLengthMeters / seconds * 2.23694f : 0f;

	public static string Format( float? seconds )
		=> seconds is null ? "--:--.---" : TimeSpan.FromSeconds( seconds.Value ).ToString( @"m\:ss\.fff" );
}
