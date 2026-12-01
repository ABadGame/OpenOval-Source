namespace OpenOval;

/// <summary>
/// Raycast-suspension stock car. Put it on a GameObject with a Rigidbody and a collider,
/// add four child GameObjects at the wheel centres, and assign a CarSetup asset.
/// Coordinates: +X forward, +Y left, +Z up, 1 unit = 1 inch.
/// </summary>
public sealed class OvalCar : Component
{
	[Property, RequireComponent] public Rigidbody Body { get; set; }
	[Property] public CarSetup Setup { get; set; }

	[Property, Group( "Wheels" )] public GameObject FrontLeft { get; set; }
	[Property, Group( "Wheels" )] public GameObject FrontRight { get; set; }
	[Property, Group( "Wheels" )] public GameObject RearLeft { get; set; }
	[Property, Group( "Wheels" )] public GameObject RearRight { get; set; }

	/// <summary>
	/// Controls, written every fixed tick by whatever drives this car (<see cref="PlayerDriver"/> or <see cref="AiDriver"/>).
	/// Steer -1 (right) .. 1 (left), throttle and brake 0..1.
	/// </summary>
	public float SteerInput, ThrottleInput, BrakeInput;

	/// <summary>Keyboard/pad steering help (speed-limited lock, rate limit). Off for wheels and AI, which steer directly.</summary>
	public bool AssistedSteering = true;

	/// <summary>0 = clean air, up to ~0.45 = drag cut by running close behind another car. For HUD/AI.</summary>
	public float Draft { get; private set; }

	public int Gear { get; private set; }
	public float Rpm { get; private set; }
	public float SpeedMph { get; private set; }

	// For visuals: front-wheel steer (degrees, +left), and per wheel FL/FR/RL/RR how far the wheel
	// centre hangs below its anchor (inches) and how far it has rolled (radians).
	public float SteerAngle => _steer;
	public readonly float[] WheelDrop = new float[4];
	public readonly float[] WheelSpin = new float[4];

	readonly float[] _lastCompression = new float[4];
	float _steer;
	const float M = CarPhysics.InchesPerMeter;

	protected override void OnStart()
	{
		Setup ??= new CarSetup();
		Body.MassOverride = Setup.MassKg;
		// shortcut: real-world gravity set from the car; move to a scene/game manager once there is one.
		Scene.PhysicsWorld.Gravity = Vector3.Down * 9.81f * M;

		// Collider centre is far too high for a stock car; place CoM from the setup, measured from the wheel centres.
		if ( FrontLeft is null ) return;
		Body.PhysicsBody.OverrideMassCenter = true;
		Body.PhysicsBody.LocalMassCenter = new Vector3( 0, 0, FrontLeft.LocalPosition.z + (Setup.CenterOfMassHeight - Setup.WheelRadius) * M );
	}

	protected override void OnFixedUpdate()
	{
		if ( Setup is null || FrontLeft is null || FrontRight is null || RearLeft is null || RearRight is null ) return;

		var s = Setup;
		var dt = Time.Delta;
		var steerInput = Math.Clamp( SteerInput, -1f, 1f );
		var throttle = Math.Clamp( ThrottleInput, 0f, 1f );
		var brake = Math.Clamp( BrakeInput, 0f, 1f );
		var velocity = Body.GetVelocityAtPoint( WorldPosition ) / M;
		var forwardSpeed = Vector3.Dot( velocity, WorldRotation.Forward );

		float steer;
		if ( !AssistedSteering )
		{
			// A real wheel or the AI: what the driver turns is what the tyres get.
			steer = _steer = steerInput * s.MaxSteerDegrees;
		}
		else
		{
			// Keyboard/pad assists. Lock shrinks ~1/speed past SteerLimitSpeed: full input at 115 mph is ~4°, roughly what a driver really uses.
			var lockDeg = s.SteerLimitSpeed > 0
				? Math.Clamp( s.MaxSteerDegrees * s.SteerLimitSpeed / MathF.Abs( forwardSpeed ), s.MinSteerDegrees, s.MaxSteerDegrees )
				: s.MaxSteerDegrees;
			steer = _steer = _steer.Approach( steerInput * lockDeg, s.SteerRateDegPerSec * dt ); // +Y = left
		}
		SpeedMph = velocity.Length * 2.23694f;

		// Automatic gearbox: shift up near redline, down when lugging.
		Rpm = CarPhysics.EngineRpm( s, forwardSpeed, Gear );
		if ( Rpm > s.RedlineRpm * 0.97f && Gear < s.GearRatios.Count - 1 ) Gear++;
		else if ( Gear > 0 && CarPhysics.EngineRpm( s, forwardSpeed, Gear - 1 ) < s.RedlineRpm * 0.8f ) Gear--;
		Rpm = CarPhysics.EngineRpm( s, forwardSpeed, Gear );

		var drivePerRearWheel = CarPhysics.DriveForce( s, Rpm, Gear, throttle ) * 0.5f;

		Wheel( 0, FrontLeft, steer, 0f, s.SpringRateFront, brake * s.BrakeBiasFront * 0.5f, dt );
		Wheel( 1, FrontRight, steer, 0f, s.SpringRateFront, brake * s.BrakeBiasFront * 0.5f, dt );
		Wheel( 2, RearLeft, 0f, drivePerRearWheel, s.SpringRateRear, brake * (1 - s.BrakeBiasFront) * 0.5f, dt );
		Wheel( 3, RearRight, 0f, drivePerRearWheel, s.SpringRateRear, brake * (1 - s.BrakeBiasFront) * 0.5f, dt );

		// Aero: downforce through the body, drag against travel, less drag in another car's wake.
		var speed = velocity.Length;
		Draft = CurrentDraft();
		Body.ApplyForce( -WorldRotation.Up * CarPhysics.AeroForce( s.DownforceClA, speed ) * M );
		if ( speed > 0.1f )
			Body.ApplyForce( -velocity.Normal * CarPhysics.AeroForce( s.DragCdA, speed ) * (1f - Draft) * M );
	}

