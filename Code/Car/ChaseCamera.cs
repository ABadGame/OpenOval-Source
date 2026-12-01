namespace OpenOval;

/// <summary>
/// The driving camera, with the set of views NASCAR games have: cockpit, roof cam, hood, bumper, near and far
/// chase, trackside TV cameras, a blimp shot and a rear-facing roof cam. View cycles forward, ViewPrev back,
/// LookBack (hold) shows the rear roof cam. The view is saved (oo_camera).
/// Each view can be adjusted in-car, Assetto Corsa style (seat/position, tilt, field of view, reset), saved per view
/// (oo_camera_adjust). Keys are rebindable input actions in the "Camera" group.
/// </summary>
public sealed class ChaseCamera : Component
{
	public enum View { Cockpit, Roof, Hood, Bumper, ChaseNear, ChaseFar, TV, Blimp, RoofRear }

	static readonly View[] Views = Enum.GetValues<View>();

	public static string Name( View v ) => v switch
	{
		View.Cockpit => "COCKPIT",
		View.Roof => "ROOF CAM",
		View.Hood => "HOOD",
		View.Bumper => "BUMPER",
		View.ChaseNear => "CHASE",
		View.ChaseFar => "CHASE FAR",
		View.TV => "TV",
		View.Blimp => "BLIMP",
		_ => "ROOF CAM · REAR",
	};

	[Property] public GameObject Target { get; set; }

	[ConVar( "oo_camera", ConVarFlags.Saved, Help = "Driving camera: 0 cockpit, 1 roof, 2 hood, 3 bumper, 4 chase, 5 chase far, 6 TV, 7 blimp, 8 rear roof." )]
	public static int SavedView { get; set; } = 0;

	/// <summary>Per-view adjustments: "fwd,left,up,pitch,fov" per view, separated by ';' in View order (metres, degrees).</summary>
	[ConVar( "oo_camera_adjust", ConVarFlags.Saved, Help = "Saved camera adjustments per view." )]
	public static string SavedAdjust { get; set; } = "";

	public View Current => (View)Math.Clamp( SavedView, 0, Views.Length - 1 );

	/// <summary>The view on screen right now (Current, or the rear view while LookBack is held).</summary>
	public View Showing { get; private set; }

	/// <summary>An adjustment on top of a view's default position, tilt and field of view.</summary>
	public record struct Adjust( Vector3 Offset, float Pitch, float Fov );

	enum Kind { Mounted, Chase, Tv, Blimp }

	/// <summary>Defaults per view: kind, mount point (body space, m) or chase distance/height (m), tilt (deg), yaw (deg), FOV.</summary>
	static (Kind Kind, Vector3 Mount, float Pitch, float Yaw, float Fov) Default( View v ) => v switch
	{
		View.Cockpit => (Kind.Mounted, CarBody.EyePosition, 9f, 0f, 75f),
		View.Roof => (Kind.Mounted, new Vector3( -0.45f, 0f, 1.55f ), 7f, 0f, 72f),
		View.Hood => (Kind.Mounted, new Vector3( 0.95f, 0f, 1.05f ), 3f, 0f, 70f),
		View.Bumper => (Kind.Mounted, new Vector3( 2.62f, 0f, 0.45f ), 1f, 0f, 80f),
		View.ChaseNear => (Kind.Chase, new Vector3( 5.6f, 0f, 1.8f ), 0f, 0f, 70f),
		View.ChaseFar => (Kind.Chase, new Vector3( 11f, 0f, 3.6f ), 0f, 0f, 62f),
		View.TV => (Kind.Tv, Vector3.Zero, 0f, 0f, 0f),
		View.Blimp => (Kind.Blimp, new Vector3( 45f, 0f, 110f ), 0f, 0f, 35f),
		_ => (Kind.Mounted, new Vector3( -0.6f, 0f, 1.42f ), 4f, 180f, 72f),
	};

	const float M = CarPhysics.InchesPerMeter;
	const float MoveSpeed = 0.25f;   // m/s while a seat key is held
	const float TiltSpeed = 15f;     // deg/s
	const float FovSpeed = 20f;      // deg/s

