namespace OpenOval;

/// <summary>
/// Builds a banked oval (two straights joined by two semicircles) with an outer wall,
/// as a render + collision mesh. Counter-clockwise, so cars turn left.
/// The front straight runs along -Y heading +X, centred on the origin. A flat apron lines the inside.
/// All properties are metres/degrees. Quick test track; real tracks should be Hammer maps.
/// </summary>
public sealed class OvalTrack : Component, Component.ExecuteInEditor
{
	[Property] public float StraightLength { get; set; } = 300f;
	[Property] public float TurnRadius { get; set; } = 160f; // centreline; 300 m straights + 160 m turns ≈ 1 mile
	[Property] public float TrackWidth { get; set; } = 18f;
	[Property] public float TurnBanking { get; set; } = 24f;
	[Property] public float StraightBanking { get; set; } = 5f;
	[Property] public float BankTransitionLength { get; set; } = 120f;
	[Property] public float WallHeight { get; set; } = 1.2f;
	[Property] public float ApronWidth { get; set; } = 8f; // flat paved strip inside the racing surface; 0 = none
	[Property] public float GroundMargin { get; set; } = 150f; // grass beyond the wall, m
	/// <summary>Where the darker rubbered groove lies across the racing surface, as fractions of its width up from the bottom.</summary>
	[Property, Range( 0, 1 )] public float GrooveFrom { get; set; } = 0.17f;
	[Property, Range( 0, 1 )] public float GrooveTo { get; set; } = 0.58f;
	[Property, Group( "Materials" )] public Material TrackMaterial { get; set; }
	[Property, Group( "Materials" )] public Material ApronMaterial { get; set; }
	[Property, Group( "Materials" )] public Material WallMaterial { get; set; }
	[Property, Group( "Materials" )] public Material GroundMaterial { get; set; }

	const float M = CarPhysics.InchesPerMeter;
	// Paved surfaces sit this far (m) above the infield ground so the flat apron doesn't z-fight with it.
	const float SurfaceLift = 0.02f;

	public float Length => 2f * StraightLength + 2f * MathF.PI * TurnRadius;

	/// <summary>In play, take on the track picked in the menu (<see cref="RaceSettings.Track"/>). Off for the menu backdrop.</summary>
	[Property] public bool UseRaceSettings { get; set; } = true;

	/// <summary>The definition this track was built from, if any (for names in the HUD and results).</summary>
	public TrackDefinition Definition { get; private set; }
	public string Title => Definition?.Title ?? "Test Oval";

	// Before anything else starts (the grid, pit road and furniture all read the shape), switch to the chosen track.
	protected override void OnAwake()
	{
		if ( Game.IsPlaying && UseRaceSettings && RaceSettings.Track is { } def ) Apply( def );
	}

	/// <summary>Take on a track definition's shape. Call <see cref="Rebuild"/> afterwards if already built.</summary>
	public void Apply( TrackDefinition def )
	{
		Definition = def;
		StraightLength = def.StraightLength;
		TurnRadius = def.TurnRadius;
		TrackWidth = def.TrackWidth;
		TurnBanking = def.TurnBanking;
		StraightBanking = def.StraightBanking;
		BankTransitionLength = def.BankTransitionLength;
		WallHeight = def.WallHeight;
		ApronWidth = def.ApronWidth;
		if ( GetComponent<TrackFurniture>() is { } furniture ) furniture.GrandstandRows = def.GrandstandRows;
	}

	protected override void OnEnabled() => Rebuild();
	protected override void OnValidate() => Rebuild();

