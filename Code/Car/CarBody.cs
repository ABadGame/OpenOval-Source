namespace OpenOval;

/// <summary>
/// Procedural stock car body and wheels. Put on a child of the car whose origin sits on the ground
/// under the car's centre (z = 0 is the road at ride height). Purely visual: physics uses the car's collider.
/// The shape is a loft through cross-sections listed nose to tail, so a different body style is just a different list.
/// </summary>
public sealed class CarBody : Component, Component.ExecuteInEditor
{
	[Property] public OvalCar Car { get; set; }
	[Property] public Color PaintColor { get; set; } = new( 0.8f, 0.05f, 0.05f );
	[Property] public Color TrimColor { get; set; } = new( 0.08f, 0.08f, 0.09f );
	[Property] public float TireWidth { get; set; } = 0.30f; // m

	const float M = CarPhysics.InchesPerMeter;

	/// <summary>One cross-section: x along the car (m, + forward), underside, beltline, half width, roof and roof half width.</summary>
	record struct Station( float X, float Bottom, float Belt, float HalfWidth, float Roof = 0, float RoofHalfWidth = 0 )
	{
		public bool Cabin => Roof > Belt + 0.05f;
	}

	// Roughly a current Cup car: 5.0 m long, 2.0 m wide, 1.28 m tall, 2.79 m wheelbase.
	// Underside rises over each wheel (x = ±1.40) to make the arches.
	static readonly Station[] Stations =
	{
		new(  2.52f, 0.14f, 0.42f, 0.80f ),
		new(  2.40f, 0.09f, 0.66f, 0.97f ),
		new(  2.05f, 0.09f, 0.76f, 1.00f ),
		new(  1.81f, 0.09f, 0.78f, 1.00f ),
		new(  1.79f, 0.48f, 0.78f, 1.00f ),
		new(  1.62f, 0.68f, 0.79f, 1.00f ),
		new(  1.40f, 0.74f, 0.80f, 1.00f ),
		new(  1.18f, 0.68f, 0.81f, 1.00f ),
		new(  1.01f, 0.48f, 0.82f, 1.00f ),
		new(  0.99f, 0.09f, 0.82f, 1.00f ),
		new(  0.85f, 0.09f, 0.86f, 1.00f ),
		new(  0.20f, 0.09f, 0.90f, 1.00f, 1.27f, 0.66f ),
		new( -0.65f, 0.09f, 0.92f, 1.00f, 1.27f, 0.66f ),
		new( -0.99f, 0.09f, 0.93f, 1.00f, 1.15f, 0.68f ),
		new( -1.01f, 0.48f, 0.93f, 1.00f, 1.14f, 0.68f ),
		new( -1.18f, 0.68f, 0.94f, 1.00f, 1.08f, 0.70f ),
		new( -1.40f, 0.74f, 0.95f, 1.00f ),
		new( -1.62f, 0.68f, 0.96f, 1.00f ),
		new( -1.79f, 0.48f, 0.97f, 1.00f ),
		new( -1.81f, 0.09f, 0.97f, 1.00f ),
		new( -2.40f, 0.12f, 0.99f, 0.99f ),
		new( -2.52f, 0.22f, 0.97f, 0.95f ),
	};

	readonly GameObject[] _wheels = new GameObject[4];

	/// <summary>Cockpit interior (dash, pillars, roof, doors). Built hidden; the camera shows it for the player in cockpit view.</summary>
	public GameObject Cockpit { get; private set; }
	GameObject _steeringWheel;

	/// <summary>Driver's eye, in body space (metres, z up from the road): left seat, as in a stock car.</summary>
	public static readonly Vector3 EyePosition = new( -0.35f, 0.38f, 1.08f );
	const float SteeringRatio = 15f; // wheel degrees per degree at the tyres

	protected override void OnEnabled()
	{
		Car ??= GetComponentInParent<OvalCar>();
		Rebuild();
	}

	protected override void OnValidate() => Rebuild();

	protected override void OnDisabled()
	{
		foreach ( var w in _wheels ) w?.Destroy();
		Cockpit?.Destroy();
		_glass?.Destroy();
	}

