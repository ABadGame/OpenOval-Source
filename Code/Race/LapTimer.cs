namespace OpenOval;

/// <summary>
/// Put on the car. Times laps at the track's start/finish line. A lap only counts if the car
/// passed every checkpoint in order while on the racing surface, so cutting the infield voids it.
/// </summary>
public sealed class LapTimer : Component
{
	[Property] public OvalTrack Track { get; set; }

	/// <summary>Evenly spaced around the lap (start line excluded). More = smaller cuts get caught.</summary>
	[Property, Range( 2, 64 )] public int Checkpoints { get; set; } = 16;

	/// <summary>How far beyond the track edges (m) still counts as on track: a wheel on the grass is fine, a cut isn't.</summary>
	[Property] public float EdgeTolerance { get; set; } = 1.5f;

	public int LapsCompleted { get; private set; }
	public float? LastLap { get; private set; }
	public bool LastLapValid { get; private set; }
	public float? BestLap { get; private set; }
	public float CurrentLap => _started ? _lapStart : 0f;
	public bool CurrentLapValid => _started && !_missed;
	public float TrackLengthMeters => Track?.Length ?? 0f;

	TimeSince _lapStart;
	bool _started;
	bool _missed;
	int _next; // next checkpoint to hit, 1..Checkpoints; == Checkpoints means all done
	Vector3 _lastPos;

	protected override void OnStart()
	{
		Track ??= Scene.GetAllComponents<OvalTrack>().FirstOrDefault();
		_lastPos = WorldPosition;
	}

	protected override void OnFixedUpdate()
	{
		var pos = WorldPosition;
		if ( Track is null ) { _lastPos = pos; return; }

		if ( Track.CrossedStartLine( _lastPos, pos ) )
		{
			// The first crossing starts the clock: a standing start from the line isn't a lap.
			if ( _started )
			{
				LastLap = _lapStart;
				LastLapValid = !_missed && _next == Checkpoints;
				if ( LastLapValid ) BestLap = BestLap is null ? LastLap : MathF.Min( BestLap.Value, LastLap.Value );
				LapsCompleted++;
			}
			_started = true;
			_lapStart = 0;
			_next = 1;
			_missed = false;
		}
		else if ( _started && _next < Checkpoints )
		{
			UpdateCheckpoints( pos );
		}

		_lastPos = pos;
	}

	void UpdateCheckpoints( Vector3 pos )
	{
		var (s, offset) = Track.Project( pos );
		var lapLength = Track.Length;
		var spacing = lapLength / Checkpoints;
		var distance = ((s - Track.StartLineS) % lapLength + lapLength) % lapLength; // metres since the line
		// Paved = racing surface plus the apron inside it; the grass beyond either edge isn't.
		var onTrack = offset <= Track.TrackWidth / 2f + EdgeTolerance
			&& offset >= -(Track.TrackWidth / 2f + Track.ApronWidth + EdgeTolerance);

		var checkpoint = _next * spacing;
		if ( distance < checkpoint ) return;

		// Reached (or passed) the next checkpoint. Only a pass within one spacing, on the surface, counts;
		// otherwise the car got here some other way (across the infield) and the lap is void.
		if ( onTrack && distance < checkpoint + spacing ) _next++;
		else if ( distance < lapLength - spacing ) _missed = true;
	}

	/// <summary>Average lap speed in mph, the way ovals quote lap times.</summary>
	public float LapMph( float seconds ) => seconds > 0 ? TrackLengthMeters / seconds * 2.23694f : 0f;

	public static string Format( float? seconds )
		=> seconds is null ? "--:--.---" : TimeSpan.FromSeconds( seconds.Value ).ToString( @"m\:ss\.fff" );
}
