namespace OpenOval;

/// <summary>
/// Drives an <see cref="OvalCar"/> around an <see cref="OvalTrack"/> using the same physics as the player.
/// Holds a lane, sets corner speed from radius, banking and grip, lifts or changes lane for traffic,
/// and puts itself back on track if it crashes or stalls.
/// </summary>
public sealed class AiDriver : Component
{
	[Property] public OvalTrack Track { get; set; }

	/// <summary>Fraction of the theoretical corner speed this driver dares to carry.</summary>
	[Property, Range( 0.8f, 1f )] public float Skill { get; set; } = 0.95f;

	/// <summary>Home lane, as a fraction of the track width up from the inside edge (0.2 = low, 0.5 = middle, 0.8 = high).</summary>
	[Property, Range( 0.1f, 0.9f )] public float PreferredLane { get; set; } = 0.25f;

	/// <summary>
	/// Field-wide AI difficulty, 0–100 (saved). Scales how much power the AI uses and how hard it corners,
	/// on top of each driver's own Skill. On a flat-out oval the power cap is what decides lap time.
	/// </summary>
	[ConVar( "oo_ai_strength", ConVarFlags.Saved, Min = 0, Max = 100, Help = "AI difficulty 0-100. Lower = slower AI." )]
	public static float Strength { get; set; } = 50f;

	static float StrengthFraction => Math.Clamp( Strength, 0f, 100f ) / 100f;

	public OvalCar Car { get; private set; }

	/// <summary>Starting row (0 = front). Under pace this driver holds that slot behind the pace car.</summary>
	public int GridRow { get; set; }

	/// <summary>Hard speed cap (m/s) set from outside, e.g. by the race director for the pace car. Null = none.</summary>
	public float? SpeedCap { get; set; }

	/// <summary>Forced lane (fraction of width; negative = onto the apron/infield). Null = race normally.</summary>
	public float? LaneOverride { get; set; }

	/// <summary>How many times this driver has had to put itself back on track.</summary>
	public int Resets { get; private set; }

	const float M = CarPhysics.InchesPerMeter;
	const float Wheelbase = 2.8f;          // m, for pure-pursuit steering
	const float BrakeDecel = 9f;           // m/s² the AI plans with (well inside what the car can do)
	/// <summary>Racing lanes as fractions of the track width up from the inside edge.</summary>
	// A property, not a static field: hot reload keeps old static field values, which hid lane tweaks while testing.
	public static float[] LaneFractions => new[] { 0.2f, 0.5f, 0.8f }; // ~5.4 m apart on an 18 m track

	float _lane;            // current target lane (fraction of width)
	float _steer;           // current steering input, rate-limited
	float _throttle;        // current throttle, rate-limited
	float _lastHere;        // last tick's lane position, for lateral speed
	TimeUntil _holdLane;    // don't drift back to the home lane until this runs out
	TimeSince _slowFor;     // how long we've been barely moving
	TimeSince _alive;

	protected override void OnStart()
	{
		Car = GetComponent<OvalCar>();
		Track ??= Scene.GetAllComponents<OvalTrack>().FirstOrDefault();
		_lane = PreferredLane;
		_holdLane = 8f; // settle into line off the start before any passing
		_alive = 0;
		_slowFor = 0;
	}