	/// <summary>
	/// Cockpit view on/off for this car: interior shown, exterior shell switched off entirely. Not drawn as a
	/// shadow-caster either: the shell is closed (solid glass), so its shadow put the whole interior in the dark.
	/// (RenderType.Off only stops shadow casting; the renderer has to be disabled to hide the shell.)
	/// Wheels stay as shadows only; they don't block light into the cabin.
	/// </summary>
	public void SetCockpitView( bool on )
	{
		if ( Cockpit is not null ) Cockpit.Enabled = on;
		if ( _glass is not null ) _glass.Enabled = !on;
		if ( GetComponent<ModelRenderer>() is { } body )
		{
			if ( _glass is not null )
			{
				// OBJ car: keep the painted shell (hood, pillars, roof seen from inside) but let sunlight through it.
				body.Enabled = true;
				body.RenderType = on ? ModelRenderer.ShadowRenderType.Off : ModelRenderer.ShadowRenderType.On;
			}
			else body.Enabled = !on; // procedural car: its shell has solid glass, so hide it entirely
		}
		var wheelType = on ? ModelRenderer.ShadowRenderType.ShadowsOnly : ModelRenderer.ShadowRenderType.On;
		foreach ( var w in _wheels )
			if ( w?.GetComponent<ModelRenderer>() is { } r ) r.RenderType = wheelType;
	}

	/// <summary>Cockpit from interior.obj, with the steering wheel as its own object so it can turn.</summary>
	void BuildInterior( ObjMesh interior, ObjMesh steering )
	{
		Cockpit?.Destroy();
		Cockpit = new GameObject( GameObject, false, "Cockpit" ) { Flags = GameObjectFlags.NotSaved | GameObjectFlags.Hidden };
		Cockpit.AddComponent<ModelRenderer>().Model = ModelFromObj( interior );

		_steeringWheel = null;
		if ( steering is null ) return;
		_steeringWheel = new GameObject( Cockpit, true, "Steering Wheel" ) { Flags = GameObjectFlags.NotSaved | GameObjectFlags.Hidden };
		_steeringWheel.LocalPosition = SteeringCentre * M;
		_steeringWheel.AddComponent<ModelRenderer>().Model = ModelFromObj( steering );
	}

