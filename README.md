# OpenOval: Source

A realistic, moddable oval racing simulator built in [s&box](https://sbox.game). Code is MIT-licensed — use it, fork it, learn from it.

## Layout

| File | What it does |
|---|---|
| `Code/Car/CarSetup.cs` | The `.oocar` asset: every number that defines a car (engine, gearing, springs, tires, aero) in real SI units. |
| `Code/Car/CarPhysics.cs` | Pure physics math (tire model, torque curve, aero). No scene code, easy to replace. |
| `Code/Car/OvalCar.cs` | Raycast suspension, tire forces, auto gearbox. Reads a `CarSetup`. |
| `Code/Car/ChaseCamera.cs` | Simple follow camera. |
| `Code/Race/LapTimer.cs` | On the car: times laps at the track's start/finish line, keeps last and best. Laps only count if every checkpoint (16 by default) was passed in order on the racing surface, so infield cuts are void. |
| `Code/UI/RaceHud.razor` | HUD: lap clock, last/best lap with average mph, speedometer, gear, rpm. |
| `Code/Track/OvalTrack.cs` | Parametric banked oval (straight length, turn radius, width, banking, flat inside apron) built as a mesh. Quick test track. |

## Setting up a car in the editor

1. Create a GameObject, add `Rigidbody`, a `BoxCollider` sized like a car (~200 × 75 × 45 in), and `OvalCar`.
2. Add four child GameObjects at the wheel centres (e.g. ±55 forward, ±35 left, 0 up) and drag them into the Wheels slots.
3. Assets browser → New → OpenOval Car Setup. Tune it, assign it to `Setup`.
4. Put `ChaseCamera` on the scene camera and set `Target` to the car.

Controls: Forward = throttle, Backward = brake, Left/Right = steer.

Run `oo_selftest` in the console to check the physics math.

## Modding

- **Cars:** a new car is just a new `.oocar` asset — no code needed.
- **Tracks:** build ovals as Hammer maps; the car drives on any collision surface, banking included.
- **Physics:** swap `CarPhysics` functions for your own model.

## Units

s&box uses inches (+X forward, +Y left, +Z up). Setup values are SI; `OvalCar` converts with `CarPhysics.InchesPerMeter`.