	/// <summary>Centreline point (m, z=0) and travel heading at distance s along the lap.</summary>
	public (Vector3 Pos, Vector3 Heading) Centerline( float s )
	{
		float S = StraightLength, R = TurnRadius, half = S / 2f;
		s = ((s % Length) + Length) % Length;

		if ( s < S ) return (new Vector3( -half + s, -R, 0 ), Vector3.Forward);
		s -= S;
		if ( s < MathF.PI * R ) return Arc( new Vector3( half, 0, 0 ), -MathF.PI / 2f + s / R );
		s -= MathF.PI * R;
		if ( s < S ) return (new Vector3( half - s, R, 0 ), Vector3.Backward);
		s -= S;
		return Arc( new Vector3( -half, 0, 0 ), MathF.PI / 2f + s / R );

		(Vector3, Vector3) Arc( Vector3 c, float t )
			=> (c + new Vector3( MathF.Cos( t ), MathF.Sin( t ), 0 ) * R, new Vector3( -MathF.Sin( t ), MathF.Cos( t ), 0 ));
	}

	/// <summary>
	/// True when moving from <paramref name="from"/> to <paramref name="to"/> (world space) crosses the
	/// start/finish line forwards. The line is the middle of the front straight.
	/// </summary>
	public bool CrossedStartLine( Vector3 from, Vector3 to )
	{
		var a = WorldTransform.PointToLocal( from ) / M;
		var b = WorldTransform.PointToLocal( to ) / M;
		// The line spans the paved width (apron + racing surface) plus a couple of metres of slack.
		var offset = -b.y - TurnRadius;
		var onFrontStraight = offset < TrackWidth / 2f + 2f && offset > -(TrackWidth / 2f + ApronWidth + 2f);
		return onFrontStraight && a.x < 0 && b.x >= 0;
	}

	/// <summary>
	/// Inverse of <see cref="Centerline"/>: for a world position, the lap distance s (m) of the nearest
	/// centreline point, and how far outside (+) or inside (-) the centreline it is, measured flat.
	/// </summary>
	public (float S, float Offset) Project( Vector3 world )
	{
		float S = StraightLength, R = TurnRadius, half = S / 2f;
		var p = WorldTransform.PointToLocal( world ) / M;

		if ( MathF.Abs( p.x ) <= half )
			return p.y < 0 ? (p.x + half, -p.y - R) : (S + MathF.PI * R + (half - p.x), p.y - R);

		var center = new Vector2( p.x > 0 ? half : -half, 0 );
		var d = new Vector2( p.x, p.y ) - center;
		var angle = MathF.Atan2( d.y, d.x );
		var offset = d.Length - R;

		if ( p.x > 0 ) return (S + (angle + MathF.PI / 2f) * R, offset); // turns 1-2: angle -90°..90°
		var t = angle - MathF.PI / 2f;                                       // turns 3-4: angle 90°..270°
		if ( t < 0 ) t += 2f * MathF.PI;
		return (2f * S + MathF.PI * R + t * R, offset);
	}

	/// <summary>Centreline radius (m) at lap distance s: TurnRadius in the turns, infinity on the straights.</summary>
	public float CornerRadius( float s )
	{
		s = ((s % Length) + Length) % Length;
		float S = StraightLength, turn = MathF.PI * TurnRadius;
		var inTurn = (s >= S && s < S + turn) || s >= 2 * S + turn;
		return inTurn ? TurnRadius : float.PositiveInfinity;
	}

	/// <summary>Lap distance of the start/finish line (middle of the front straight).</summary>
	public float StartLineS => StraightLength / 2f;

	[ConCmd( "oo_tracktest" )]
	public static void TrackSelfTest()
	{
		var track = Game.ActiveScene?.GetAllComponents<OvalTrack>().FirstOrDefault();
		Sandbox.Diagnostics.Assert.NotNull( track, "No OvalTrack in the active scene" );

		// Round trip: centreline -> world -> Project must land back on the same s with ~0 offset, all the way round.
		for ( var s = 0.5f; s < track.Length; s += 7.3f )
		{
			var (pos, heading) = track.Centerline( s );
			var outward = new Vector3( heading.y, -heading.x, 0 );
			var (ps, off) = track.Project( track.WorldTransform.PointToWorld( (pos + outward * 3f) * M ) );
			Sandbox.Diagnostics.Assert.True( MathF.Abs( ps - s ) < 0.05f && MathF.Abs( off - 3f ) < 0.05f, $"Project mismatch at s={s}: got {ps}, {off}" );
		}
		Log.Info( $"oo_tracktest passed ({track.Length:0} m lap)" );
	}

