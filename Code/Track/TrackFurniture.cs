namespace OpenOval;

/// <summary>
/// Everything around the racing surface that makes it look like a real oval: SAFER barrier, catch fence,
/// front-stretch grandstand, pit road with pit wall and stalls, light towers, flag stand and scoring pylon.
/// Generated from the <see cref="OvalTrack"/> on the same object, so it follows any track shape.
/// Positions are track-local metres; "across" is measured from the bottom of the racing surface like the track.
/// </summary>
public sealed class TrackFurniture : Component, Component.ExecuteInEditor
{
	[Property] public bool Safer { get; set; } = true;
	[Property] public bool CatchFence { get; set; } = true;
	[Property] public bool Grandstand { get; set; } = true;
	[Property] public bool PitRoad { get; set; } = true;
	[Property] public bool LightTowers { get; set; } = true;
	[Property] public bool FlagStand { get; set; } = true;
	[Property] public bool ScoringPylon { get; set; } = true;

	[Property, Group( "Sizes" )] public float FenceHeight { get; set; } = 6.5f;       // above the wall top, m
	[Property, Group( "Sizes" )] public float SaferDepth { get; set; } = 0.6f;        // how far the barrier stands off the wall
	[Property, Group( "Sizes" )] public int GrandstandRows { get; set; } = 36;
	[Property, Group( "Sizes" )] public float GrandstandLength { get; set; } = 230f;  // along the front stretch
	[Property, Group( "Sizes" )] public float PitRoadWidth { get; set; } = 13f;
	[Property, Group( "Sizes" )] public float PitStallLength { get; set; } = 9f;

	const float M = CarPhysics.InchesPerMeter;
	GameObject _root;

	protected override void OnEnabled() => Rebuild();
	protected override void OnValidate() => Rebuild();
	protected override void OnDisabled() => _root?.Destroy();

	OvalTrack Track => GetComponent<OvalTrack>();

	// --- Track-relative helpers (track-local metres) ------------------------------------------

	Vector3 Outward( float s ) { var (_, h) = Track.Centerline( s ); return new Vector3( h.y, -h.x, 0 ); }
	Vector3 Along( float s ) => Track.Centerline( s ).Heading;

	/// <summary>Flat ground point at lap distance s, <paramref name="offset"/> metres outside (+) / inside (−) the centreline.</summary>
	Vector3 Ground( float s, float offset, float z = 0f ) => Track.Centerline( s ).Pos + Outward( s ) * offset + Vector3.Up * z;

	Vector3 WallFoot( float s ) => Track.SurfacePoint( s, Track.TrackWidth );
	Vector3 WallTop( float s ) => WallFoot( s ) + Vector3.Up * Track.WallHeight;

	/// <summary>Horizontal distance from the centreline to the outside wall.</summary>
	float WallOffset( float s ) => Vector3.Dot( WallFoot( s ) - Track.Centerline( s ).Pos, Outward( s ) );

	// --- Geometry helpers ------------------------------------------------------------------------

	/// <summary>Quad with UVs projected from its own plane, so textures tile at real-world size.</summary>
	static void Quad( MeshParts p, Vector3 a, Vector3 b, Vector3 c, Vector3 d, float tile = 2f )
	{
		var n = Vector3.Cross( b - a, d - a ).Normal;
		var t1 = MathF.Abs( n.z ) > 0.9f ? Vector3.Forward : Vector3.Cross( Vector3.Up, n ).Normal;
		var t2 = Vector3.Cross( n, t1 );
		Vector2 Uv( Vector3 v ) => new( Vector3.Dot( v, t1 ) / tile, Vector3.Dot( v, t2 ) / tile );
		p.Quad( a, b, c, d, Uv( a ), Uv( b ), Uv( c ), Uv( d ), new Color32( 255, 255, 255 ) );
	}

