namespace OpenOval;

/// <summary>Put on the camera GameObject and point Target at the car.</summary>
public sealed class ChaseCamera : Component
{
	[Property] public GameObject Target { get; set; }
	[Property] public float Distance { get; set; } = 220f;
	[Property] public float Height { get; set; } = 70f;

	protected override void OnUpdate()
	{
		if ( Target is null ) return;

		var rot = Rotation.FromYaw( Target.WorldRotation.Yaw() );
		var goal = Target.WorldPosition - rot.Forward * Distance + Vector3.Up * Height;
		WorldPosition = WorldPosition.LerpTo( goal, Time.Delta * 8f );
		WorldRotation = Rotation.LookAt( Target.WorldPosition + Vector3.Up * 30f - WorldPosition );
	}
}
