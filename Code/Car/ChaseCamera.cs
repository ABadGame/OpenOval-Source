namespace OpenOval;

/// <summary>
/// The driving camera. Put on the scene camera and point Target at the player's car.
/// Cycles cockpit → hood → bumper → chase with the View key; the choice is saved (oo_camera).
/// Each view can be adjusted in-car, Assetto Corsa style: move the seat forward/back, left/right, up/down,
/// tilt the view, change the field of view, or reset. Adjustments are saved per view (oo_camera_adjust).
/// Keys are rebindable input actions in the "Camera" group (defaults I/K, J/L, U/O, Home/End, [ ], Backspace).
/// </summary>
public sealed class ChaseCamera : Component
{
	public enum View { Cockpit, Hood, Bumper, Chase }

	[Property] public GameObject Target { get; set; }
	[Property] public float Distance { get; set; } = 220f; // chase, inches
	[Property] public float Height { get; set; } = 70f;    // chase, inches

	[ConVar( "oo_camera", ConVarFlags.Saved, Help = "Driving camera: 0 cockpit, 1 hood, 2 bumper, 3 chase." )]
	public static int SavedView { get; set; } = 0;

	/// <summary>Per-view adjustments: "fwd,left,up,pitch,fov" for cockpit;hood;bumper;chase (metres, degrees).</summary>
	[ConVar( "oo_camera_adjust", ConVarFlags.Saved, Help = "Saved camera adjustments per view." )]
	public static string SavedAdjust { get; set; } = "";

	public View Current => (View)Math.Clamp( SavedView, 0, 3 );

	/// <summary>An adjustment on top of a view's default position, tilt and field of view.</summary>
	public record struct Adjust( Vector3 Offset, float Pitch, float Fov );

	/// <summary>Defaults per view: mount point (body space, m), tilt down (deg), field of view (deg).</summary>
	static (Vector3 Mount, float Pitch, float Fov) Default( View v ) => v switch
	{
		View.Cockpit => (CarBody.EyePosition, 9f, 75f),
		View.Hood => (new Vector3( 0.95f, 0f, 1.05f ), 3f, 70f),
		View.Bumper => (new Vector3( 2.62f, 0f, 0.45f ), 1f, 80f),
		_ => (Vector3.Zero, 0f, 70f),
	};

	const float M = CarPhysics.InchesPerMeter;
	const float MoveSpeed = 0.25f;   // m/s while a seat key is held
	const float TiltSpeed = 15f;     // deg/s
	const float FovSpeed = 20f;      // deg/s

	readonly Adjust[] _adjust = new Adjust[4];
	bool _loaded;
	bool _dirty;
	TimeSince _sinceChange;
	float _defaultZNear = -1f;
	View? _applied;

	/// <summary>What the camera adjustment currently is for the active view (for a HUD readout).</summary>
	public Adjust CurrentAdjust => _adjust[(int)Current];
	public bool RecentlyAdjusted => _sinceChange < 2f;

	protected override void OnUpdate()
	{
		if ( Target is null ) return;
		if ( !_loaded ) Load();
		var body = Target.GetComponentInChildren<CarBody>();
		var cam = GetComponent<CameraComponent>();
		if ( cam is not null && _defaultZNear < 0 ) _defaultZNear = cam.ZNear;

		if ( Input.Pressed( "View" ) ) ConsoleSystem.Run( $"oo_camera {((int)Current + 1) % 4}" );

		var view = body is null && Current != View.Chase ? View.Chase : Current;
		if ( _applied != view )
		{
			_applied = view;
			body?.SetCockpitView( view == View.Cockpit );
			if ( cam is not null ) cam.ZNear = view == View.Cockpit ? 1f : _defaultZNear; // the dash is inches from your eye
		}

		AdjustFromInput( view );
		var adj = _adjust[(int)view];
		var def = Default( view );
		if ( cam is not null ) cam.FieldOfView = Math.Clamp( def.Fov + adj.Fov, 30f, 120f );

		if ( view == View.Chase ) Chase( adj );
		else Mount( body, def.Mount + adj.Offset, def.Pitch + adj.Pitch );

		// Save a moment after the last change rather than every frame a key is held.
		if ( _dirty && _sinceChange > 1f ) Save();
	}