	/// <summary>Oriented box: centre, three axes (unit) and half sizes along them.</summary>
	static void Box( MeshParts p, Vector3 c, Vector3 ax, Vector3 ay, Vector3 az, Vector3 h, float tile = 2f )
	{
		Vector3 P( int sx, int sy, int sz ) => c + ax * h.x * sx + ay * h.y * sy + az * h.z * sz;
		Quad( p, P( 1, -1, -1 ), P( 1, 1, -1 ), P( 1, 1, 1 ), P( 1, -1, 1 ), tile );
		Quad( p, P( -1, 1, -1 ), P( -1, -1, -1 ), P( -1, -1, 1 ), P( -1, 1, 1 ), tile );
		Quad( p, P( -1, 1, -1 ), P( 1, 1, -1 ), P( 1, 1, 1 ), P( -1, 1, 1 ), tile );
		Quad( p, P( -1, -1, -1 ), P( -1, -1, 1 ), P( 1, -1, 1 ), P( 1, -1, -1 ), tile );
		Quad( p, P( -1, -1, 1 ), P( -1, 1, 1 ), P( 1, 1, 1 ), P( 1, -1, 1 ), tile );
		Quad( p, P( -1, -1, -1 ), P( 1, -1, -1 ), P( 1, 1, -1 ), P( -1, 1, -1 ), tile );
	}

	/// <summary>Box between two points with a square section (posts, beams, tubes).</summary>
	static void Beam( MeshParts p, Vector3 a, Vector3 b, float half, Vector3? sideHint = null )
	{
		var ax = (b - a).Normal;
		var side = sideHint ?? (MathF.Abs( ax.z ) > 0.9f ? Vector3.Forward : Vector3.Up);
		var ay = Vector3.Cross( ax, side ).Normal;
		var az = Vector3.Cross( ax, ay ).Normal;
		Box( p, (a + b) / 2f, ax, ay, az, new Vector3( (b - a).Length / 2f, half, half ) );
	}

	// --- Build -----------------------------------------------------------------------------------

	public void Rebuild()
	{
		var track = Track;
		if ( track is null || track.Length <= 0 ) return;

		var concrete = new MeshParts( Material.Load( "materials/openoval/track_wall.vmat" ), true );
		var concreteNoCollide = new MeshParts( Material.Load( "materials/openoval/track_wall.vmat" ) );
		var saferFace = new MeshParts( MeshParts.Tinted( "materials/openoval/car_paint.vmat", new Color( 0.86f, 0.87f, 0.88f ) ), true );
		var seam = new MeshParts( MeshParts.Tinted( "materials/openoval/car_trim.vmat", new Color( 0.18f, 0.18f, 0.19f ) ) );
		var steel = new MeshParts( MeshParts.Tinted( "materials/openoval/car_rim.vmat", new Color( 0.55f, 0.56f, 0.58f ) ) );
		var fence = new MeshParts( Material.Load( "materials/openoval/track_fence.vmat" ), true );
		var pitAsphalt = new MeshParts( Material.Load( "materials/openoval/track_apron.vmat" ), true );
		var whitePaint = new MeshParts( MeshParts.Tinted( "materials/dev/primary_white.vmat", Color.White ) );
		var dark = new MeshParts( MeshParts.Tinted( "materials/openoval/car_trim.vmat", new Color( 0.04f, 0.04f, 0.045f ) ) );
		var accent = new MeshParts( MeshParts.Tinted( "materials/openoval/car_paint.vmat", new Color( 0.85f, 0.32f, 0.05f ) ) );
		var seatColours = new[] { new Color( 0.08f, 0.22f, 0.62f ), new Color( 0.08f, 0.22f, 0.62f ), new Color( 0.7f, 0.08f, 0.07f ), new Color( 0.08f, 0.22f, 0.62f ), new Color( 0.85f, 0.65f, 0.08f ) };
		var seats = seatColours.Select( c => new MeshParts( MeshParts.Tinted( "materials/openoval/car_paint.vmat", c ) ) ).ToArray();

		if ( Safer ) BuildSafer( saferFace, seam );
		if ( CatchFence ) BuildFence( fence, steel, seam );
		if ( Grandstand ) BuildGrandstand( concreteNoCollide, seats, steel, whitePaint );
		if ( PitRoad ) BuildPitRoad( pitAsphalt, concrete, whitePaint );
		if ( LightTowers ) BuildLightTowers( steel, dark );
		if ( FlagStand ) BuildFlagStand( steel, whitePaint, dark );
		if ( ScoringPylon ) BuildPylon( dark, whitePaint, accent );

		_root?.Destroy();
		_root = new GameObject( GameObject, true, "Furniture" ) { Flags = GameObjectFlags.NotSaved | GameObjectFlags.Hidden };
		var all = new[] { concrete, concreteNoCollide, saferFace, seam, steel, pitAsphalt, whitePaint, dark, accent }.Concat( seats );
		var model = MeshParts.Build( all, "concrete" );
		_root.AddComponent<ModelRenderer>().Model = model;
		_root.AddComponent<ModelCollider>().Model = model;

		// The chain-link mesh is its own object that casts no shadow: the shadow pass ignores its see-through
		// mask, so it would throw a solid 6 m shadow across the outside lanes.
		if ( fence.Verts.Count > 0 )
		{
			var fenceGo = new GameObject( _root, true, "Catch Fence" ) { Flags = GameObjectFlags.NotSaved | GameObjectFlags.Hidden };
			var fenceModel = MeshParts.Build( new[] { fence }, "metal" );
			var r = fenceGo.AddComponent<ModelRenderer>();
			r.Model = fenceModel;
			r.RenderType = ModelRenderer.ShadowRenderType.Off;
			fenceGo.AddComponent<ModelCollider>().Model = fenceModel;
		}
	}

