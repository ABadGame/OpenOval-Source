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
	[Property] public Material TrackMaterial { get; set; }
	[Property] public Material ApronMaterial { get; set; }

	const float M = CarPhysics.InchesPerMeter;
	// Paved surfaces sit this far (m) above the infield ground so the flat apron doesn't z-fight with it.
	const float SurfaceLift = 0.02f;

	public float Length => 2f * StraightLength + 2f * MathF.PI * TurnRadius;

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

	sealed class MeshParts
	{
		public readonly List<Vertex> Verts = new();
		public readonly List<Vector3> Positions = new();
		public readonly List<int> Indices = new();
	}

	void Rebuild()
	{
		if ( StraightLength <= 0 || TrackWidth <= 0 || ApronWidth < 0 || TurnRadius <= TrackWidth / 2f + ApronWidth ) return;

		var track = new MeshParts();
		var apron = new MeshParts();

		var rows = (int)MathF.Ceiling( Length / 2f ); // a row every ~2 m
		var apronEdge = new Vector3[rows + 1];
		var inner = new Vector3[rows + 1];
		var outer = new Vector3[rows + 1];
		var lift = Vector3.Up * SurfaceLift;

		for ( var i = 0; i <= rows; i++ )
		{
			var s = Length * i / rows;
			var (p, h) = Centerline( s );
			var outward = new Vector3( h.y, -h.x, 0 ); // right of travel = outside of a left-turn oval
			var bank = Banking( s ).DegreeToRadian();

			// Flat apron runs in from the inner edge; the racing surface rises outward from it at the banking angle.
			var innerEdge = p - outward * (TrackWidth / 2f) + lift;
			apronEdge[i] = (innerEdge - outward * ApronWidth) * M;
			inner[i] = innerEdge * M;
			outer[i] = (innerEdge + outward * TrackWidth * MathF.Cos( bank ) + Vector3.Up * TrackWidth * MathF.Sin( bank )) * M;
		}

		var wallUp = Vector3.Up * WallHeight * M;
		for ( var i = 0; i < rows; i++ )
		{
			var v = Length * i / rows;
			var v2 = Length * (i + 1) / rows;
			Quad( track, inner[i], outer[i], outer[i + 1], inner[i + 1], v, v2, TrackWidth );
			Quad( track, outer[i], outer[i] + wallUp, outer[i + 1] + wallUp, outer[i + 1], v, v2, WallHeight );
			if ( ApronWidth > 0 ) Quad( apron, apronEdge[i], inner[i], inner[i + 1], apronEdge[i + 1], v, v2, ApronWidth );
		}

		var builder = Model.Builder;
		var collisionPositions = new List<Vector3>();
		var collisionIndices = new List<int>();
		var bounds = BBox.FromPoints( track.Positions.Concat( apron.Positions ) );

		foreach ( var (parts, material) in new[] {
			(track, TrackMaterial ?? Material.Load( "materials/dev/black_grid_8.vmat" )),
			(apron, ApronMaterial ?? Material.Load( "materials/dev/gray_grid_8.vmat" )) } )
		{
			if ( parts.Verts.Count == 0 ) continue;

			var mesh = new Mesh( material );
			mesh.CreateVertexBuffer( parts.Verts.Count, parts.Verts );
			mesh.CreateIndexBuffer( parts.Indices.Count, parts.Indices );
			mesh.Bounds = bounds;
			builder.AddMesh( mesh );

			var offset = collisionPositions.Count;
			collisionPositions.AddRange( parts.Positions );
			collisionIndices.AddRange( parts.Indices.Select( x => x + offset ) );
		}

		var model = builder
			.AddCollisionMesh( collisionPositions, collisionIndices )
			.WithSurface( "concrete" )
			.Create();

		GetOrAddComponent<ModelRenderer>().Model = model;
		GetOrAddComponent<ModelCollider>().Model = model;

		// Both windings, so the surface renders and collides from either side.
		static void Quad( MeshParts to, Vector3 a, Vector3 b, Vector3 c, Vector3 d, float v, float v2, float width )
		{
			var n = Vector3.Cross( b - a, d - a ).Normal;
			var tangent = (d - a).Normal;
			foreach ( var sign in new[] { 1f, -1f } )
			{
				var start = to.Verts.Count;
				Add( a, 0, v ); Add( b, 1, v ); Add( c, 1, v2 ); Add( d, 0, v2 );
				if ( sign > 0 ) to.Indices.AddRange( new[] { start, start + 1, start + 2, start, start + 2, start + 3 } );
				else to.Indices.AddRange( new[] { start, start + 2, start + 1, start, start + 3, start + 2 } );

				void Add( Vector3 pos, float u, float vv )
				{
					to.Verts.Add( new Vertex( pos, n * sign, tangent, new Vector4( u * width / 4f, vv / 4f, 0, 0 ) ) );
					to.Positions.Add( pos );
				}
			}
		}
	}
}