	void BuildCockpit()
	{
		Cockpit?.Destroy();
		// Stock-car interiors are bare painted sheet metal with a light grey cage and a flat black dash.
		var dark = new MeshParts( MeshParts.Tinted( "materials/dev/dev_nonmetal_rough90.vmat", new Color( 0.10f, 0.10f, 0.11f ) ) );
		var panel = new MeshParts( MeshParts.Tinted( "materials/dev/dev_nonmetal_rough60.vmat", new Color( 0.62f, 0.63f, 0.65f ) ) );
		var cage = new MeshParts( MeshParts.Tinted( "materials/dev/dev_metal_rough40.vmat", new Color( 0.82f, 0.83f, 0.86f ) ) );
		var gaugeFace = new MeshParts( MeshParts.Tinted( "materials/dev/dev_nonmetal_rough50.vmat", new Color( 0.92f, 0.92f, 0.90f ) ) );
		var needle = new MeshParts( MeshParts.Tinted( "materials/dev/dev_nonmetal_rough50.vmat", new Color( 0.85f, 0.1f, 0.05f ) ) );
		// No live reflection yet, so a pale sky-grey reads better than a chrome material reflecting a dark cubemap.
		var mirror = new MeshParts( MeshParts.Tinted( "materials/dev/dev_nonmetal_rough20.vmat", new Color( 0.62f, 0.68f, 0.76f ) ) );
		var net = new MeshParts( MeshParts.Tinted( "materials/dev/dev_nonmetal_rough90.vmat", new Color( 0.04f, 0.04f, 0.04f ) ) );

		// Windscreen frame: the cabin stations where the glass starts (cowl) and the roof begins.
		Vector3 cowlL = new( 0.85f, 0.94f, 0.86f ), cowlR = new( 0.85f, -0.94f, 0.86f );
		Vector3 roofFL = new( 0.20f, 0.66f, 1.27f ), roofFR = new( 0.20f, -0.66f, 1.27f );
		Vector3 roofRL = new( -0.65f, 0.66f, 1.27f ), roofRR = new( -0.65f, -0.66f, 1.27f );

		// Dashboard: a slab under the windscreen, sloping down toward the driver.
		dark.Quad( new( 0.85f, 0.92f, 0.86f ), new( 0.85f, -0.92f, 0.86f ), new( 0.40f, -0.90f, 0.80f ), new( 0.40f, 0.90f, 0.80f ) );
		dark.Quad( new( 0.40f, 0.90f, 0.80f ), new( 0.40f, -0.90f, 0.80f ), new( 0.40f, -0.90f, 0.55f ), new( 0.40f, 0.90f, 0.55f ) );

		// A-pillars along the edges of the windscreen.
		foreach ( var side in new[] { 1f, -1f } )
		{
			var bottom = side > 0 ? cowlL : cowlR;
			var top = side > 0 ? roofFL : roofFR;
			var inward = new Vector3( 0, -side * 0.05f, 0 );
			panel.Quad( bottom, top, top + inward, bottom + inward );

			// Door panel below the side window, and the window sill.
			panel.Quad( new( 0.85f, side * 0.96f, 0.86f ), new( -0.65f, side * 0.96f, 0.92f ), new( -0.65f, side * 0.96f, 0.35f ), new( 0.85f, side * 0.96f, 0.35f ) );

			// Roll-cage door bars (stock cars have them on the driver's side).
			if ( side > 0 )
				foreach ( var z in new[] { 0.55f, 0.72f } )
					cage.Quad( new( 0.55f, 0.86f, z ), new( -0.55f, 0.86f, z ), new( -0.55f, 0.86f, z + 0.04f ), new( 0.55f, 0.86f, z + 0.04f ) );
		}

		// Roof lining and the bar across the top of the windscreen.
		panel.Quad( roofFL, roofFR, roofRR, roofRL );
		cage.Quad( roofFL + new Vector3( 0, 0, -0.02f ), roofFR + new Vector3( 0, 0, -0.02f ), roofFR + new Vector3( -0.06f, 0, -0.06f ), roofFL + new Vector3( -0.06f, 0, -0.06f ) );

		// Gauge panel in front of the driver: a black plate with four dials (oil, water, fuel pressure, volts) and the tach.
		var eyeY = EyePosition.y;
		dark.Quad( new( 0.39f, eyeY + 0.30f, 0.90f ), new( 0.39f, eyeY - 0.30f, 0.90f ), new( 0.39f, eyeY - 0.30f, 0.72f ), new( 0.39f, eyeY + 0.30f, 0.72f ) );
		void Dial( float y, float z, float r, float needleAngle )
		{
			const int n = 16;
			var c = new Vector3( 0.385f, y, z ); // just proud of the panel face (x = 0.39), toward the driver
			for ( var k = 0; k < n; k++ )
			{
				float a0 = k * MathF.Tau / n, a1 = (k + 1) * MathF.Tau / n;
				gaugeFace.Tri( c, c + new Vector3( 0, MathF.Cos( a0 ) * r, MathF.Sin( a0 ) * r ), c + new Vector3( 0, MathF.Cos( a1 ) * r, MathF.Sin( a1 ) * r ) );
			}
			var tip = c + new Vector3( -0.002f, MathF.Cos( needleAngle ) * r * 0.85f, MathF.Sin( needleAngle ) * r * 0.85f );
			var side = new Vector3( -0.002f, -MathF.Sin( needleAngle ), MathF.Cos( needleAngle ) ) * 0.004f;
			needle.Quad( c + side + new Vector3( -0.002f, 0, 0 ), tip + side, tip - side, c - side + new Vector3( -0.002f, 0, 0 ) );
		}
		Dial( eyeY, 0.82f, 0.065f, 2.2f );                   // tachometer, centre
		foreach ( var (dy, dz) in new[] { (0.18f, 0.855f), (0.18f, 0.77f), (-0.18f, 0.855f), (-0.18f, 0.77f) } )
			Dial( eyeY + dy, dz, 0.035f, 1.4f );

		// Rear-view mirror at the top centre of the windscreen.
		dark.Quad( new( 0.26f, 0.16f, 1.22f ), new( 0.26f, -0.16f, 1.22f ), new( 0.26f, -0.16f, 1.15f ), new( 0.26f, 0.16f, 1.15f ) );
		mirror.Quad( new( 0.255f, 0.15f, 1.215f ), new( 0.255f, -0.15f, 1.215f ), new( 0.255f, -0.15f, 1.155f ), new( 0.255f, 0.15f, 1.155f ) );

		// Window net across the driver's (left) window opening: a grid of black straps.
		const float netY = 0.93f;
		for ( var x = 0.55f; x >= -0.45f; x -= 0.2f )
			net.Quad( new( x, netY, 0.90f ), new( x - 0.02f, netY, 0.90f ), new( x - 0.02f, netY, 1.20f ), new( x, netY, 1.20f ) );
		for ( var z = 0.92f; z <= 1.2f; z += 0.09f )
			net.Quad( new( 0.55f, netY, z ), new( -0.45f, netY, z ), new( -0.45f, netY, z + 0.02f ), new( 0.55f, netY, z + 0.02f ) );

		Cockpit = new GameObject( GameObject, false, "Cockpit" ) { Flags = GameObjectFlags.NotSaved | GameObjectFlags.Hidden };
		Cockpit.AddComponent<ModelRenderer>().Model = MeshParts.Build( new[] { dark, panel, cage, gaugeFace, needle, mirror, net } );

		// Steering wheel: a ring of short segments plus two spokes, on a column angled up toward the driver.
		var rim = new MeshParts( MeshParts.Tinted( "materials/dev/dev_nonmetal_rough70.vmat", new Color( 0.12f, 0.12f, 0.13f ) ) );
		const int segments = 24;
		const float radius = 0.18f, thick = 0.025f;
		for ( var k = 0; k < segments; k++ )
		{
			float a0 = k * MathF.Tau / segments, a1 = (k + 1) * MathF.Tau / segments;
			Vector3 P( float a, float r ) => new( 0, MathF.Cos( a ) * r, MathF.Sin( a ) * r );
			rim.Quad( P( a0, radius - thick ), P( a1, radius - thick ), P( a1, radius + thick ), P( a0, radius + thick ) );
		}
		rim.Quad( new( 0, -radius, -0.015f ), new( 0, radius, -0.015f ), new( 0, radius, 0.015f ), new( 0, -radius, 0.015f ) );
		rim.Quad( new( 0, -0.015f, 0 ), new( 0, 0.015f, 0 ), new( 0, 0.015f, -radius ), new( 0, -0.015f, -radius ) );

		_steeringWheel = new GameObject( Cockpit, true, "Steering Wheel" ) { Flags = GameObjectFlags.NotSaved | GameObjectFlags.Hidden };
		_steeringWheel.LocalPosition = new Vector3( 0.12f, EyePosition.y, 0.86f ) * M;
		_steeringWheel.AddComponent<ModelRenderer>().Model = MeshParts.Build( new[] { rim } );
	}