	/// <summary>Steel-faced energy barrier in front of the outside wall: a white face with tube seams, capped to the wall.</summary>
	void BuildSafer( MeshParts face, MeshParts seam )
	{
		var t = Track;
		var rows = (int)MathF.Ceiling( t.Length / 2f );
		for ( var i = 0; i < rows; i++ )
		{
			float s0 = t.Length * i / rows, s1 = t.Length * (i + 1) / rows;
			Vector3 Bottom( float s ) => t.SurfacePoint( s, t.TrackWidth - SaferDepth / MathF.Cos( t.Banking( s ).DegreeToRadian() ) );
			Vector3 Top( float s ) => Bottom( s ).WithZ( WallTop( s ).z - 0.08f );
			Vector3 CapBack( float s ) => WallFoot( s ).WithZ( WallTop( s ).z - 0.08f );

			Quad( face, Bottom( s0 ), Top( s0 ), Top( s1 ), Bottom( s1 ) );
			Quad( face, Top( s0 ), CapBack( s0 ), CapBack( s1 ), Top( s1 ) );

			// Four horizontal steel tubes across the face.
			foreach ( var f in new[] { 0.22f, 0.44f, 0.66f, 0.88f } )
			{
				Vector3 At( float s, float dz ) => Vector3.Lerp( Bottom( s ), Top( s ), f ) - Outward( s ) * 0.03f + Vector3.Up * dz;
				Quad( seam, At( s0, -0.025f ), At( s0, 0.025f ), At( s1, 0.025f ), At( s1, -0.025f ) );
			}
		}
	}