	/// <summary>Strongest draft from any car just ahead of us and roughly in line.</summary>
	float CurrentDraft()
	{
		var best = 0f;
		var fwd = WorldRotation.Forward;
		var left = WorldRotation.Left;
		foreach ( var other in Scene.GetAllComponents<OvalCar>() )
		{
			if ( other == this ) continue;
			var d = (other.WorldPosition - WorldPosition) / M;
			best = MathF.Max( best, CarPhysics.DraftFactor( Vector3.Dot( d, fwd ), Vector3.Dot( d, left ) ) );
		}
		return best;
	}

	void Wheel( int i, GameObject wheel, float steerDeg, float driveN, float springRate, float brakeFraction, float dt )
	{
		var s = Setup;
		var up = WorldRotation.Up;
		var origin = wheel.WorldPosition;
		var reach = (s.RestLength + s.WheelRadius) * M;

		var tr = Scene.Trace.Ray( origin, origin - up * reach ).IgnoreGameObjectHierarchy( GameObject ).Run();
		if ( !tr.Hit ) { _lastCompression[i] = 0; WheelDrop[i] = s.RestLength * M; return; }
		WheelDrop[i] = tr.Distance - s.WheelRadius * M;

		// Suspension (SI), then the load it carries is what the tire can use.
		var compression = s.RestLength + s.WheelRadius - tr.Distance / M;
		var compressionSpeed = (compression - _lastCompression[i]) / dt;
		_lastCompression[i] = compression;
		var load = MathF.Max( 0f, springRate * compression + s.DamperRate * compressionSpeed );

		var steerRot = WorldRotation * Rotation.FromYaw( steerDeg );
		var fwd = steerRot.Forward;
		var side = steerRot.Left;
		var contactVel = Body.GetVelocityAtPoint( tr.HitPosition ) / M;
		var vLong = Vector3.Dot( contactVel, fwd );
		var vLat = Vector3.Dot( contactVel, side );
		WheelSpin[i] += vLong / s.WheelRadius * dt; // rolling, no slip: visual only

		var maxGrip = s.Grip * load;
		var slipAngle = MathF.Atan2( vLat, MathF.Max( MathF.Abs( vLong ), 1f ) );
		var lateral = -CarPhysics.MagicFormula( slipAngle ) * maxGrip;

		// Rolling resistance (~1.5% of load), faded in near zero so it settles instead of jittering.
		var longitudinal = driveN - Math.Clamp( vLong * 5f, -1f, 1f ) * 0.015f * load;
		if ( brakeFraction > 0 && MathF.Abs( vLong ) > 0.1f )
			longitudinal -= MathF.Sign( vLong ) * s.MaxBrakeForceN * brakeFraction;

		// Friction circle: combined force can't exceed what the tire has.
		var total = MathF.Sqrt( lateral * lateral + longitudinal * longitudinal );
		if ( total > maxGrip && total > 0 )
		{
			lateral *= maxGrip / total;
			longitudinal *= maxGrip / total;
		}

		// Ground pushes back along its surface normal, so body pitch/roll doesn't leak into thrust.
		var force = tr.Normal * load + side * lateral + fwd * longitudinal;
		Body.ApplyForceAt( tr.HitPosition, force * M );
	}
}