	/// <summary>The ring of points around a station, starting bottom-left and going over the top.</summary>
	static Vector3[] Ring( Station s )
	{
		float hw = s.HalfWidth, roof = s.Cabin ? s.Roof : s.Belt + 0.03f, rhw = s.Cabin ? s.RoofHalfWidth : hw * 0.7f;
		Vector3 P( float y, float z ) => new( s.X, y, z );
		return new[]
		{
			P( -hw * 0.95f, s.Bottom ), P( -hw, MathF.Max( s.Bottom, s.Belt - 0.14f ) ), P( -hw * 0.94f, s.Belt ), P( -rhw, roof ),
			P( rhw, roof ), P( hw * 0.94f, s.Belt ), P( hw, MathF.Max( s.Bottom, s.Belt - 0.14f ) ), P( hw * 0.95f, s.Bottom ),
		};
	}

	/// <summary>
	/// Car body mesh (OBJ, car space in metres) with material groups paint / glass / trim / light_front / light_rear.
	/// Generated by Tools/blender/build_stockcar.py; point it at your own file to use a different car.
	/// Empty or missing falls back to the built-in procedural body.
	/// </summary>
	[Property, Group( "Model" )] public string BodyMesh { get; set; } = "models/stockcar/body.obj";

	/// <summary>Wheel mesh (OBJ, axle along Y, outer face toward +Y) with groups tire / rim / lug.</summary>
	[Property, Group( "Model" )] public string WheelMesh { get; set; } = "models/stockcar/wheel.obj";