	/// <summary>Banking in degrees at distance s, blended smoothly across each straight/turn joint.</summary>
	public float Banking( float s )
	{
		float S = StraightLength, turn = MathF.PI * TurnRadius;
		s = ((s % Length) + Length) % Length;

		// Joints between sections, and whether each section is a turn.
		float[] joints = { 0, S, S + turn, 2 * S + turn, Length };
		var section = s < S ? 0 : s < S + turn ? 1 : s < 2 * S + turn ? 2 : 3;
		var inTurn = section % 2 == 1;
		var toJoint = MathF.Min( s - joints[section], joints[section + 1] - s );

		// signed: +ve deep in a turn, -ve deep in a straight; 0 at the joint.
		var signed = inTurn ? toJoint : -toJoint;
		var t = Math.Clamp( signed / BankTransitionLength + 0.5f, 0f, 1f );
		t = t * t * (3f - 2f * t);
		return MathX.Lerp( StraightBanking, TurnBanking, t );
	}


	/// <summary>
	/// Point on the paved surface (track-local metres) at lap distance s, measured across from the
	/// inner edge of the racing surface: negative = onto the flat apron, 0..TrackWidth = up the banking.
	/// </summary>
	public Vector3 SurfacePoint( float s, float across )
	{
		var (p, h) = Centerline( s );
		var outward = new Vector3( h.y, -h.x, 0 ); // right of travel = outside of a left-turn oval
		var innerEdge = p - outward * (TrackWidth / 2f) + Vector3.Up * SurfaceLift;
		if ( across <= 0 ) return innerEdge + outward * across;

		var bank = Banking( s ).DegreeToRadian();
		return innerEdge + (outward * MathF.Cos( bank ) + Vector3.Up * MathF.Sin( bank )) * across;
	}

