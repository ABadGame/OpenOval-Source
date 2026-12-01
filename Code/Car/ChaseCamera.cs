namespace OpenOval;

/// <summary>
/// The driving camera. Put on the scene camera and point Target at the player's car.
/// Cycles cockpit → hood → bumper → chase with the View key; the choice is saved (oo_camera).
/// </summary>
public sealed class ChaseCamera : Component
{
	public enum View { Cockpit, Hood, Bumper, Chase }

	[Property] public GameObject Target { get; set; }
	[Property] public float Distance { get; set; } = 220f; // chase, inches
	[Property] public float Height { get; set; } = 70f;    // chase, inches

	[ConVar( "oo_camera", ConVarFlags.Saved, Help = "Driving camera: 0 cockpit, 1 hood, 2 bumper, 3 chase." )]
	public static int SavedView { get; set; } = 0;

	public View Current => (View)Math.Clamp( SavedView, 0, 3 );

	const float M = CarPhysics.InchesPerMeter;
	float _defaultZNear = -1f;
	View? _applied;

	protected override void OnUpdate()
	{
		if ( Target is null ) return;
		var body = Target.GetComponentInChildren<CarBody>();
		var cam = GetComponent<CameraComponent>();
		if ( cam is not null && _defaultZNear < 0 ) _defaultZNear = cam.ZNear;

		if ( Input.Pressed( "View" ) ) ConsoleSystem.Run( $"oo_camera {((int)Current + 1) % 4}" );

		var view = body is null && Current != View.Chase ? View.Chase : Current;
		if ( _applied != view )
		{
			_applied = view;
			body?.SetCockpitView( view == View.Cockpit );
			if ( cam is not null )
			{
				cam.FieldOfView = view switch { View.Cockpit => 75f, View.Bumper => 80f, _ => 70f };
				cam.ZNear = view == View.Cockpit ? 1f : _defaultZNear; // the dash is inches from your eye
			}
		}

		switch ( view )
		{
			case View.Cockpit: Mount( body, CarBody.EyePosition, pitch: 4f ); break;
			case View.Hood: Mount( body, new Vector3( 0.95f, 0f, 1.05f ), pitch: 3f ); break;
			case View.Bumper: Mount( body, new Vector3( 2.62f, 0f, 0.45f ), pitch: 1f ); break;
			default: Chase(); break;
		}
	}

	/// <summary>Rigidly fixed to the car, the way a sim camera is: the horizon tilts with the banking.</summary>
	void Mount( CarBody body, Vector3 bodySpaceMetres, float pitch )
	{
		WorldPosition = body.WorldTransform.PointToWorld( bodySpaceMetres * M );
		WorldRotation = body.WorldRotation * Rotation.FromPitch( pitch );
	}

	void Chase()
	{
		var rot = Rotation.FromYaw( Target.WorldRotation.Yaw() );
		var goal = Target.WorldPosition - rot.Forward * Distance + Vector3.Up * Height;
		WorldPosition = WorldPosition.LerpTo( goal, Time.Delta * 8f );
		WorldRotation = Rotation.LookAt( Target.WorldPosition + Vector3.Up * 30f - WorldPosition );
	}
}
