namespace OpenOval;

/// <summary>
/// One material's worth of procedural geometry. Takes positions in metres (converted to inches here),
/// emits every face with both windings so it renders and collides from either side.
/// </summary>
public sealed class MeshParts
{
	const float M = CarPhysics.InchesPerMeter;

	public readonly Material Material;
	public readonly bool Collides;
	public readonly List<Vertex> Verts = new();
	public readonly List<Vector3> Positions = new(); // inches, aligned with Verts
	public readonly List<int> Indices = new();

	public MeshParts( Material material, bool collides = false ) { Material = material; Collides = collides; }

	/// <summary>A copy of a stock material tinted to <paramref name="color"/>, for flat paint.</summary>
	public static Material Tinted( string baseMaterial, Color color )
	{
		var material = Material.Load( baseMaterial ).CreateCopy( $"openoval_{baseMaterial.GetHashCode():x}_{color.r:0.000}_{color.g:0.000}_{color.b:0.000}" );
		material.Set( "g_vColorTint", color );
		return material;
	}

	public void Quad( Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ta, Vector2 tb, Vector2 tc, Vector2 td, Color32 color )
		=> Face( new[] { a, b, c, d }, new[] { ta, tb, tc, td }, color, new[] { 0, 1, 2, 0, 2, 3 } );

	public void Quad( Vector3 a, Vector3 b, Vector3 c, Vector3 d )
		=> Quad( a, b, c, d, default, default, default, default, new Color32( 255, 255, 255 ) );

	/// <summary>
	/// One smooth-shaded, single-sided triangle (metres) with per-corner normals and UVs, e.g. from an OBJ.
	/// <paramref name="mirrorY"/> mirrors it left↔right (and fixes the winding so it still faces out).
	/// </summary>
	public void SmoothTri( ObjMesh.Corner a, ObjMesh.Corner b, ObjMesh.Corner c, bool mirrorY = false )
	{
		var corners = mirrorY ? new[] { Mirror( a ), Mirror( c ), Mirror( b ) } : new[] { a, b, c };
		var tangent = (corners[1].Position - corners[0].Position).Normal;

		// Both windings, each with matching normals, like Face(): whichever the engine treats as front, the
		// visible side is lit correctly. (Single-sided in one order showed the car's inside surfaces.)
		// shortcut: doubles the triangle count; go single-sided once the engine's winding is pinned down.
		foreach ( var (order, flip) in new[] { (new[] { 0, 1, 2 }, 1f), (new[] { 0, 2, 1 }, -1f) } )
			foreach ( var k in order )
			{
				var v = corners[k];
				Indices.Add( Verts.Count );
				Verts.Add( new Vertex( v.Position * M, v.Normal * flip, tangent, new Vector4( v.Uv.x, v.Uv.y, 0, 0 ) ) { Color = new Color32( 255, 255, 255 ) } );
				Positions.Add( v.Position * M );
			}

		static ObjMesh.Corner Mirror( ObjMesh.Corner v ) => new(
			v.Position.WithY( -v.Position.y ), v.Normal.WithY( -v.Normal.y ), v.Uv );
	}

	public void Tri( Vector3 a, Vector3 b, Vector3 c )
		=> Face( new[] { a, b, c }, new Vector2[3], new Color32( 255, 255, 255 ), new[] { 0, 1, 2 } );

	void Face( Vector3[] p, Vector2[] uv, Color32 color, int[] tris )
	{
		var n = Vector3.Cross( p[1] - p[0], p[^1] - p[0] ).Normal;
		var tangent = (p[^1] - p[0]).Normal;
		foreach ( var sign in new[] { 1, -1 } )
		{
			var start = Verts.Count;
			for ( var i = 0; i < p.Length; i++ )
			{
				Verts.Add( new Vertex( p[i] * M, n * sign, tangent, new Vector4( uv[i].x, uv[i].y, 0, 0 ) ) { Color = color } );
				Positions.Add( p[i] * M );
			}
			for ( var i = 0; i < tris.Length; i += 3 )
			{
				// Second pass flips each triangle so the back face exists too.
				Indices.Add( start + tris[i] );
				Indices.Add( start + (sign > 0 ? tris[i + 1] : tris[i + 2]) );
				Indices.Add( start + (sign > 0 ? tris[i + 2] : tris[i + 1]) );
			}
		}
	}

	/// <summary>Combine parts into one model; parts marked Collides also form its collision mesh.</summary>
	public static Model Build( IEnumerable<MeshParts> parts, string surface = null )
	{
		var builder = Model.Builder;
		var collisionPositions = new List<Vector3>();
		var collisionIndices = new List<int>();

		foreach ( var p in parts )
		{
			if ( p.Verts.Count == 0 ) continue;

			var mesh = new Mesh( p.Material );
			mesh.CreateVertexBuffer( p.Verts.Count, p.Verts );
			mesh.CreateIndexBuffer( p.Indices.Count, p.Indices );
			mesh.Bounds = BBox.FromPoints( p.Positions );
			builder.AddMesh( mesh );

			if ( !p.Collides ) continue;
			var offset = collisionPositions.Count;
			collisionPositions.AddRange( p.Positions );
			collisionIndices.AddRange( p.Indices.Select( x => x + offset ) );
		}

		if ( collisionPositions.Count > 0 ) builder.AddCollisionMesh( collisionPositions, collisionIndices );
		if ( surface is not null ) builder.WithSurface( surface );
		return builder.Create();
	}
}