	/// <summary>Catch fence on the wall: posts every 4 m leaning in at the top, chain-link mesh, three cables.</summary>
	void BuildFence( MeshParts mesh, MeshParts posts, MeshParts cables )
	{
		var t = Track;
		var overhang = 1.4f;
		var segments = (int)MathF.Ceiling( t.Length / 4f );
		for ( var i = 0; i < segments; i++ )
		{
			float s0 = t.Length * i / segments, s1 = t.Length * (i + 1) / segments;
			Vector3 Base( float s ) => WallTop( s );
			Vector3 Knee( float s ) => WallTop( s ) + Vector3.Up * (FenceHeight - 1.2f);
			Vector3 Tip( float s ) => Knee( s ) + Vector3.Up * 1.2f - Outward( s ) * overhang;

			// Mesh: UVs in real metres along the fence (u) and up it (v); one texture tile is 0.5 m.
			void Panel( Vector3 a0, Vector3 b0, Vector3 a1, Vector3 b1, float v0, float v1 )
				=> mesh.Quad( a0, b0, b1, a1, new( s0 / 0.5f, v0 / 0.5f ), new( s0 / 0.5f, v1 / 0.5f ), new( s1 / 0.5f, v1 / 0.5f ), new( s1 / 0.5f, v0 / 0.5f ), new Color32( 255, 255, 255 ) );
			Panel( Base( s0 ), Knee( s0 ), Base( s1 ), Knee( s1 ), 0, FenceHeight - 1.2f );
			Panel( Knee( s0 ), Tip( s0 ), Knee( s1 ), Tip( s1 ), FenceHeight - 1.2f, FenceHeight - 1.2f + 1.84f );

			// Post at the start of the segment.
			Beam( posts, Base( s0 ) + Outward( s0 ) * 0.08f, Knee( s0 ) + Outward( s0 ) * 0.08f, 0.07f, Along( s0 ) );
			Beam( posts, Knee( s0 ) + Outward( s0 ) * 0.08f, Tip( s0 ) + Outward( s0 ) * 0.08f, 0.06f, Along( s0 ) );

			// Cables.
			foreach ( var h in new[] { 1.4f, 3.0f, 4.6f } )
				Beam( cables, Base( s0 ) + Vector3.Up * h + Outward( s0 ) * 0.05f, Base( s1 ) + Vector3.Up * h + Outward( s1 ) * 0.05f, 0.015f );
		}
	}

	/// <summary>Front-stretch grandstand: a podium wall, stepped concrete terraces with seat rows in coloured sections, a roof.</summary>
	void BuildGrandstand( MeshParts concrete, MeshParts[] seats, MeshParts steel, MeshParts white )
	{
		var t = Track;
		var mid = t.StartLineS;
		var length = MathF.Min( GrandstandLength, t.StraightLength * 0.85f ); // never longer than the front stretch
		float sA = mid - length / 2f, sB = mid + length / 2f;
		const float walkway = 10f, podium = 3f, tread = 0.85f, rise = 0.42f, section = 24f, aisle = 1.6f;
		var front = WallOffset( mid ) + walkway;
		var depth = GrandstandRows * tread;
		var topZ = podium + GrandstandRows * rise;

		Vector3 G( float s, float back, float z ) => Ground( s, front + back, z );

		// Podium front wall and the terraces, built in 10 m slices along the straight.
		var slices = (int)MathF.Ceiling( length / 10f );
		for ( var k = 0; k < slices; k++ )
		{
			float s0 = sA + length * k / slices, s1 = sA + length * (k + 1) / slices;
			Quad( concrete, G( s0, 0, 0 ), G( s0, 0, podium ), G( s1, 0, podium ), G( s1, 0, 0 ) );
			for ( var r = 0; r < GrandstandRows; r++ )
			{
				float b0 = r * tread, b1 = (r + 1) * tread, z = podium + r * rise;
				Quad( concrete, G( s0, b0, z ), G( s0, b1, z ), G( s1, b1, z ), G( s1, b0, z ) );               // tread
				Quad( concrete, G( s0, b1, z ), G( s0, b1, z + rise ), G( s1, b1, z + rise ), G( s1, b1, z ) ); // riser
			}
			Quad( concrete, G( s0, depth, topZ ), G( s0, depth, 0 ), G( s1, depth, 0 ), G( s1, depth, topZ ) );    // back wall
		}

		// Seat rows: one long bench per row per section, with aisles between sections.
		for ( var start = sA; start < sB - 1f; start += section )
		{
			var end = MathF.Min( start + section - aisle, sB );
			var colour = seats[(int)((start - sA) / section) % seats.Length];
			for ( var r = 0; r < GrandstandRows; r++ )
			{
				float b = r * tread + 0.35f, z = podium + r * rise;
				var c = (G( start, b, z ) + G( end, b, z )) / 2f + Vector3.Up * 0.22f;
				var along = Along( mid );
				Box( colour, c, along, Outward( mid ), Vector3.Up, new Vector3( (end - start) / 2f, 0.22f, 0.22f ) );
			}
		}

		// End walls (simple trapezoids that close off the terrace profile).
		foreach ( var s in new[] { sA, sB } )
			Quad( concrete, G( s, 0, 0 ), G( s, 0, podium ), G( s, depth, topZ ), G( s, depth, 0 ) );

		// Roof over the upper rows on columns, with a white fascia.
		var roofFront = depth * 0.45f;
		var roofZ = topZ + 5.5f;
		Box( steel, (G( sA, roofFront, roofZ ) + G( sB, depth + 1.5f, roofZ )) / 2f, Along( mid ), Outward( mid ), Vector3.Up,
			new Vector3( length / 2f, (depth + 1.5f - roofFront) / 2f, 0.25f ) );
		Box( white, (G( sA, roofFront, roofZ - 0.6f ) + G( sB, roofFront, roofZ - 0.6f )) / 2f, Along( mid ), Outward( mid ), Vector3.Up,
			new Vector3( length / 2f, 0.1f, 0.6f ) );
		for ( var s = sA; s <= sB + 0.1f; s += section )
		{
			var row = (int)(roofFront / tread);
			Beam( steel, G( s, roofFront, podium + row * rise ), G( s, roofFront, roofZ ), 0.25f );
		}
	}

