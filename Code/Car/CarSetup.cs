namespace OpenOval;

/// <summary>
/// Everything that makes a car drive the way it does. Saved as a .oocar asset so modders
/// can add or tune cars without touching code. All values are SI units (kg, m, N, Nm);
/// the car converts them to engine units (inches) itself.
/// </summary>
[AssetType( Name = "OpenOval Car Setup", Extension = "oocar", Category = "OpenOval" )]
public sealed class CarSetup : GameResource
{
	[Property, Group( "Chassis" )] public float MassKg { get; set; } = 1590f;
	[Property, Group( "Chassis" )] public float CenterOfMassHeight { get; set; } = 0.43f; // m above ground

	[Property, Group( "Engine" )] public float PeakTorqueNm { get; set; } = 570f;
	[Property, Group( "Engine" )] public float PeakTorqueRpm { get; set; } = 7000f;
	[Property, Group( "Engine" )] public float RedlineRpm { get; set; } = 9200f;
	[Property, Group( "Engine" )] public float IdleRpm { get; set; } = 1500f;

	[Property, Group( "Drivetrain" )] public List<float> GearRatios { get; set; } = new() { 2.20f, 1.60f, 1.25f, 1.00f };
	[Property, Group( "Drivetrain" )] public float FinalDrive { get; set; } = 3.90f;
	[Property, Group( "Drivetrain" )] public float DrivetrainEfficiency { get; set; } = 0.85f;

	[Property, Group( "Brakes" )] public float MaxBrakeForceN { get; set; } = 18000f;
	[Property, Group( "Brakes" ), Range( 0, 1 )] public float BrakeBiasFront { get; set; } = 0.58f;

	[Property, Group( "Suspension" )] public float SpringRateFront { get; set; } = 90000f; // N/m
	[Property, Group( "Suspension" )] public float SpringRateRear { get; set; } = 70000f;
	[Property, Group( "Suspension" )] public float DamperRate { get; set; } = 6000f; // N·s/m
	[Property, Group( "Suspension" )] public float RestLength { get; set; } = 0.12f; // m

	[Property, Group( "Tires" )] public float WheelRadius { get; set; } = 0.34f;
	[Property, Group( "Tires" )] public float Grip { get; set; } = 1.35f; // peak friction coefficient
	[Property, Group( "Tires" )] public float MaxSteerDegrees { get; set; } = 18f;
	[Property, Group( "Tires" )] public float SteerRateDegPerSec { get; set; } = 60f; // how fast the front wheels can turn
	/// <summary>Above this speed (m/s) full input gives less lock, so keyboard/pad can't over-steer. 0 = off. Ignored in wheel mode (oo_wheel 1).</summary>
	[Property, Group( "Tires" )] public float SteerLimitSpeed { get; set; } = 12f;
	[Property, Group( "Tires" )] public float MinSteerDegrees { get; set; } = 3f;

	[Property, Group( "Aero" )] public float DownforceClA { get; set; } = 2.4f; // lift coeff × frontal area, m²
	[Property, Group( "Aero" )] public float DragCdA { get; set; } = 0.95f;
}
