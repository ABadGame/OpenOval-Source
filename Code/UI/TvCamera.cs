namespace OpenOval;

/// <summary>
/// Broadcast-style camera for the menu backdrop: stands outside the wall at fixed spots around the track,
/// follows a car through, then cuts to the next spot, zooming to keep the car framed.
/// </summary>
public sealed class TvCamera : Component
{
	[Property] public GameObject Target { get; set; }
	[Property] public float SpotSpacing { get; set; } = 180f;  // m between camera positions
	[Property] public float Height { get; set; } = 7f;         // m above the top of the banking
	[Property] public float CarSize { get; set; } = 9f;        // m of view kept around the car

	const float M = CarPhysics.InchesPerMeter;

	protected override void OnUpdate()
	{
		var track = Scene.GetAllComponents<OvalTrack>().FirstOrDefault();
		Target ??= Scene.GetAllComponents<AiDriver>().FirstOrDefault()?.GameObject;
		if ( track is null || Target is null ) return;

		// The spot just ahead of the car, so it drives toward and past the camera.
		var (s, _) = track.Project( Target.WorldPosition );
		var spotS = (MathF.Floor( s / SpotSpacing ) + 1) * SpotSpacing;
		var spot = track.SurfacePoint( spotS, track.TrackWidth + 10f ) + Vector3.Up * Height;
		WorldPosition = track.WorldTransform.PointToWorld( spot * M );

		var toCar = Target.WorldPosition + Vector3.Up * 20f - WorldPosition;
		WorldRotation = Rotation.Slerp( WorldRotation, Rotation.LookAt( toCar ), Time.Delta * 10f );

		if ( GetComponent<CameraComponent>() is { } cam )
		{
			var distance = toCar.Length / M;
			cam.FieldOfView = Math.Clamp( 2f * MathF.Atan( CarSize / distance ).RadianToDegree(), 12f, 70f );
		}
	}
}