	/// <summary>Pit road inside the front stretch: tapered entry and exit, a pit wall, stall lines and the fast-lane line.</summary>
	void BuildPitRoad( MeshParts asphalt, MeshParts wall, MeshParts paint )
	{
		var t = Track;
		var apronEdge = t.TrackWidth / 2f + t.ApronWidth;          // from the centreline, inward
		const float wallThick = 0.4f, wallHeight = 1.0f, fastLane = 5f, taper = 70f, lift = 0.03f;
		var full = t.StraightLength / 2f - 10f;                    // full-width pit road either side of the line
		float sA = t.StartLineS - full - taper, sB = t.StartLineS + full + taper;

		// Inner edge of the pit road (furthest from the track) narrows to nothing at each end.
		float InnerOffset( float s )
		{
			var d = MathF.Abs( s - t.StartLineS );
			var f = d <= full ? 1f : Math.Clamp( 1f - (d - full) / taper, 0f, 1f );
			f = f * f * (3f - 2f * f);
			return apronEdge + wallThick + PitRoadWidth * f;
		}
		Vector3 P( float s, float inward, float z = lift ) => Ground( s, -inward, z );

		var step = 2f;
		for ( var s = sA; s < sB; s += step )
		{
			var s1 = MathF.Min( s + step, sB );
			Quad( asphalt, P( s, apronEdge ), P( s, InnerOffset( s ) ), P( s1, InnerOffset( s1 ) ), P( s1, apronEdge ), 4f );

			// Pit wall along the full-width section, between the apron and pit road.
			if ( MathF.Abs( s - t.StartLineS ) < full )
			{
				float a = apronEdge, b = apronEdge + wallThick, h = wallHeight + lift;
				Quad( wall, P( s, a ), P( s, a, h ), P( s1, a, h ), P( s1, a ) );
				Quad( wall, P( s, a, h ), P( s, b, h ), P( s1, b, h ), P( s1, a, h ) );
				Quad( wall, P( s, b, h ), P( s, b ), P( s1, b ), P( s1, b, h ) );

				// Line between the fast lane and the stalls.
				var line = apronEdge + wallThick + fastLane;
				Quad( paint, P( s, line, lift + 0.01f ), P( s, line + 0.15f, lift + 0.01f ), P( s1, line + 0.15f, lift + 0.01f ), P( s1, line, lift + 0.01f ) );
			}
		}

		// Stall dividers across the stall half of the full-width section.
		var stallFrom = apronEdge + wallThick + fastLane;
		var stallTo = apronEdge + wallThick + PitRoadWidth;
		for ( var s = t.StartLineS - full; s <= t.StartLineS + full; s += PitStallLength )
			Quad( paint, P( s, stallFrom, lift + 0.01f ), P( s, stallTo, lift + 0.01f ), P( s + 0.15f, stallTo, lift + 0.01f ), P( s + 0.15f, stallFrom, lift + 0.01f ) );
	}