	protected override void OnFixedUpdate()
	{
		if ( Car is null || Track is null ) return;
		Car.AssistedSteering = false;

		var (s, offset) = Track.Project( WorldPosition );
		var speed = Vector3.Dot( Car.Body.GetVelocityAtPoint( WorldPosition ), WorldRotation.Forward ) / M;
		var width = Track.TrackWidth;
		var here = (offset + width / 2f) / width; // where we actually are, as a lane fraction

		// --- Traffic. Keep a speed-based gap to anything ahead of where we are now or where we're heading.
		var targetSpeed = CornerLimitedSpeed( s );
		var safeGap = 7f + speed * 0.12f;           // ~1 car length + 0.12 s
		var ahead = new[] { Nearest( s, here, 0f, 150f ), Nearest( s, _lane, 0f, 150f ) };
		foreach ( var car in ahead )
		{
			if ( car is not { } c ) continue;
			// Far back: fastest speed we can still scrub down to theirs before the safe gap (v² = u² + 2as).
			// Inside it: ease back toward the gap.
			var room = c.Gap - safeGap;
			var limit = room > 0
				? MathF.Sqrt( MathF.Max( 0f, c.Speed ) * MathF.Max( 0f, c.Speed ) + 2f * BrakeDecel * room )
				: c.Speed + room * 0.5f;
			targetSpeed = MathF.Min( targetSpeed, limit );
		}

		// Under pace (formation lap): hold our grid slot behind the pace reference, two-wide, no passing.
		var director = RaceDirector.Current;
		var pacing = director is { State: RaceDirector.Phase.Pace } && LaneOverride is null;
		if ( pacing )
		{
			var slot = director.PaceProgress - (GridRow + 1) * director.RowSpacing;
			var behind = slot - director.ProgressOf( Car );
			targetSpeed = MathF.Min( targetSpeed, director.PaceSpeed + Math.Clamp( behind * 0.5f, -8f, 8f ) );
			_lane = PreferredLane;
			_slowFor = 0; // rolling away from a standstill isn't "stalled"
		}

		// Told where to be and how fast (the pace car).
		if ( LaneOverride is { } forcedLane ) _lane = forcedLane;
		if ( SpeedCap is { } cap ) { targetSpeed = MathF.Min( targetSpeed, cap ); _slowFor = 0; }

		// Stuck behind someone in our lane and closing? Go round, if the other lane is clear well behind and ahead.
		// Lane changes happen on the straights only: sliding across 24° banking at speed is how spins start.
		var onStraight = float.IsInfinity( Track.CornerRadius( s ) ) && float.IsInfinity( Track.CornerRadius( s + 60f ) );
		var blocker = ahead[1];
		// Something much slower (crashed, stalled) closing fast is an emergency: swerve wherever we are.
		var emergency = blocker is { } e && e.Speed < speed - 10f && e.Gap < speed * 2f && !pacing;
		var canMove = ((onStraight && _holdLane <= 0f) || emergency) && !pacing && LaneOverride is null;
		if ( canMove && blocker is { } b && b.Gap < MathF.Max( safeGap + 20f, emergency ? speed * 2f : 0f ) && speed > b.Speed - 1f )
		{
			var escape = LaneFractions.Where( l => l != _lane && MathF.Abs( l - _lane ) < 0.3f && Nearest( s, l, -12f, safeGap + 25f ) is null )
				.OrderBy( l => MathF.Abs( l - PreferredLane ) )
				.Select( l => (float?)l ).FirstOrDefault();
			if ( escape is { } lane ) { _lane = lane; _holdLane = 4f; }
		}
		else if ( canMove && _lane != PreferredLane && Nearest( s, PreferredLane, -12f, safeGap + 25f ) is null )
		{
			_lane = PreferredLane;
			_holdLane = 4f;
		}

		// --- Steering: pure pursuit to a point on our lane further down the track.
		// Pursuit alone lets the car push wide in long turns (the tyres need slip it doesn't account for),
		// so aim past the lane by however far we're off it, damped by how fast we're already moving back
		// (an integral term here made the car weave ±5 m with a lap-long period).
		var laneError = (_lane - here) * width;                    // metres; + = we're below the lane
		var lateralSpeed = (here - _lastHere) * width / Time.Delta; // m/s; + = moving up the track
		_lastHere = here;
		var aim = _lane * width + Math.Clamp( 0.8f * laneError - 0.6f * lateralSpeed, -5f, 5f );

		var lookahead = MathF.Max( 12f, speed * 0.7f );
		var target = Track.WorldTransform.PointToWorld( Track.SurfacePoint( s + lookahead, aim ) * M );
		var local = WorldTransform.PointToLocal( target ) / M;
		var alpha = MathF.Atan2( local.y, local.x );
		var steerDeg = MathF.Atan( 2f * Wheelbase * MathF.Sin( alpha ) / lookahead ).RadianToDegree();
		// Catch slides like a driver: steer the front wheels toward where the car is actually going.
		// beta = sideslip, the angle between the nose and the direction of travel (+ = sliding left).
		var velLocal = WorldRotation.Inverse * Car.Body.GetVelocityAtPoint( WorldPosition );
		var beta = speed > 5f ? MathF.Atan2( velLocal.y, velLocal.x ).RadianToDegree() : 0f;
		// ~2° of slip is normal cornering; only the excess is a slide to catch.
		steerDeg += MathF.Sign( beta ) * MathF.Max( 0f, MathF.Abs( beta ) - 3f );

		// Hands, not a servo: limited steering speed, so it can't snap the car into a spin.
		var wanted = Math.Clamp( steerDeg / Car.Setup.MaxSteerDegrees, -1f, 1f );
		_steer = _steer.Approach( wanted, 4f * Time.Delta );
		Car.SteerInput = _steer;

		// --- Pedals: chase the target speed. Lift first; only brake when well over it.
		// Feather the throttle while the rear is stepping out, so power doesn't turn a slide into a spin.
		var error = targetSpeed - speed;
		var traction = Math.Clamp( 1f - (MathF.Abs( beta ) - 3f) / 5f, 0f, 1f );
		// Squeeze and ease the pedal (full travel in ~0.4 s) rather than stabbing it; abrupt lifts mid-corner unsettle the rear.
		var maxThrottle = 0.8f + 0.2f * StrengthFraction; // 0 strength = 80% power
		_throttle = _throttle.Approach( Math.Clamp( error * 0.4f, 0f, maxThrottle ) * traction, 2.5f * Time.Delta );
		Car.ThrottleInput = _throttle;
		Car.BrakeInput = Math.Clamp( (-error - 3f) * 0.15f, 0f, 1f );

		// --- Recovery: crashed or stalled for 3 s, put it back on its lane facing the right way.
		if ( speed > 3f || _alive < 5f ) _slowFor = 0;
		if ( _slowFor > 3f ) ResetOnTrack( s );
	}

