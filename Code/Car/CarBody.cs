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

	protected override void OnEnabled()
	{
		Car ??= GetComponentInParent<OvalCar>();
		Rebuild();
	}

	protected override void OnValidate() => Rebuild();

	protected override void OnDisabled()
	{
		foreach ( var w in _wheels ) w?.Destroy();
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

	/// <summary>Regenerate body and wheels, e.g. after changing PaintColor from code.</summary>
	public void Rebuild()
	{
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
	}

	void BuildWheels()
	{
		foreach ( var w in _wheels ) w?.Destroy();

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

	protected override void OnUpdate() => PlaceWheels();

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
