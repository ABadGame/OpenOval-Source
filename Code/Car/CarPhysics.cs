using Sandbox.Diagnostics;

namespace OpenOval;

/// <summary>
/// Pure math for the car, kept free of scene code so it can be checked in isolation
/// (run <c>oo_selftest</c> in the console) and swapped out by anyone who wants a better model.
/// </summary>
public static class CarPhysics
{
	public const float InchesPerMeter = 39.3701f;
	public const float AirDensity = 1.225f;

	/// <summary>Simplified Pacejka "magic formula": force fraction (-1..1) of peak grip for a slip value.</summary>
	public static float MagicFormula( float slip, float b = 10f, float c = 1.9f )
		=> MathF.Sin( c * MathF.Atan( b * slip ) );

	/// <summary>Torque curve: a parabola peaking at PeakTorqueRpm, zero past redline.</summary>
	public static float EngineTorque( CarSetup s, float rpm )
	{
		if ( rpm >= s.RedlineRpm ) return 0f;
		var t = (rpm - s.PeakTorqueRpm) / s.RedlineRpm;
		return s.PeakTorqueNm * MathF.Max( 0.3f, 1f - 2f * t * t );
	}

	public static float EngineRpm( CarSetup s, float wheelSpeedMs, int gear )
		=> MathF.Max( s.IdleRpm, MathF.Abs( wheelSpeedMs ) / s.WheelRadius * s.GearRatios[gear] * s.FinalDrive * 60f / (2f * MathF.PI) );

	/// <summary>Total drive force at the contact patches, in newtons.</summary>
	public static float DriveForce( CarSetup s, float rpm, int gear, float throttle )
		=> EngineTorque( s, rpm ) * throttle * s.GearRatios[gear] * s.FinalDrive * s.DrivetrainEfficiency / s.WheelRadius;

	public static float AeroForce( float coeffArea, float speedMs )
		=> 0.5f * AirDensity * coeffArea * speedMs * speedMs;

	/// <summary>
	/// Drag reduction (0..0.45) for a car whose leader is <paramref name="ahead"/> metres in front and
	/// <paramref name="sideways"/> metres to the side. Strongest nose-to-tail, gone by 40 m back or ~2 m off-line.
	/// shortcut: one-way wake only; no push for the lead car or side-draft. Upgrade when packs need it.
	/// </summary>
	public static float DraftFactor( float ahead, float sideways )
	{
		if ( ahead < 4f || ahead > 40f ) return 0f;
		var along = 1f - (ahead - 4f) / 36f;
		var across = Math.Clamp( 1f - MathF.Abs( sideways ) / 2.2f, 0f, 1f );
		return 0.45f * along * across;
	}

	[ConCmd( "oo_selftest" )]
	public static void SelfTest()
	{
		var s = new CarSetup();
		Assert.True( MagicFormula( 0f ) == 0f );
		Assert.True( MagicFormula( 0.1f ) > 0.9f && MagicFormula( -0.1f ) < -0.9f );
		Assert.True( EngineTorque( s, s.PeakTorqueRpm ) == s.PeakTorqueNm );
		Assert.True( EngineTorque( s, s.RedlineRpm + 1 ) == 0f );

		// Top gear at redline should land in Cup-car territory (~180-200 mph).
		var top = s.GearRatios.Count - 1;
		var topSpeedMph = s.RedlineRpm * 2f * MathF.PI * s.WheelRadius / (60f * s.GearRatios[top] * s.FinalDrive) * 2.23694f;
		Assert.True( topSpeedMph > 170f && topSpeedMph < 210f );

		Assert.True( DraftFactor( 5f, 0f ) > 0.4f && DraftFactor( 39f, 0f ) < 0.05f );
		Assert.True( DraftFactor( 2f, 0f ) == 0f && DraftFactor( 10f, 3f ) == 0f && DraftFactor( -10f, 0f ) == 0f );

		Log.Info( $"oo_selftest passed (top speed {topSpeedMph:0} mph)" );
	}
}