	void AdjustFromInput( View view )
	{
		var dt = RealTime.Delta; // works while paused, so you can set up the view from the pause menu too
		var move = Vector3.Zero;
		if ( Input.Down( "CamForward" ) ) move.x += 1;
		if ( Input.Down( "CamBack" ) ) move.x -= 1;
		if ( Input.Down( "CamLeft" ) ) move.y += 1;
		if ( Input.Down( "CamRight" ) ) move.y -= 1;
		if ( Input.Down( "CamUp" ) ) move.z += 1;
		if ( Input.Down( "CamDown" ) ) move.z -= 1;
		var tilt = (Input.Down( "CamTiltDown" ) ? 1 : 0) - (Input.Down( "CamTiltUp" ) ? 1 : 0);
		var fov = (Input.Down( "CamFovUp" ) ? 1 : 0) - (Input.Down( "CamFovDown" ) ? 1 : 0);

		var a = _adjust[(int)view];
		if ( Input.Pressed( "CamReset" ) ) { a = default; Changed(); }
		if ( move != Vector3.Zero || tilt != 0 || fov != 0 )
		{
			// Cockpit/hood/bumper stay near the car; the chase camera can be pulled much further out.
			var reach = view == View.Chase ? 6f : 0.5f;
			var o = a.Offset + move * MoveSpeed * (view == View.Chase ? 4f : 1f) * dt;
			a.Offset = new Vector3( Math.Clamp( o.x, -reach, reach ), Math.Clamp( o.y, -reach, reach ), Math.Clamp( o.z, -reach, reach ) );
			a.Pitch = Math.Clamp( a.Pitch + tilt * TiltSpeed * dt, -30f, 30f );
			a.Fov = Math.Clamp( a.Fov + fov * FovSpeed * dt, -45f, 45f );
			Changed();
		}
		_adjust[(int)view] = a;
	}

	void Changed() { _dirty = true; _sinceChange = 0; }

	/// <summary>Rigidly fixed to the car, the way a sim camera is: the horizon tilts with the banking.</summary>
	void Mount( CarBody body, Vector3 bodySpaceMetres, float pitch )
	{
		WorldPosition = body.WorldTransform.PointToWorld( bodySpaceMetres * M );
		WorldRotation = body.WorldRotation * Rotation.FromPitch( pitch );
	}

	void Chase( Adjust adj )
	{
		var rot = Rotation.FromYaw( Target.WorldRotation.Yaw() );
		var distance = MathF.Max( 60f, Distance - adj.Offset.x * M );
		var goal = Target.WorldPosition - rot.Forward * distance + rot.Left * adj.Offset.y * M + Vector3.Up * (Height + adj.Offset.z * M);
		WorldPosition = WorldPosition.LerpTo( goal, Time.Delta * 8f );
		WorldRotation = Rotation.LookAt( Target.WorldPosition + Vector3.Up * 30f - WorldPosition ) * Rotation.FromPitch( adj.Pitch );
	}

	void Load()
	{
		_loaded = true;
		var views = (SavedAdjust ?? "").Split( ';' );
		var inv = System.Globalization.CultureInfo.InvariantCulture;
		for ( var i = 0; i < 4 && i < views.Length; i++ )
		{
			var p = views[i].Split( ',' );
			if ( p.Length < 5 ) continue;
			float F( int k ) => float.TryParse( p[k], System.Globalization.NumberStyles.Float, inv, out var v ) ? v : 0f;
			_adjust[i] = new Adjust( new Vector3( F( 0 ), F( 1 ), F( 2 ) ), F( 3 ), F( 4 ) );
		}
	}

	void Save()
	{
		_dirty = false;
		var inv = System.Globalization.CultureInfo.InvariantCulture;
		var text = string.Join( ";", _adjust.Select( a => string.Join( ",",
			new[] { a.Offset.x, a.Offset.y, a.Offset.z, a.Pitch, a.Fov }.Select( v => v.ToString( "0.###", inv ) ) ) ) );
		ConsoleSystem.Run( $"oo_camera_adjust \"{text}\"" );
	}
}
