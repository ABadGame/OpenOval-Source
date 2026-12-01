# OpenOval: Source

A realistic, moddable stock car oval racing simulator built in [s&box](https://sbox.game). The code is MIT-licensed — use it, fork it, learn from it. The game's content is not; see [Licence](#licence).

## Layout

| File | What it does |
|---|---|
| `Code/Car/CarSetup.cs` | The `.oocar` asset: every number that defines a car (engine, gearing, springs, tires, aero) in real SI units. |
| `Code/Car/CarPhysics.cs` | Pure physics math (tire model, torque curve, aero, drafting). No scene code, easy to replace. |
| `Code/Car/OvalCar.cs` | Raycast suspension, tire forces, auto gearbox. Reads a `CarSetup`. |
| `Code/Car/CarBody.cs` | Procedural stock car body (lofted from cross-sections, paint colour settable) and wheels that steer, roll and follow the suspension. Visual only. |
| `Code/Util/MeshParts.cs` | Small helper for building procedural meshes (used by the track and the car body). |
| `Code/Car/DriverInput.cs` | Keyboard / gamepad / wheel input, and the `oo_wheel` setting. |
| `Code/Car/ChaseCamera.cs` | Driving camera: cockpit, hood, bumper and chase views (C / right-stick click to cycle, saved as `oo_camera`). |
| `Code/Car/PlayerDriver.cs` | Feeds your keyboard / gamepad / wheel into the car you drive. |
| `Code/Race/AiDriver.cs` | AI opponent: holds a racing lane, sets corner speed from radius/banking/grip/downforce, keeps a safe gap, passes on the straights, catches slides, and resets itself after a crash. Uses the same car physics as the player. |
| `Code/Race/FieldSpawner.cs` | On play, fills a two-wide grid ahead of the player with AI copies of the player's car in different colours (`Opponents`, default 15). |
| `Code/Race/RaceSettings.cs` | Menu choices carried into the race (`oo_opponents`, saved), and scene switching between menu and race. |
| `Code/UI/MainMenu.razor` | Main menu: Quick Race setup, Settings, Quit. |
| `Code/UI/PauseMenu.razor` | In-race pause (Esc): freezes the race; Resume, Restart, Main Menu, Quit. |
| `Code/UI/TvCamera.cs` | Broadcast-style trackside camera used behind the menu. |
| `Code/Race/RaceDirector.cs` | Runs the race: rolling start behind the pace car (pace lap, pace car to the apron in turn 4, green at the line), laps, running order, checkered flag, finishing order and gaps. |
| `Code/Race/PaceCar.cs` | Marks the pace car (spawned by `FieldSpawner`, driven by the race director). |
| `Code/Race/Racer.cs` | Driver name and car number for the HUD and results (AI names are fictional). |
| `Code/UI/ResultsScreen.razor` | Classification after you take the checkered flag: Race Again / Main Menu. |
| `Code/Track/TrackFurniture.cs` | Everything around the racing surface, generated from the track shape: SAFER barrier, catch fence (original chain-link texture from `Tools/blender/build_textures.py`), front-stretch grandstand, pit road with pit wall and stalls, light towers, flag stand, scoring pylon. Each part can be switched off. |
| `Code/Race/LapTimer.cs` | On the car: times laps at the track's start/finish line, keeps last and best. Laps only count if every checkpoint (16 by default) was passed in order on the racing surface, so infield cuts are void. |
| `Code/UI/RaceHud.razor` | Sim-style HUD: black box (flag, position, lap, gap to leader, last/best lap), relative (cars around you on track with gaps in seconds), small dash (gear, speed, rpm). |
| `Code/Track/OvalTrack.cs` | Parametric banked oval (straight length, turn radius, width, banking, flat inside apron) built as a mesh. Quick test track. |

## Setting up a car in the editor

1. Create a GameObject, add `Rigidbody`, a `BoxCollider` sized like a car (~200 × 75 × 45 in), and `OvalCar`.
2. Add four child GameObjects at the wheel centres (e.g. ±55 forward, ±35 left, 0 up) and drag them into the Wheels slots.
3. Assets browser → New → OpenOval Car Setup. Tune it, assign it to `Setup`.
4. Put `ChaseCamera` on the scene camera and set `Target` to the car.

## Playing

The game starts on the main menu (`scenes/menu.scene`): **Quick Race** sets laps, the number of opponents and AI difficulty and starts a race in `scenes/minimal.scene`; **Settings** has steering-wheel mode and AI difficulty. All choices are saved. Races use a rolling start: one pace lap two-wide behind the pace car, which drops to the apron in turn 4; hold your position until the green at the line. In a race, **C** cycles cockpit / hood / bumper / chase views and **Esc** pauses (Resume, Restart Race, Main Menu, Quit).

## Controls

| | Keyboard | Gamepad | Wheel (via Steam Input) |
|---|---|---|---|
| Steer | A / D | Left stick | Wheel → left stick X |
| Throttle | W | Right trigger | Throttle pedal → right trigger |
| Brake | S | Left trigger | Brake pedal → left trigger |

Keyboard and gamepad get steering assists (lock shrinks with speed, steering rate is limited). For a wheel, map it in Steam Input as above and run `oo_wheel 1` in the console (saved): steering then goes 1:1 to the front wheels, full wheel lock = the car's `MaxSteerDegrees`.

**Cameras:** C / Y cycle forward / back through cockpit, roof cam, hood, bumper, chase, chase far, TV, blimp and rear roof cam (saved). Hold Z / X to glance left / right (both = look back), hold B for the rear view, hold the right mouse button to free-look (right stick on a gamepad). Per-view adjustment, saved: I / K forward / back, J / L left / right, U / O up / down, Home / End tilt, [ / ] field of view, Backspace reset. All are rebindable input actions in the "Camera" group (e.g. onto the numpad).

AI difficulty: `oo_ai_strength 0`–`100` in the console (saved, default 50). On the test oval, 100 laps about 22.2 s and 40 about 23.4 s.

Run `oo_selftest` in the console to check the physics math.

## Car model

The stock car is an original, unbadged Gen-4/COT-style design generated in Blender by
[`Tools/blender/build_stockcar.py`](Tools/blender/build_stockcar.py), which writes `Assets/models/stockcar/body.obj`,
`wheel.obj`, `interior.obj` (cockpit: cage, seat, dash, gauges) and `steering.obj`. The game loads these at runtime (`CarBody.BodyMesh` / `WheelMesh`). To regenerate after changing the shape:

```
blender --background --factory-startup --python Tools/blender/build_stockcar.py -- Assets/models/stockcar [preview_render_dir]
```

A car OBJ uses car space in metres (+X forward, +Y left, +Z up, road at z = 0, wheel centres at x = ±1.397, y = ±0.889)
and `usemtl` groups `paint`, `glass`, `trim`, `light_front`, `light_rear`; a wheel OBJ has its axle along Y, outer face toward +Y,
groups `tire`, `rim`, `lug`. `paint` UVs follow a four-view livery template (left side, right side, top, front/rear).

## Modding

- **Cars:** a new car is just a new `.oocar` asset — no code needed. A new body shape is an OBJ following the layout above, made in any 3D tool.
- **Tracks:** build ovals as Hammer maps; the car drives on any collision surface, banking included.
- **Physics:** swap `CarPhysics` functions for your own model.

Mods may reuse OpenOval content (for example copying `Assets/cars/stockcar.oocar` as a template) as long as the mod is free and used with OpenOval. See [CONTENT_LICENSE.md](CONTENT_LICENSE.md).

## Units

s&box uses inches (+X forward, +Y left, +Z up). Setup values are SI; `OvalCar` converts with `CarPhysics.InchesPerMeter`.

## Licence

| Part | Licence |
|---|---|
| Code: `Code/`, `Editor/` | [MIT](LICENSE) — use, change and sell it freely |
| Content: `Assets/`, the OpenOval name and branding | All rights reserved, with permission for free mods, videos and contributions — [CONTENT_LICENSE.md](CONTENT_LICENSE.md) |
| s&box engine and sbox.game assets | Their owners' terms |

A fork of the code must use its own name. Contributions are accepted under the same split.
