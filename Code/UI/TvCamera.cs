namespace OpenOval;

/// <summary>
/// Broadcast-style camera for the menu backdrop: stands outside the wall at fixed spots around the track,
/// follows a car through, then cuts to the next spot, zooming to keep the car framed.
/// The same shot logic drives the in-race "TV" view (see <see cref="Shot"/>).
/// </summary>
public sealed class TvCamera : Component
{
	[Property] public GameObject Target { get; set; }
	[Property] public float SpotSpacing { get; set; } = 180f;  // m between camera positions
	[Property] public float Height { get; set; } = 13f;        // m above the top of the banking: on a stand above the catch fence
	[Property] public float CarSize { get; set; } = 9f;        // m of view kept around the car

	const float M = CarPhysics.InchesPerMeter;

	/// <summary>
	/// Where a trackside TV camera would stand for a car at <paramref name="target"/>, the rotation that frames it,
	/// and the field of view that keeps about <paramref name="carSize"/> metres around it in shot.
	/// </summary>
	public static (Vector3 Position, Rotation Rotation, float Fov) Shot( OvalTrack track, Vector3 target,
		float spacing = 180f, float height = 13f, float carSize = 9f )
	{
		// The spot just ahead of the car, so it drives toward and past the camera, then the next one cuts in.
		var (s, _) = track.Project( target );
		var spotS = (MathF.Floor( s / spacing ) + 1) * spacing;
		var spot = track.SurfacePoint( spotS, track.TrackWidth + 10f ) + Vector3.Up * height;
		var position = track.WorldTransform.PointToWorld( spot * M );

		var toCar = target + Vector3.Up * 20f - position;
		var fov = Math.Clamp( 2f * MathF.Atan( carSize / (toCar.Length / M) ).RadianToDegree(), 12f, 70f );
		return (position, Rotation.LookAt( toCar ), fov);
	}

	protected override void OnUpdate()
	{
		var track = Scene.GetAllComponents<OvalTrack>().FirstOrDefault();
		Target ??= Scene.GetAllComponents<AiDriver>().FirstOrDefault()?.GameObject;
		if ( track is null || Target is null ) return;

		var (position, rotation, fov) = Shot( track, Target.WorldPosition, SpotSpacing, Height, CarSize );
		WorldPosition = position;
		WorldRotation = Rotation.Slerp( WorldRotation, rotation, Time.Delta * 10f );
		if ( GetComponent<CameraComponent>() is { } cam ) cam.FieldOfView = fov;
	}
}