	readonly Adjust[] _adjust = new Adjust[Views.Length];
	float _lookYaw, _lookPitch;   // current head turn, eased toward the target
	float _freeYaw, _freePitch;   // accumulated mouse free look while FreeLook is held
	bool _loaded;
	bool _dirty;
	TimeSince _sinceChange;
	TimeSince _sinceSwitch = 100f;
	float _defaultZNear = -1f;
	View? _applied;

	/// <summary>What the camera adjustment currently is for the view on screen (for a HUD readout).</summary>
	public Adjust CurrentAdjust => _adjust[(int)Showing];
	public bool RecentlyAdjusted => _sinceChange < 2f;
	public bool RecentlySwitched => _sinceSwitch < 1.5f;

	protected override void OnUpdate()
	{
		if ( Target is null ) return;
		if ( !_loaded ) Load();
		var body = Target.GetComponentInChildren<CarBody>();
		var cam = GetComponent<CameraComponent>();
		if ( cam is not null && _defaultZNear < 0 ) _defaultZNear = cam.ZNear;

		if ( Input.Pressed( "View" ) ) Cycle( +1 );
		if ( Input.Pressed( "ViewPrev" ) ) Cycle( -1 );

		var view = Input.Down( "LookBack" ) ? View.RoofRear : Current;
		var def = Default( view );
		if ( body is null && def.Kind == Kind.Mounted ) view = View.ChaseNear;
		Showing = view;
		def = Default( view );

		if ( _applied != view )
		{
			_applied = view;
			body?.SetCockpitView( view == View.Cockpit );
			if ( cam is not null ) cam.ZNear = view == View.Cockpit ? 1f : _defaultZNear; // the dash is inches from your eye
		}

		AdjustFromInput( view, def.Kind );
		UpdateLook();
		var adj = _adjust[(int)view];
		var fov = def.Fov;

		switch ( def.Kind )
		{
			case Kind.Mounted:
				Mount( body, def.Mount + adj.Offset, def.Pitch + adj.Pitch, def.Yaw );
				break;
			case Kind.Chase:
				Chase( def.Mount, adj );
				break;
			case Kind.Blimp:
				Blimp( def.Mount, adj );
				break;
			case Kind.Tv:
				if ( Scene.GetAllComponents<OvalTrack>().FirstOrDefault() is { } track )
				{
					var shot = TvCamera.Shot( track, Target.WorldPosition );
					WorldPosition = shot.Position;
					WorldRotation = Rotation.Slerp( WorldRotation, shot.Rotation, Time.Delta * 10f );
					fov = shot.Fov;
				}
				break;
		}

		if ( cam is not null ) cam.FieldOfView = Math.Clamp( fov + adj.Fov, 10f, 120f );

		// Save a moment after the last change rather than every frame a key is held.
		if ( _dirty && _sinceChange > 1f ) Save();
	}

	void Cycle( int step )
	{
		var next = ((int)Current + step + Views.Length) % Views.Length;
		ConsoleSystem.Run( $"oo_camera {next}" );
		_sinceSwitch = 0;
	}

	void AdjustFromInput( View view, Kind kind )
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
		if ( kind == Kind.Tv ) move = Vector3.Zero; // TV cameras stand where the broadcaster puts them; zoom still works