	/// <summary>Light towers around the outside: poles with angled light banks facing the track.</summary>
	void BuildLightTowers( MeshParts steel, MeshParts heads )
	{
		var t = Track;
		var count = Math.Max( 4, (int)(t.Length / 110f) );
		for ( var i = 0; i < count; i++ )
		{
			var s = t.Length * (i + 0.5f) / count;
			var offset = WallOffset( s ) + 62f; // well back, behind the grandstand
			var foot = Ground( s, offset );
			var top = foot + Vector3.Up * 38f;
			Beam( steel, foot, top, 0.45f );
			Box( heads, top + Vector3.Up * 1.5f - Outward( s ) * 0.8f, Along( s ), Outward( s ), Vector3.Up, new Vector3( 3.5f, 0.5f, 1.6f ) );
		}
	}

	/// <summary>Flag stand over the start/finish line on the outside wall.</summary>
	void BuildFlagStand( MeshParts steel, MeshParts white, MeshParts dark )
	{
		var t = Track;
		var s = t.StartLineS;
		var platformZ = WallTop( s ).z + FenceHeight + 0.6f;
		var outward = Outward( s );
		var along = Along( s );
		var centre = WallTop( s ).WithZ( platformZ ) - outward * 0.6f;
		foreach ( var a in new[] { -1.4f, 1.4f } )
			Beam( steel, Ground( s, WallOffset( s ) + 1.2f ) + along * a, centre + outward * 1.2f + along * a, 0.15f );
		Box( dark, centre, along, outward, Vector3.Up, new Vector3( 1.8f, 1.8f, 0.15f ) );                                  // deck
		Box( white, centre + Vector3.Up * 0.55f - outward * 1.75f, along, outward, Vector3.Up, new Vector3( 1.8f, 0.05f, 0.5f ) ); // rail
		Box( white, centre + Vector3.Up * 2.6f, along, outward, Vector3.Up, new Vector3( 2.0f, 2.0f, 0.12f ) );             // roof
		foreach ( var (a, o) in new[] { (-1.7f, -1.7f), (1.7f, -1.7f), (-1.7f, 1.7f), (1.7f, 1.7f) } )
			Beam( steel, centre + along * a + outward * o, centre + along * a + outward * o + Vector3.Up * 2.5f, 0.05f );
	}

	/// <summary>Scoring pylon in the infield behind pit road: a tall black tower with position slots and a top sign.</summary>
	void BuildPylon( MeshParts dark, MeshParts white, MeshParts accent )
	{
		var t = Track;
		var s = t.StartLineS;
		var inward = t.TrackWidth / 2f + t.ApronWidth + PitRoadWidth + 25f;
		var foot = Ground( s, -inward );
		var outward = Outward( s );
		var along = Along( s );
		const float height = 28f;
		Box( dark, foot + Vector3.Up * height / 2f, along, outward, Vector3.Up, new Vector3( 1.6f, 1.2f, height / 2f ) );
		Box( accent, foot + Vector3.Up * (height + 1.5f), along, outward, Vector3.Up, new Vector3( 2.2f, 1.4f, 1.5f ) );
		// Position slots facing the main grandstand.
		for ( var k = 0; k < 10; k++ )
		{
			var z = height - 2.5f - k * 2.4f;
			Box( white, foot + Vector3.Up * z + outward * 1.22f, along, outward, Vector3.Up, new Vector3( 1.3f, 0.02f, 0.85f ) );
		}
	}
}