	/// <summary>Material for each OBJ material group; paint takes the car's colour.</summary>
	Material GroupMaterial( string group ) => group switch
	{
		"paint" => MeshParts.Tinted( "materials/openoval/car_paint.vmat", PaintColor ),
		"glass" => MeshParts.Tinted( "materials/openoval/car_glass.vmat", new Color( 0.025f, 0.03f, 0.035f ) ),
		"light_front" => MeshParts.Tinted( "materials/openoval/car_paint.vmat", new Color( 0.92f, 0.9f, 0.78f ) ),
		"light_rear" => MeshParts.Tinted( "materials/openoval/car_paint.vmat", new Color( 0.75f, 0.06f, 0.05f ) ),
		"tire" => MeshParts.Tinted( "materials/openoval/car_rubber.vmat", new Color( 0.035f, 0.035f, 0.035f ) ),
		"rim" => MeshParts.Tinted( "materials/openoval/car_rim.vmat", new Color( 0.12f, 0.12f, 0.13f ) ),
		"lug" => MeshParts.Tinted( "materials/openoval/car_chrome.vmat", new Color( 0.85f, 0.85f, 0.87f ) ),

		// Interior (interior.obj / steering.obj).
		"tin" => MeshParts.Tinted( "materials/openoval/car_trim.vmat", new Color( 0.52f, 0.53f, 0.55f ) ),    // grey-painted sheet metal
		"cage" => MeshParts.Tinted( "materials/openoval/car_rim.vmat", new Color( 0.78f, 0.79f, 0.82f ) ),    // painted tube
		"seat" => MeshParts.Tinted( "materials/openoval/car_rubber.vmat", new Color( 0.05f, 0.05f, 0.055f ) ),
		"dash" => MeshParts.Tinted( "materials/openoval/car_trim.vmat", new Color( 0.13f, 0.13f, 0.14f ) ),
		"panel" => MeshParts.Tinted( "materials/openoval/car_rim.vmat", new Color( 0.6f, 0.61f, 0.64f ) ),    // aluminium plate
		"gauge" => MeshParts.Tinted( "materials/openoval/car_paint.vmat", new Color( 0.92f, 0.92f, 0.9f ) ),
		"bezel" or "net" => MeshParts.Tinted( "materials/openoval/car_trim.vmat", new Color( 0.03f, 0.03f, 0.03f ) ),
		"switch" => MeshParts.Tinted( "materials/openoval/car_chrome.vmat", new Color( 0.75f, 0.75f, 0.77f ) ),
		"mirror" => MeshParts.Tinted( "materials/openoval/car_glass.vmat", new Color( 0.55f, 0.62f, 0.72f ) ),
		"steering" => MeshParts.Tinted( "materials/openoval/car_rubber.vmat", new Color( 0.06f, 0.06f, 0.065f ) ),

		_ => MeshParts.Tinted( "materials/openoval/car_trim.vmat", TrimColor ), // trim and anything unknown
	};

	[Property, Group( "Model" )] public string InteriorMesh { get; set; } = "models/stockcar/interior.obj";
	[Property, Group( "Model" )] public string SteeringMesh { get; set; } = "models/stockcar/steering.obj";

	/// <summary>Steering wheel centre in body space (metres) and how far it leans back; match build_stockcar.py.</summary>
	static readonly Vector3 SteeringCentre = new( 0.06f, 0.38f, 0.76f );
	const float SteeringTilt = 22f;

