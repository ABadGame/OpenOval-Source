namespace OpenOval;

/// <summary>
/// Minimal Wavefront OBJ reader for car parts: triangles with positions (metres), normals and UVs,
/// grouped by <c>usemtl</c> name. Parsed once per file and cached, so a 40-car field reads it once.
/// Expects the layout Tools/blender/build_stockcar.py writes (+X forward, +Y left, +Z up, CCW front faces),
/// which is also what a modder's own car OBJ should follow.
/// </summary>
public sealed class ObjMesh
{
	public readonly record struct Corner( Vector3 Position, Vector3 Normal, Vector2 Uv );

	/// <summary>Material group name → triangles (3 corners each).</summary>
	public IReadOnlyDictionary<string, List<Corner>> Groups => _groups;

	readonly Dictionary<string, List<Corner>> _groups = new();
	static readonly Dictionary<string, ObjMesh> Cache = new();

	/// <summary>Load (or reuse) the OBJ at a mounted path; null if it isn't there.</summary>
	public static ObjMesh Load( string path )
	{
		if ( string.IsNullOrEmpty( path ) ) return null;
		if ( Cache.TryGetValue( path, out var cached ) ) return cached;
		if ( !FileSystem.Mounted.FileExists( path ) ) return null;

		var mesh = Parse( FileSystem.Mounted.ReadAllText( path ) );
		Cache[path] = mesh;
		return mesh;
	}

	static ObjMesh Parse( string text )
	{
		var mesh = new ObjMesh();
		var positions = new List<Vector3>();
		var normals = new List<Vector3>();
		var uvs = new List<Vector2>();
		var current = mesh.Group( "default" );
		var inv = System.Globalization.CultureInfo.InvariantCulture;
		float F( string s ) => float.Parse( s, inv );

		foreach ( var raw in text.Split( '\n' ) )
		{
			var line = raw.Trim();
			if ( line.Length == 0 || line[0] == '#' ) continue;
			var p = line.Split( ' ', StringSplitOptions.RemoveEmptyEntries );
			switch ( p[0] )
			{
				case "v": positions.Add( new Vector3( F( p[1] ), F( p[2] ), F( p[3] ) ) ); break;
				case "vn": normals.Add( new Vector3( F( p[1] ), F( p[2] ), F( p[3] ) ) ); break;
				case "vt": uvs.Add( new Vector2( F( p[1] ), F( p[2] ) ) ); break;
				case "usemtl": current = mesh.Group( p[1] ); break;
				case "f":
					// Fan-triangulate polygons; indices are 1-based "v/vt/vn" (vt and vn optional).
					var corners = p.Skip( 1 ).Select( c => ParseCorner( c, positions, normals, uvs ) ).ToList();
					for ( var i = 1; i + 1 < corners.Count; i++ )
					{
						current.Add( corners[0] );
						current.Add( corners[i] );
						current.Add( corners[i + 1] );
					}
					break;
			}
		}
		return mesh;
	}

	static Corner ParseCorner( string spec, List<Vector3> positions, List<Vector3> normals, List<Vector2> uvs )
	{
		var idx = spec.Split( '/' );
		int Index( int i, int count ) => i < idx.Length && int.TryParse( idx[i], out var v ) ? (v < 0 ? count + v : v - 1) : -1;
		var pi = Index( 0, positions.Count );
		var ti = Index( 1, uvs.Count );
		var ni = Index( 2, normals.Count );
		return new Corner( positions[pi], ni >= 0 ? normals[ni] : Vector3.Zero, ti >= 0 ? uvs[ti] : Vector2.Zero );
	}

	List<Corner> Group( string name )
	{
		if ( !_groups.TryGetValue( name, out var list ) ) _groups[name] = list = new List<Corner>();
		return list;
	}
}