	/// <summary>Fastest we can be going now and still make every corner in the next 150 m.</summary>
	float CornerLimitedSpeed( float s )
	{
		var best = float.PositiveInfinity;
		for ( var d = 0f; d <= 150f; d += 10f )
		{
			var corner = CornerSpeed( s + d );
			best = MathF.Min( best, MathF.Sqrt( corner * corner + 2f * BrakeDecel * d ) );
		}
		return best;
	}

	/// <summary>
	/// Max speed through a banked turn, scaled by skill. Banked-curve limit F = (sinθ + μcosθ)/(cosθ − μsinθ),
	/// with downforce adding k·v² of extra "gravity" (k = ½ρ·ClA/m): v² = gRF / (1 − RkF).
	/// </summary>
	float CornerSpeed( float s )
	{
		const float noLimit = 200f;
		var r = Track.CornerRadius( s );
		if ( float.IsInfinity( r ) ) return noLimit;

		var setup = Car.Setup;
		var bank = Track.Banking( s ).DegreeToRadian();
		var mu = setup.Grip * 0.9f;
		var den = MathF.Cos( bank ) - mu * MathF.Sin( bank );
		if ( den <= 0.01f ) return noLimit; // banking + grip could hold any speed
		var f = (MathF.Sin( bank ) + mu * MathF.Cos( bank )) / den;

		var k = 0.5f * CarPhysics.AirDensity * setup.DownforceClA / setup.MassKg;
		var rest = 1f - r * k * f;
		if ( rest <= 0.01f ) return noLimit; // downforce grows faster than the cornering need
		return MathF.Sqrt( 9.81f * r * f / rest ) * Skill * (0.88f + 0.12f * StrengthFraction);
	}

	/// <summary>Closest other car whose lap distance is between <paramref name="from"/> and <paramref name="to"/> metres ahead of ours and that's within a car-width of <paramref name="lane"/>.</summary>
	(float Gap, float Speed)? Nearest( float s, float lane, float from, float to )
	{
		(float Gap, float Speed)? best = null;
		var length = Track.Length;
		foreach ( var other in Scene.GetAllComponents<OvalCar>() )
		{
			if ( other == Car ) continue;
			var (os, offset) = Track.Project( other.WorldPosition );
			var gap = ((os - s) % length + length * 1.5f) % length - length / 2f; // signed, wrapped
			if ( gap < from || gap > to ) continue;

			var across = (offset + Track.TrackWidth / 2f) / Track.TrackWidth;
			if ( MathF.Abs( across - lane ) * Track.TrackWidth > 2.4f ) continue;
			if ( best is null || gap < best.Value.Gap )
				best = (gap, Vector3.Dot( other.Body.GetVelocityAtPoint( other.WorldPosition ), other.WorldRotation.Forward ) / M);
		}
		return best;
	}

	void ResetOnTrack( float s )
	{
		// Never drop back in on top of, or just in front of, another car. If no lane is clear, wait.
		var clear = LaneFractions.OrderBy( l => MathF.Abs( l - PreferredLane ) ).Cast<float?>()
			.FirstOrDefault( l => Nearest( s, l.Value, -25f, 15f ) is null );
		if ( clear is null ) return;
		_lane = clear.Value;

		var (_, heading) = Track.Centerline( s );
		var pos = Track.SurfacePoint( s, _lane * Track.TrackWidth ) + Vector3.Up * 0.8f;
		WorldPosition = Track.WorldTransform.PointToWorld( pos * M );
		WorldRotation = Track.WorldRotation * Rotation.LookAt( heading );
		Car.Body.Velocity = 0;
		Car.Body.AngularVelocity = 0;
		_slowFor = 0;
		_alive = 0;
		_steer = 0;
		Resets++;
	}
}