	GameObject _glass;

	/// <summary>Build a model from an OBJ, one mesh per material group (optionally only some groups).</summary>
	Model ModelFromObj( ObjMesh obj, bool mirrorY = false, Func<string, bool> include = null )
	{
		var parts = new List<MeshParts>();
		foreach ( var (group, corners) in obj.Groups )
		{
			if ( corners.Count == 0 || (include is not null && !include( group )) ) continue;
			var part = new MeshParts( GroupMaterial( group ) );
			for ( var i = 0; i + 2 < corners.Count; i += 3 )
				part.SmoothTri( corners[i], corners[i + 1], corners[i + 2], mirrorY );
			parts.Add( part );
		}
		return MeshParts.Build( parts );
	}

	/// <summary>Regenerate body and wheels, e.g. after changing PaintColor from code.</summary>
	public void Rebuild()
	{
		if ( ObjMesh.Load( BodyMesh ) is { } bodyObj )
		{
			// Glass is its own object so cockpit view can drop just the glass and keep the painted shell.
			GetOrAddComponent<ModelRenderer>().Model = ModelFromObj( bodyObj, include: g => g != "glass" );
			_glass?.Destroy();
			_glass = new GameObject( GameObject, true, "Glass" ) { Flags = GameObjectFlags.NotSaved | GameObjectFlags.Hidden };
			_glass.AddComponent<ModelRenderer>().Model = ModelFromObj( bodyObj, include: g => g == "glass" );
			BuildWheels();
			if ( ObjMesh.Load( InteriorMesh ) is { } interiorObj ) BuildInterior( interiorObj, ObjMesh.Load( SteeringMesh ) );
			else BuildCockpit();
			return;
		}

		var paint = new MeshParts( MeshParts.Tinted( "materials/dev/dev_nonmetal_rough20.vmat", PaintColor ) );
		var glass = new MeshParts( MeshParts.Tinted( "materials/dev/dev_nonmetal_rough00.vmat", new Color( 0.03f, 0.04f, 0.05f ) ) );
		var trim = new MeshParts( MeshParts.Tinted( "materials/dev/dev_nonmetal_rough60.vmat", TrimColor ) );

		for ( var i = 0; i < Stations.Length - 1; i++ )
		{
			Station a = Stations[i], b = Stations[i + 1];
			var ra = Ring( a );
			var rb = Ring( b );
			var anyCabin = a.Cabin || b.Cabin;
			var sloped = MathF.Abs( ra[3].z - rb[3].z ) > 0.005f;

			for ( var e = 0; e < ra.Length; e++ )
			{
				var n = (e + 1) % ra.Length;
				// Edges 2-3 and 4-5 are the side windows; 3-4 is the roof, glass where it slopes (wind/rear screen).
				var target = e == 7 ? trim
					: (e == 2 || e == 4) && anyCabin ? glass
					: e == 3 && anyCabin && sloped ? glass
					: paint;
				target.Quad( ra[e], ra[n], rb[n], rb[e] );
			}
		}

		// Nose and tail caps, fanned from the centre.
		foreach ( var end in new[] { Stations[0], Stations[^1] } )
		{
			var ring = Ring( end );
			var centre = new Vector3( end.X, 0, (end.Bottom + end.Belt) / 2f );
			for ( var e = 0; e < ring.Length; e++ ) paint.Tri( centre, ring[e], ring[(e + 1) % ring.Length] );
		}

		// Rear spoiler: a tall clear-ish blade across the deck lid.
		trim.Quad( new( -2.40f, -0.92f, 0.99f ), new( -2.40f, 0.92f, 0.99f ), new( -2.52f, 0.92f, 1.17f ), new( -2.52f, -0.92f, 1.17f ) );

		GetOrAddComponent<ModelRenderer>().Model = MeshParts.Build( new[] { paint, glass, trim } );
		BuildWheels();
		BuildCockpit();
	}

