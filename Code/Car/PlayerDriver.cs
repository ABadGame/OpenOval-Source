namespace OpenOval;

/// <summary>Put on the car you drive: feeds keyboard / gamepad / wheel input into its <see cref="OvalCar"/>.</summary>
public sealed class PlayerDriver : Component
{
	OvalCar _car;

	protected override void OnFixedUpdate()
	{
		_car ??= GetComponent<OvalCar>();
		if ( _car is null ) return;

		var (steer, throttle, brake) = DriverInput.Read();
		_car.SteerInput = steer;
		_car.ThrottleInput = throttle;
		_car.BrakeInput = brake;
		_car.AssistedSteering = !DriverInput.WheelMode;
	}
}