		var a = _adjust[(int)view];
		if ( Input.Pressed( "CamReset" ) ) { a = default; Changed(); }
		if ( move != Vector3.Zero || tilt != 0 || fov != 0 )
		{
			// Mounted views stay near the car; chase and blimp can be pulled much further out.
			// The cockpit eye stays within a real seat's range so it can't leave the cabin.
			var (reach, speed) = kind switch { Kind.Mounted when view == View.Cockpit => (0.25f, 1f), Kind.Mounted => (0.5f, 1f), Kind.Blimp => (60f, 40f), _ => (6f, 4f) };
			var o = a.Offset + move * MoveSpeed * speed * dt;
			a.Offset = new Vector3( Math.Clamp( o.x, -reach, reach ), Math.Clamp( o.y, -reach, reach ), Math.Clamp( o.z, -reach, reach ) );
			a.Pitch = Math.Clamp( a.Pitch + tilt * TiltSpeed * dt, -30f, 30f );
			a.Fov = Math.Clamp( a.Fov + fov * FovSpeed * dt, -45f, 45f );
			Changed();
		}
		_adjust[(int)view] = a;
	}

	void Changed() { _dirty = true; _sinceChange = 0; }

	/// <summary>
	/// Head movement: glance left/right (both together = look back), free look with the mouse while FreeLook is held,
	/// or the right stick on a gamepad. Everything eases back to straight ahead when released.
	/// </summary>
	void UpdateLook()
	{
		var dt = RealTime.Delta;

		if ( Input.Down( "FreeLook" ) )
		{
			var look = Input.AnalogLook;
			_freeYaw = Math.Clamp( _freeYaw + look.yaw, -150f, 150f );
			_freePitch = Math.Clamp( _freePitch + look.pitch, -60f, 60f );
		}
		else
		{
			var back = 1f - MathF.Exp( -dt * 6f );
			_freeYaw = MathX.Lerp( _freeYaw, 0f, back );
			_freePitch = MathX.Lerp( _freePitch, 0f, back );
		}

		bool left = Input.Down( "LookLeft" ), right = Input.Down( "LookRight" );
		var glance = left && right ? 180f : left ? 80f : right ? -80f : 0f;

		// Right stick turns the head directly and springs back (stick left = look left).
		var stickYaw = -Input.GetAnalog( InputAnalog.RightStickX ) * 110f;
		var stickPitch = Input.GetAnalog( InputAnalog.RightStickY ) * 35f;

		var ease = 1f - MathF.Exp( -dt * 12f );
		_lookYaw = MathX.Lerp( _lookYaw, glance + stickYaw + _freeYaw, ease );
		_lookPitch = MathX.Lerp( _lookPitch, stickPitch + _freePitch, ease );
	}

	/// <summary>Rigidly fixed to the car, the way a sim camera is: the horizon tilts with the banking.</summary>
	void Mount( CarBody body, Vector3 bodySpaceMetres, float pitch, float yaw )
	{
		WorldPosition = body.WorldTransform.PointToWorld( bodySpaceMetres * M );
		WorldRotation = body.WorldRotation * Rotation.FromYaw( yaw + _lookYaw ) * Rotation.FromPitch( pitch + _lookPitch );
	}

	/// <summary>Follows from behind: <paramref name="distanceHeight"/>.x metres back, .z up; offsets pull it closer/higher.</summary>
	void Chase( Vector3 distanceHeight, Adjust adj )
	{
		// Looking around from a chase view swings the camera around the car.
		var rot = Rotation.FromYaw( Target.WorldRotation.Yaw() + _lookYaw );
		var distance = MathF.Max( 1.5f, distanceHeight.x - adj.Offset.x ) * M;
		var goal = Target.WorldPosition - rot.Forward * distance + rot.Left * adj.Offset.y * M + Vector3.Up * (distanceHeight.z + adj.Offset.z) * M;
		WorldPosition = WorldPosition.LerpTo( goal, Time.Delta * 8f );
		WorldRotation = Rotation.LookAt( Target.WorldPosition + Vector3.Up * 30f - WorldPosition ) * Rotation.FromPitch( adj.Pitch );
	}

	/// <summary>Hangs high behind the car looking down at it, with slow, smooth movement like an airship.</summary>
	void Blimp( Vector3 distanceHeight, Adjust adj )
	{
		var rot = Rotation.FromYaw( Target.WorldRotation.Yaw() );
		var goal = Target.WorldPosition - rot.Forward * (distanceHeight.x - adj.Offset.x) * M + rot.Left * adj.Offset.y * M
			+ Vector3.Up * (distanceHeight.z + adj.Offset.z) * M;
		WorldPosition = WorldPosition.LerpTo( goal, Time.Delta * 1.5f );
		WorldRotation = Rotation.Slerp( WorldRotation, Rotation.LookAt( Target.WorldPosition - WorldPosition ) * Rotation.FromPitch( adj.Pitch ), Time.Delta * 4f );
	}

	void Load()
	{
		_loaded = true;
		var views = (SavedAdjust ?? "").Split( ';' );
		var inv = System.Globalization.CultureInfo.InvariantCulture;
		for ( var i = 0; i < _adjust.Length && i < views.Length; i++ )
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