	void Rebuild()
	{
		if ( StraightLength <= 0 || TrackWidth <= 0 || ApronWidth < 0 || TurnRadius <= TrackWidth / 2f + ApronWidth ) return;

		const float tile = 4f;          // metres per texture repeat
		const float grassTile = 12f;    // grass repeats less often, so the tiling doesn't read as a grid from the car
		const float paint = 0.008f;      // paint sits just above the surface
		var white = new Color32( 255, 255, 255 );
		var yellow = new Color32( 255, 200, 20 );
		var black = new Color32( 20, 20, 20 );

		// Scanned CC0 materials (Assets/materials/openoval, see SOURCES.txt there).
		var track = new MeshParts( TrackMaterial ?? Material.Load( "materials/openoval/track_asphalt.vmat" ), true );
		var groove = new MeshParts( Material.Load( "materials/openoval/track_groove.vmat" ), true );
		var grooveEdge = new MeshParts( Material.Load( "materials/openoval/track_groove_edge.vmat" ), true );
		var apron = new MeshParts( ApronMaterial ?? Material.Load( "materials/openoval/track_apron.vmat" ), true );
		var wall = new MeshParts( WallMaterial ?? Material.Load( "materials/openoval/track_wall.vmat" ), true );
		var ground = new MeshParts( GroundMaterial ?? Material.Load( "materials/openoval/track_grass.vmat" ), true );
		// One mesh per paint colour: the stock vertex-colour material ignores vertex colours.
		var paints = new Dictionary<Color32, MeshParts>();
		MeshParts Paint( Color32 color )
		{
			if ( paints.TryGetValue( color, out var parts ) ) return parts;
			var tint = MeshParts.Tinted( "materials/dev/primary_white.vmat", new Color( color.r / 255f, color.g / 255f, color.b / 255f ) );
			return paints[color] = new MeshParts( tint );
		}

		var rows = (int)MathF.Ceiling( Length / 2f ); // a row every ~2 m
		var up = Vector3.Up;
		var lift = up * paint;

		for ( var i = 0; i < rows; i++ )
		{
			float s0 = Length * i / rows, s1 = Length * (i + 1) / rows;

			// Surface strip between two "across" positions, UV'd by real distance so textures tile evenly.
			void Strip( MeshParts to, float from, float toAcross, Color32 color, Vector3 offset = default )
				=> to.Quad(
					SurfacePoint( s0, from ) + offset, SurfacePoint( s0, toAcross ) + offset,
					SurfacePoint( s1, toAcross ) + offset, SurfacePoint( s1, from ) + offset,
					new( from / tile, s0 / tile ), new( toAcross / tile, s0 / tile ),
					new( toAcross / tile, s1 / tile ), new( from / tile, s1 / tile ), color );

			// Rubbered racing groove where the field runs (low to middle), feathered at both edges by a half-shade band.
			float g0 = GrooveFrom * TrackWidth, g1 = GrooveTo * TrackWidth, feather = 1.5f;
			Strip( track, 0, g0 - feather, white );
			Strip( grooveEdge, g0 - feather, g0, white );
			Strip( groove, g0, g1, white );
			Strip( grooveEdge, g1, g1 + feather, white );
			Strip( track, g1 + feather, TrackWidth, white );
			if ( ApronWidth > 0 )
			{
				Strip( apron, -ApronWidth, 0, white );
				Strip( Paint( white ), -ApronWidth, -ApronWidth + 0.25f, white, lift ); // apron's inner edge
			}
			Strip( Paint( yellow ), 0.1f, 0.45f, yellow, lift );                         // the yellow line at the bottom of the banking

			// Outer wall standing on the top edge of the banking.
			var w0 = SurfacePoint( s0, TrackWidth );
			var w1 = SurfacePoint( s1, TrackWidth );
			var h = up * WallHeight;
			wall.Quad( w0, w0 + h, w1 + h, w1, new( s0 / 2f, 0 ), new( s0 / 2f, WallHeight / 2f ), new( s1 / 2f, WallHeight / 2f ), new( s1 / 2f, 0 ), white );
		}

		// Checkered start/finish line across apron and racing surface.
		const float check = 0.6f;
		var across = (int)MathF.Round( (TrackWidth + ApronWidth) / check );
		var checkWidth = (TrackWidth + ApronWidth) / across;
		for ( var row = 0; row < 2; row++ )
			for ( var j = 0; j < across; j++ )
			{
				float sa = StartLineS - check + row * check, sb = sa + check;
				float xa = -ApronWidth + j * checkWidth, xb = xa + checkWidth;
				var color = (row + j) % 2 == 0 ? white : black;
				Paint( color ).Quad( SurfacePoint( sa, xa ) + lift * 2, SurfacePoint( sa, xb ) + lift * 2, SurfacePoint( sb, xb ) + lift * 2, SurfacePoint( sb, xa ) + lift * 2,
					default, default, default, default, color );
			}

		// Grass ground: infield and a margin around the outside, one big quad with tiled UVs.
		var halfX = StraightLength / 2f + TurnRadius + TrackWidth + GroundMargin;
		var halfY = TurnRadius + TrackWidth + GroundMargin;
		ground.Quad( new( -halfX, -halfY, 0 ), new( halfX, -halfY, 0 ), new( halfX, halfY, 0 ), new( -halfX, halfY, 0 ),
			new( -halfX / grassTile, -halfY / grassTile ), new( halfX / grassTile, -halfY / grassTile ), new( halfX / grassTile, halfY / grassTile ), new( -halfX / grassTile, halfY / grassTile ), white );

		var model = MeshParts.Build( new[] { track, groove, grooveEdge, apron, wall, ground }.Concat( paints.Values ), "concrete" );

		GetOrAddComponent<ModelRenderer>().Model = model;
		GetOrAddComponent<ModelCollider>().Model = model;
		GetComponent<TrackFurniture>()?.Rebuild(); // furniture follows the track shape
	}
}
