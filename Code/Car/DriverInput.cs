namespace OpenOval;

/// <summary>
/// Reads the driver's controls from keyboard, gamepad, or a steering wheel.
/// s&box sees wheels through Steam Input as a gamepad: map the wheel to the left stick X axis,
/// throttle pedal to the right trigger and brake pedal to the left trigger, then turn on <c>oo_wheel 1</c>.
/// </summary>
public static class DriverInput
{
	/// <summary>
	/// Wheel mode: steering input maps straight to the front wheels (no speed limiting or rate smoothing),
	/// because a real wheel already has the driver's hands and its own physical limits.
	/// </summary>
	[ConVar( "oo_wheel", ConVarFlags.Saved, Help = "1 = steering wheel mode: direct 1:1 steering, no keyboard/gamepad assists." )]
	public static bool WheelMode { get; set; }

	/// <summary>Steer -1 (right) .. 1 (left); throttle and brake 0..1. Keyboard and gamepad work at the same time.</summary>
	public static (float Steer, float Throttle, float Brake) Read()
	{
		var throttle = MathF.Max( Input.Down( "Forward" ) ? 1f : 0f, Trigger( InputAnalog.RightTrigger ) );
		var brake = MathF.Max( Input.Down( "Backward" ) ? 1f : 0f, Trigger( InputAnalog.LeftTrigger ) );
		var steer = Math.Clamp( Input.AnalogMove.y, -1f, 1f ); // keyboard A/D and left stick; +Y = left
		return (steer, throttle, brake);
	}

	static float Trigger( InputAnalog axis ) => Math.Clamp( Input.GetAnalog( axis ), 0f, 1f );
}