	void BuildWheels()
	{
		foreach ( var w in _wheels ) w?.Destroy();

		if ( ObjMesh.Load( WheelMesh ) is { } wheelObj )
		{
			// The OBJ's rim faces +Y (left); mirror it for the right-hand wheels so both dish outward.
			var left = ModelFromObj( wheelObj );
			var right = ModelFromObj( wheelObj, mirrorY: true );
			for ( var i = 0; i < 4; i++ )
			{
				var go = new GameObject( GameObject, true, $"Wheel{i}" ) { Flags = GameObjectFlags.NotSaved | GameObjectFlags.Hidden };
				go.AddComponent<ModelRenderer>().Model = i % 2 == 0 ? left : right; // FL, FR, RL, RR
				_wheels[i] = go;
			}
			PlaceWheels();
			return;
		}

		var radius = Car?.Setup?.WheelRadius ?? 0.34f;
		var tire = new MeshParts( MeshParts.Tinted( "materials/dev/dev_nonmetal_rough90.vmat", new Color( 0.04f, 0.04f, 0.04f ) ) );
		var rimLight = new MeshParts( MeshParts.Tinted( "materials/dev/dev_metal_rough30.vmat", new Color( 0.75f, 0.75f, 0.78f ) ) );
		var rimDark = new MeshParts( MeshParts.Tinted( "materials/dev/dev_metal_rough30.vmat", new Color( 0.15f, 0.15f, 0.16f ) ) );

		// Cylinder along Y. Wheel faces are split into alternating light/dark spokes so the roll is visible.
		const int segments = 20;
		float half = TireWidth / 2f, rim = radius * 0.62f;
		Vector3 At( float angle, float r, float y ) => new( MathF.Cos( angle ) * r, y, MathF.Sin( angle ) * r );
		for ( var k = 0; k < segments; k++ )
		{
			float a0 = k * MathF.Tau / segments, a1 = (k + 1) * MathF.Tau / segments;
			tire.Quad( At( a0, radius, -half ), At( a1, radius, -half ), At( a1, radius, half ), At( a0, radius, half ) );
			foreach ( var y in new[] { -half, half } )
			{
				tire.Quad( At( a0, rim, y ), At( a1, rim, y ), At( a1, radius, y ), At( a0, radius, y ) ); // sidewall
				(k % 4 < 2 ? rimLight : rimDark).Tri( new Vector3( 0, y, 0 ), At( a0, rim, y ), At( a1, rim, y ) );
			}
		}
		var wheelModel = MeshParts.Build( new[] { tire, rimLight, rimDark } );

		for ( var i = 0; i < 4; i++ )
		{
			// Rebuilt every time the body is; never saved into the scene.
			var go = new GameObject( GameObject, true, $"Wheel{i}" ) { Flags = GameObjectFlags.NotSaved | GameObjectFlags.Hidden };
			go.AddComponent<ModelRenderer>().Model = wheelModel;
			_wheels[i] = go;
		}
		PlaceWheels();
	}

	protected override void OnUpdate()
	{
		PlaceWheels();
		if ( _steeringWheel is not null && Car is not null && Cockpit is { Enabled: true } )
			// Column tipped back toward the driver; the wheel turns about it (≈15:1, so 18° at the tyres is 270° of wheel).
			_steeringWheel.LocalRotation = Rotation.FromPitch( -SteeringTilt ) * Rotation.FromRoll( -Car.SteerAngle * SteeringRatio );
	}

	void PlaceWheels()
	{
		if ( Car is null ) return;
		var anchors = new[] { Car.FrontLeft, Car.FrontRight, Car.RearLeft, Car.RearRight };

		for ( var i = 0; i < 4; i++ )
		{
			if ( _wheels[i] is null || anchors[i] is null ) continue;

			// Wheel centre: the anchor, dropped by however far the suspension currently hangs.
			var centre = anchors[i].WorldPosition - Car.WorldRotation.Up * Car.WheelDrop[i];
			var steer = i < 2 ? Car.SteerAngle : 0f;
			_wheels[i].WorldPosition = centre;
			_wheels[i].WorldRotation = Car.WorldRotation * Rotation.FromYaw( steer ) * Rotation.FromPitch( Car.WheelSpin[i].RadianToDegree() );
		}
	}
}
