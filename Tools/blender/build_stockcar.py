"""
OpenOval: Source - generic stock car generator for Blender (5.x).

Builds an original, unbadged Gen-4/COT-style stock car body and a wheel, and exports them as OBJ
files the game loads at runtime (Assets/models/stockcar/). Optionally renders preview images.

    blender --background --factory-startup --python build_stockcar.py -- <out_dir> [<render_dir>]

Coordinates are the game's car space: metres, +X forward, +Y left, +Z up, z = 0 on the road at ride height,
wheel centres at x = +-1.397 (110 in wheelbase), y = +-0.889.

Each exported face carries a material group the game maps to a material:
    paint  - body panels (UV'd onto a 4-view livery template, see LIVERY layout below)
    glass  - windows
    trim   - black plastic: splitter, rockers, spoiler, grille, wheel-well liners
    light  - headlight/taillight stickers (COT cars have decals, not real lamps)
    tire / rim / lug - wheel parts (wheel.obj)

LIVERY UV layout (0..1 square, v up):
    top-left  : left side  (x along u, z along v)
    top-right : right side (mirrored so the nose is on the right, as on a real livery template)
    bottom-left : top view (x along u, y along v)
    bottom-right: front (left half) and rear (right half)
"""

import bpy, bmesh, math, os, sys
from mathutils import Vector

# ----------------------------------------------------------------------------------------------
# Shape: cross-sections nose to tail. x, bottom, belt, half-width, roof (0 = no cabin), roof half-width
# ----------------------------------------------------------------------------------------------
STATIONS = [
    # nose: shrink to a rounded point so subdivision closes it smoothly
    ( 2.585, 0.20, 0.36, 0.55, 0, 0),
    ( 2.560, 0.14, 0.44, 0.78, 0, 0),
    ( 2.500, 0.11, 0.55, 0.90, 0, 0),
    ( 2.380, 0.10, 0.66, 0.96, 0, 0),
    ( 2.150, 0.10, 0.74, 0.995, 0, 0),
    ( 1.850, 0.10, 0.775, 1.00, 0, 0),
    ( 1.400, 0.10, 0.80, 1.00, 0, 0),   # front axle
    ( 1.000, 0.10, 0.82, 1.00, 0, 0),
    ( 0.850, 0.10, 0.835, 1.00, 0.87, 0.80),  # cowl: base of the windscreen
    ( 0.500, 0.10, 0.86, 1.00, 1.10, 0.74),
    ( 0.200, 0.10, 0.88, 1.00, 1.265, 0.68),  # top of the windscreen
    (-0.200, 0.10, 0.90, 1.00, 1.285, 0.67),
    (-0.640, 0.10, 0.92, 1.00, 1.265, 0.67),  # top of the rear glass
    (-1.000, 0.10, 0.935, 1.00, 1.13, 0.70),
    (-1.400, 0.10, 0.95, 1.00, 0.99, 0.76),   # rear axle; base of the rear glass
    (-1.800, 0.10, 0.965, 1.00, 0, 0),
    (-2.200, 0.11, 0.975, 0.995, 0, 0),
    (-2.420, 0.13, 0.975, 0.98, 0, 0),
    (-2.520, 0.17, 0.95, 0.93, 0, 0),
    (-2.565, 0.24, 0.88, 0.80, 0, 0),
    (-2.585, 0.34, 0.76, 0.55, 0, 0),
]

WHEEL_X = 1.397
WHEEL_Y = 0.889
WHEEL_R = 0.34
TIRE_W = 0.30
ARCH_R = 0.405


def lerp(a, b, t):
    return a + (b - a) * t


def station_at(x):
    """Interpolated station parameters at x (clamped to the ends)."""
    s = STATIONS
    if x >= s[0][0]:
        return s[0]
    if x <= s[-1][0]:
        return s[-1]
    for a, b in zip(s, s[1:]):
        if a[0] >= x >= b[0]:
            t = (a[0] - x) / (a[0] - b[0])
            return tuple(lerp(a[i], b[i], t) for i in range(6))
    return s[-1]


def ring(st):
    """Cross-section ring (closed loop of (y, z)), bottom centre, up the left side, over the roof, down the right."""
    x, bottom, belt, hw, roof, rhw = st
    cabin = roof > belt + 0.03
    top = roof if cabin else belt + 0.035          # hood/deck crown when there is no cabin
    thw = rhw if cabin else hw * 0.72
    mid = bottom + (belt - bottom) * 0.42
    left = [
        (0.0, bottom),
        (hw * 0.80, bottom),
        (hw * 0.965, bottom + 0.05),
        (hw, mid),
        (hw * 0.99, belt - 0.07),
        (hw * 0.95, belt),
        (lerp(hw * 0.93, thw, 0.55), lerp(belt, top, 0.5)),
        (thw, top - 0.025),
        (thw * 0.55, top),
    ]
    right = [(-y, z) for (y, z) in reversed(left[1:])]
    return left + [(0.0, top + 0.012)] + right  # roof centre, then mirrored right side


MAT_PAINT, MAT_GLASS, MAT_TRIM = 0, 1, 2
BODY_MATERIALS = ["paint", "glass", "trim"]

# Ring vertex indices (see ring()): 0 bottom centre, 2 rocker, 5 beltline, 7 roof edge, 9 roof centre;
# the right side mirrors them as 18 - i. Ring edge e runs from vertex e to e + 1.
RING_BELT, RING_ROCKER, RING_ROOF_EDGE = 5, 2, 7


def window_material(x_a, x_b, e):
    """Material for the cage face between stations x_a > x_b on ring edge e (glass where the windows are)."""
    mid = (x_a + x_b) / 2
    top = 7 <= e <= 10                      # over the roof, edge to edge
    lower_side = e in (5, 12)               # side window band below the tumblehome, left / right
    upper_side = e in (6, 11)               # the tumblehome itself, left / right
    if 0.2 < mid < 0.85:
        # Windscreen across the top; the tumblehome strip stays paint as a thin A-pillar,
        # with the front of the side window running forward underneath it.
        return MAT_GLASS if top or lower_side else MAT_PAINT
    if -0.64 < mid < 0.2:
        return MAT_GLASS if lower_side or upper_side else MAT_PAINT  # side windows; roof stays paint
    if -1.4 < mid < -0.64:
        return MAT_GLASS if top else MAT_PAINT                        # rear glass; solid C-pillars
    return MAT_PAINT


def build_body():
    bm = bmesh.new()
    crease = bm.edges.layers.float.new("crease_edge")
    rings = []
    for st in STATIONS:
        rings.append([bm.verts.new((st[0], y, z)) for (y, z) in ring(st)])
    n = len(rings[0])
    for (sa, a), (sb, b) in zip(zip(STATIONS, rings), zip(STATIONS[1:], rings[1:])):
        for i in range(n):
            j = (i + 1) % n
            f = bm.faces.new((a[i], a[j], b[j], b[i]))
            f.material_index = window_material(sa[0], sb[0], i)
    # close the shrunken nose and tail rings
    bm.faces.new(list(reversed(rings[0])))
    bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)

    # Creases keep a stock car's character lines crisp through subdivision: the beltline, the rocker,
    # the roof edge, and the edge of every window.
    bm.edges.ensure_lookup_table()
    line_verts = {}
    for r in rings:
        for idx, weight in ((RING_BELT, 0.75), (RING_ROCKER, 0.5), (RING_ROOF_EDGE, 0.35)):
            line_verts[r[idx]] = weight
            line_verts[r[n - idx]] = weight
    # The nose and tail rings get a firm edge so the fascia and tail panel read as faces, not a blob.
    for r in rings[2:4] + rings[-4:-2]:
        for i in range(n):
            for e in r[i].link_edges:
                if r[(i + 1) % n] in e.verts:
                    e[crease] = 0.55
    for e in bm.edges:
        a, b = e.verts
        if a in line_verts and b in line_verts and abs(a.co.x - b.co.x) > 1e-4:
            e[crease] = min(line_verts[a], line_verts[b])
        mats = {f.material_index for f in e.link_faces}
        if len(mats) > 1:
            e[crease] = 0.6

    me = bpy.data.meshes.new("Body")
    bm.to_mesh(me)
    bm.free()
    for name, rgb in (("paint", (0.75, 0.05, 0.04)), ("glass", (0.02, 0.025, 0.03)), ("trim", (0.03, 0.03, 0.03))):
        me.materials.append(bpy.data.materials.get(name) or material(name, rgb))
    ob = bpy.data.objects.new("Body", me)
    bpy.context.collection.objects.link(ob)

    sub = ob.modifiers.new("Smooth", 'SUBSURF')
    sub.levels = sub.render_levels = 2
    sub.use_creases = True

    # Wheel arches: cut cylinders out of the smoothed shell. The cut surfaces take the cutter's (trim)
    # material, which makes them the black wheel wells.
    trim = bpy.data.materials["trim"]
    for wx in (WHEEL_X, -WHEEL_X):
        bpy.ops.mesh.primitive_cylinder_add(vertices=64, radius=ARCH_R, depth=3.0,
                                            location=(wx, 0, WHEEL_R), rotation=(math.pi / 2, 0, 0))
        cutter = bpy.context.active_object
        cutter.name = f"ArchCutter{wx:+.1f}"
        cutter.data.materials.append(trim)
        cutter.hide_render = True
        cutter.display_type = 'WIRE'
        bool_mod = ob.modifiers.new(f"Arch{wx:+.1f}", 'BOOLEAN')
        bool_mod.operation = 'DIFFERENCE'
        bool_mod.solver = 'EXACT'
        bool_mod.material_mode = 'TRANSFER'
        bool_mod.object = cutter
    for p in ob.data.polygons:
        p.use_smooth = True
    return ob


def add_box(name, center, size, rot=(0, 0, 0)):
    bpy.ops.mesh.primitive_cube_add(size=1, location=center, rotation=rot)
    o = bpy.context.active_object
    o.name = name
    o.scale = size
    return o


def build_trim():
    """Black parts: splitter, side skirts, rear spoiler, wheel-well liners."""
    parts = []
    parts.append(add_box("Splitter", (2.47, 0, 0.085), (0.30, 1.80, 0.025)))
    for side in (1, -1):
        parts.append(add_box(f"Skirt{side}", (0, side * 0.985, 0.115), (3.4, 0.05, 0.07)))
    # Spoiler: blade along the trailing edge of the deck, angled back, with end plates.
    parts.append(add_box("Spoiler", (-2.50, 0, 1.065), (0.025, 1.70, 0.20), rot=(0, math.radians(-25), 0)))
    for side in (1, -1):
        parts.append(add_box(f"SpoilerEnd{side}", (-2.47, side * 0.86, 1.03), (0.16, 0.012, 0.16)))
    return parts


def surface_point(body, origin, direction):
    """First hit on the evaluated body along a ray (world space), or None."""
    dg = bpy.context.evaluated_depsgraph_get()
    hit, loc, normal, _, _, _ = bpy.context.scene.ray_cast(dg, Vector(origin), Vector(direction).normalized())
    return (loc, normal) if hit else (None, None)


def decal_quad(name, body, origin, direction, width, height, lift=0.004, cols=8, rows=3):
    """A sticker that follows the body's curve: a grid whose every point is projected onto the surface."""
    loc, normal = surface_point(body, origin, direction)
    if loc is None:
        return None
    normal = normal.normalized()
    tangent = Vector((0, 0, 1)).cross(normal)
    if tangent.length < 1e-4:
        tangent = Vector((0, 1, 0))
    tangent.normalize()
    bitangent = normal.cross(tangent).normalized()
    d = Vector(direction).normalized()
    verts = []
    for r in range(rows + 1):
        for k in range(cols + 1):
            p = loc + tangent * (width * (k / cols - 0.5)) + bitangent * (height * (r / rows - 0.5))
            hit, hn = surface_point(body, p - d * 0.5, d)  # re-project each grid point onto the body
            verts.append(tuple((hit + hn.normalized() * lift) if hit is not None else p + normal * lift))
    faces = [(r * (cols + 1) + k, r * (cols + 1) + k + 1, (r + 1) * (cols + 1) + k + 1, (r + 1) * (cols + 1) + k)
             for r in range(rows) for k in range(cols)]
    me = bpy.data.meshes.new(name)
    me.from_pydata(verts, [], faces)
    ob = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(ob)
    return ob


def build_lights(body):
    lights = []
    for side in (1, -1):
        # Headlight stickers on the nose corners, taillights on the tail panel.
        lights.append(decal_quad(f"Head{side}", body, (3.5, side * 0.62, 0.55), (-1, 0, 0), 0.40, 0.11))
        lights.append(decal_quad(f"Tail{side}", body, (-3.5, side * 0.62, 0.74), (1, 0, 0), 0.36, 0.08))
    grille = decal_quad("Grille", body, (3.5, 0, 0.30), (-1, 0, 0), 0.95, 0.10)
    return [l for l in lights if l], grille


# ----------------------------------------------------------------------------------------------
# Wheel: revolved tyre profile + steel wheel face + lug nuts. Axis along Y, centred at the origin.
# ----------------------------------------------------------------------------------------------
def revolve(name, profile, segments=48):
    """Revolve (radius, y) points around the Y axis into a surface."""
    bm = bmesh.new()
    rings = []
    for k in range(segments):
        a = k * 2 * math.pi / segments
        rings.append([bm.verts.new((math.cos(a) * r, y, math.sin(a) * r)) for (r, y) in profile])
    for k in range(segments):
        a, b = rings[k], rings[(k + 1) % segments]
        for i in range(len(profile) - 1):
            bm.faces.new((a[i], a[i + 1], b[i + 1], b[i]))
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me); bm.free()
    for p in me.polygons:
        p.use_smooth = True
    ob = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(ob)
    return ob


def build_wheel():
    w = TIRE_W / 2
    r = WHEEL_R
    rim_r = 0.215  # 15 in steel wheel
    tire = revolve("Tire", [
        (rim_r + 0.01, -w * 0.92), (r - 0.05, -w * 0.97), (r - 0.012, -w * 0.88), (r, -w * 0.6),
        (r, w * 0.6), (r - 0.012, w * 0.88), (r - 0.05, w * 0.97), (rim_r + 0.01, w * 0.92),
    ])
    # Outer face of the steel wheel: lip, dish, hub. Wheels mount with the dish facing out on both sides,
    # so the game mirrors this object for the right side.
    rim = revolve("Rim", [
        (rim_r + 0.012, w * 0.93), (rim_r, w * 0.90), (rim_r - 0.015, w * 0.70),
        (0.12, w * 0.55), (0.075, w * 0.62), (0.06, w * 0.70), (0.0, w * 0.72),
    ])
    lugs = []
    for k in range(5):
        a = k * 2 * math.pi / 5
        bpy.ops.mesh.primitive_cylinder_add(vertices=6, radius=0.011, depth=0.03,
                                            location=(math.cos(a) * 0.095, w * 0.62, math.sin(a) * 0.095),
                                            rotation=(math.pi / 2, 0, 0))
        lugs.append(bpy.context.active_object)
    return tire, rim, lugs


# ----------------------------------------------------------------------------------------------
# Export: our own OBJ writer, so axes, units and material groups are exactly what the game expects.
# ----------------------------------------------------------------------------------------------
def classify(c, material_index):
    """Material group for a body triangle: what the cage face it came from was marked as, plus a black underbody band."""
    group = BODY_MATERIALS[material_index] if material_index < len(BODY_MATERIALS) else "paint"
    if group == "paint" and c.z < 0.155:
        return "trim"
    return group

def livery_uv(c, n):
    ax, ay, az = abs(n.x), abs(n.y), abs(n.z)
    u_len = (c.x + 2.6) / 5.2
    if ay >= ax and ay >= az:
        v = 0.5 + 0.5 * min(max(c.z / 1.35, 0), 1)
        return (0.5 * u_len, v) if n.y > 0 else (0.5 + 0.5 * (1 - u_len), v)
    if az >= ax:
        return (0.5 * u_len, 0.5 * min(max((c.y + 1.05) / 2.1, 0), 1))
    u_side = min(max((c.y + 1.05) / 2.1, 0), 1)
    v = 0.5 * min(max(c.z / 1.35, 0), 1)
    return (0.5 + 0.25 * u_side, v) if n.x > 0 else (0.75 + 0.25 * (1 - u_side), v)


def triangles(obj):
    """World-space triangles of an object's evaluated mesh: (positions, normals, centre, face normal, material index)."""
    dg = bpy.context.evaluated_depsgraph_get()
    ev = obj.evaluated_get(dg)
    me = ev.to_mesh()
    me.calc_loop_triangles()
    mw = ev.matrix_world
    nm = mw.to_3x3().inverted().transposed()
    corner = getattr(me, "corner_normals", None)
    out = []
    for tri in me.loop_triangles:
        ps = [mw @ me.vertices[v].co for v in tri.vertices]
        if corner is not None and len(corner) > 0:
            ns = [(nm @ corner[l].vector).normalized() for l in tri.loops]
        elif tri.use_smooth:
            ns = [(nm @ me.vertices[v].normal).normalized() for v in tri.vertices]
        else:
            ns = [(nm @ tri.normal).normalized()] * 3
        c = (ps[0] + ps[1] + ps[2]) / 3
        fn = (nm @ tri.normal).normalized()
        out.append((ps, ns, c, fn, tri.material_index))
    ev.to_mesh_clear()
    return out


class ObjWriter:
    def __init__(self):
        self.groups = {}  # material -> list of (ps, ns, uvs)

    def add(self, material, ps, ns, uvs):
        self.groups.setdefault(material, []).append((ps, ns, uvs))

    def save(self, path, header):
        lines = [f"# {header}", "# metres, +X forward, +Y left, +Z up; counter-clockwise front faces"]
        vi = 1
        for material, tris in self.groups.items():
            lines.append(f"usemtl {material}")
            for ps, ns, uvs in tris:
                for p in ps:
                    lines.append(f"v {p.x:.5f} {p.y:.5f} {p.z:.5f}")
                for n in ns:
                    lines.append(f"vn {n.x:.4f} {n.y:.4f} {n.z:.4f}")
                for u in uvs:
                    lines.append(f"vt {u[0]:.5f} {u[1]:.5f}")
                lines.append(f"f {vi}/{vi}/{vi} {vi+1}/{vi+1}/{vi+1} {vi+2}/{vi+2}/{vi+2}")
                vi += 3
        with open(path, "w", newline="\n") as f:
            f.write("\n".join(lines) + "\n")
        return sum(len(t) for t in self.groups.values())


def export_car(body, trim_parts, lights, grille, wheel_parts, out_dir):
    os.makedirs(out_dir, exist_ok=True)
    body_obj = ObjWriter()
    for ps, ns, c, fn, mi in triangles(body):
        mat = classify(c, mi)
        uvs = [livery_uv(p, n) for p, n in zip(ps, ns)] if mat == "paint" else [(0, 0)] * 3
        body_obj.add(mat, ps, ns, uvs)
    for part in trim_parts + [grille]:
        for ps, ns, c, fn, _ in triangles(part):
            body_obj.add("trim", ps, ns, [(0, 0)] * 3)
    for part in lights:
        mat = "light_front" if part.name.startswith("Head") else "light_rear"
        for ps, ns, c, fn, _ in triangles(part):
            body_obj.add(mat, ps, ns, [(0, 0)] * 3)
    n_body = body_obj.save(os.path.join(out_dir, "body.obj"), "OpenOval generic stock car body (generated by Tools/blender/build_stockcar.py)")

    wheel_obj = ObjWriter()
    tire, rim, lugs = wheel_parts
    for mat, objs in (("tire", [tire]), ("rim", [rim]), ("lug", lugs)):
        for o in objs:
            for ps, ns, c, fn, _ in triangles(o):
                wheel_obj.add(mat, ps, ns, [(0, 0)] * 3)
    n_wheel = wheel_obj.save(os.path.join(out_dir, "wheel.obj"), "OpenOval generic stock car wheel (generated by Tools/blender/build_stockcar.py)")
    print(f"EXPORTED body {n_body} tris, wheel {n_wheel} tris -> {out_dir}")


# ----------------------------------------------------------------------------------------------
# Interior: what you see in cockpit view. Stock-car cabins are bare sheet metal painted light grey,
# a tube cage, an aluminium seat and a flat dash. Driver sits on the left. Groups:
#   tin (sheet metal), cage, seat, dash, panel (aluminium gauge plate), gauge (dial faces),
#   bezel, switch, net (window net), mirror; steering wheel exported separately (steering.obj).
# ----------------------------------------------------------------------------------------------
EYE = Vector((-0.35, 0.38, 1.08))        # must match CarBody.EyePosition
STEERING_CENTRE = Vector((0.06, EYE.y, 0.76))  # must match CarBody steering wheel placement
STEERING_TILT = 22.0                      # degrees the wheel leans back toward the driver


def tagged(obj, group):
    obj["group"] = group
    for p in obj.data.polygons:
        p.use_smooth = group in ("cage", "seat", "steering")
    return obj


def box(group, lo, hi, name="Box"):
    lo, hi = Vector(lo), Vector(hi)
    o = add_box(name, tuple((lo + hi) / 2), tuple(hi - lo))
    return tagged(o, group)


def quad(group, pts, name="Quad"):
    me = bpy.data.meshes.new(name)
    me.from_pydata([tuple(p) for p in pts], [], [(0, 1, 2, 3)])
    o = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(o)
    return tagged(o, group)


def tube(group, a, b, r=0.022, name="Tube"):
    """Round tube between two points (the roll cage is made of these)."""
    a, b = Vector(a), Vector(b)
    d = b - a
    bpy.ops.mesh.primitive_cylinder_add(vertices=12, radius=r, depth=d.length, location=tuple((a + b) / 2))
    o = bpy.context.active_object
    o.name = name
    o.rotation_mode = 'QUATERNION'
    o.rotation_quaternion = d.normalized().to_track_quat('Z', 'Y')
    return tagged(o, group)


def disc(group, centre, normal, radius, segments=24, name="Disc"):
    """Flat round face (gauge dials) facing along normal."""
    c, n = Vector(centre), Vector(normal).normalized()
    t = n.orthogonal().normalized()
    b = n.cross(t)
    verts = [tuple(c)] + [tuple(c + (t * math.cos(a) + b * math.sin(a)) * radius)
                          for a in (k * 2 * math.pi / segments for k in range(segments))]
    faces = [(0, 1 + k, 1 + (k + 1) % segments) for k in range(segments)]
    me = bpy.data.meshes.new(name)
    me.from_pydata(verts, [], faces)
    o = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(o)
    return tagged(o, group)


def build_interior():
    parts = []
    W = 0.93                     # inner half-width (body skin is at 1.0)
    floor_z, dash_x, fire_x = 0.17, 0.46, -1.02

    # --- Sheet metal: floor, tunnel, firewalls, door skins.
    parts.append(box("tin", (fire_x, -W, floor_z - 0.01), (0.80, W, floor_z)))
    parts.append(box("tin", (-0.95, -0.14, floor_z), (0.78, 0.14, 0.50)))               # transmission tunnel
    parts.append(quad("tin", [(0.80, W, floor_z), (0.80, -W, floor_z), (0.80, -W, 0.80), (0.80, W, 0.80)]))  # front firewall
    parts.append(quad("tin", [(fire_x, -W, floor_z), (fire_x, W, floor_z), (fire_x, W, 1.00), (fire_x, -W, 1.00)]))  # rear firewall
    for s in (1, -1):
        parts.append(quad("tin", [(0.80, s * W, floor_z), (fire_x, s * W, floor_z), (fire_x, s * W, 0.88), (0.80, s * W, 0.84)]))

    # --- Dash: a flat top under the windscreen and a face toward the driver.
    parts.append(quad("dash", [(0.84, W, 0.86), (0.84, -W, 0.86), (dash_x, -W, 0.80), (dash_x, W, 0.80)]))
    parts.append(quad("dash", [(dash_x, W, 0.80), (dash_x, -W, 0.80), (dash_x, -W, 0.50), (dash_x, W, 0.50)]))

    # Aluminium gauge plate in front of the driver, angled back a little, with a tach and four dials.
    gx = dash_x - 0.012
    plate_lo, plate_hi = (gx, EYE.y - 0.27, 0.64), (gx + 0.01, EYE.y + 0.27, 0.89)  # sits proud of the dash top, above the wheel rim
    parts.append(box("panel", plate_lo, plate_hi))
    face = Vector((-1, 0, 0))
    for (dy, dz, r) in ((0.0, 0.80, 0.068), (0.19, 0.835, 0.036), (0.19, 0.73, 0.036), (-0.19, 0.835, 0.036), (-0.19, 0.73, 0.036)):
        parts.append(disc("bezel", (gx - 0.004, EYE.y + dy, dz), face, r + 0.008))
        parts.append(disc("gauge", (gx - 0.006, EYE.y + dy, dz), face, r))
    # Switch panel in the middle of the dash: two rows of toggles.
    parts.append(box("panel", (gx, -0.14, 0.60), (gx + 0.01, 0.12, 0.74)))
    for row, z in enumerate((0.69, 0.635)):
        for k in range(5):
            y = -0.10 + k * 0.05
            parts.append(tube("switch", (gx, y, z), (gx - 0.035, y, z + 0.008), r=0.006))

    # --- Seat: aluminium containment seat, base + reclined back + head and rib wings.
    sy = EYE.y
    parts.append(box("seat", (-0.62, sy - 0.22, floor_z + 0.06), (-0.12, sy + 0.22, floor_z + 0.13)))
    back = [(-0.62, sy - 0.22, floor_z + 0.10), (-0.62, sy + 0.22, floor_z + 0.10),
            (-0.78, sy + 0.22, 1.16), (-0.78, sy - 0.22, 1.16)]
    parts.append(quad("seat", back))
    for s in (1, -1):
        parts.append(quad("seat", [(-0.62, sy + s * 0.22, floor_z + 0.12), (-0.30, sy + s * 0.22, floor_z + 0.14),
                                   (-0.42, sy + s * 0.25, 0.62), (-0.70, sy + s * 0.24, 0.66)]))       # rib supports
        parts.append(quad("seat", [(-0.74, sy + s * 0.22, 0.92), (-0.50, sy + s * 0.20, 0.95),
                                   (-0.50, sy + s * 0.20, 1.16), (-0.78, sy + s * 0.22, 1.16)]))       # head wings

    # --- Roll cage (driver side gets the full door-bar set).
    tr = 0.022
    roof_z = 1.21
    hoop_x = -0.88
    for s in (1, -1):
        parts.append(tube("cage", (hoop_x, s * 0.86, floor_z), (hoop_x, s * 0.80, roof_z), tr))       # main hoop legs
        parts.append(tube("cage", (0.74, s * 0.88, floor_z), (0.74, s * 0.88, 0.84), tr))              # front downtubes
        parts.append(tube("cage", (0.74, s * 0.88, 0.84), (0.18, s * 0.62, roof_z), tr))               # A-pillar bars
        parts.append(tube("cage", (0.18, s * 0.62, roof_z), (hoop_x, s * 0.66, roof_z), tr))           # roof rails
    parts.append(tube("cage", (hoop_x, 0.80, roof_z), (hoop_x, -0.80, roof_z), tr))                     # hoop top
    parts.append(tube("cage", (0.18, 0.62, roof_z), (0.18, -0.62, roof_z), tr))                         # windscreen header
    parts.append(tube("cage", (-0.36, 0.64, roof_z), (-0.36, -0.64, roof_z), tr))                       # roof cross bar
    parts.append(tube("cage", (0.74, 0.88, 0.80), (0.74, -0.88, 0.80), tr))                             # dash bar
    parts.append(tube("cage", (hoop_x, 0.84, 0.98), (hoop_x, -0.84, 0.98), tr))                         # harness bar
    for z in (0.40, 0.55, 0.70):
        parts.append(tube("cage", (0.70, 0.90, z), (hoop_x + 0.02, 0.88, z + 0.02), tr))                # driver door bars
    for z in (0.47, 0.65):
        parts.append(tube("cage", (0.70, -0.90, z), (hoop_x + 0.02, -0.88, z + 0.02), tr))              # passenger door bars
    parts.append(tube("cage", (0.70, 0.90, 0.42), (hoop_x + 0.02, 0.88, 0.70), tr))                     # driver door X

    # --- Steering column (static) and shifter.
    col_dir = Vector((math.cos(math.radians(STEERING_TILT)), 0, -math.sin(math.radians(STEERING_TILT))))
    parts.append(tube("dash", STEERING_CENTRE + col_dir * 0.04, STEERING_CENTRE + col_dir * 0.42, r=0.03))
    parts.append(tube("switch", (-0.10, 0.13, floor_z + 0.33), (0.02, 0.13, 0.62), r=0.009))           # shift lever
    parts.append(box("seat", (0.00, 0.105, 0.60), (0.05, 0.155, 0.65)))                                 # knob

    # --- Window net (driver's window) and mirror.
    net_y = 0.95
    for x in [0.55 - 0.18 * k for k in range(6)]:
        parts.append(quad("net", [(x, net_y, 0.90), (x - 0.02, net_y, 0.90), (x - 0.02, net_y, 1.18), (x, net_y, 1.18)]))
    for z in (0.92, 1.01, 1.10):
        parts.append(quad("net", [(0.55, net_y, z), (-0.40, net_y, z), (-0.40, net_y, z + 0.02), (0.55, net_y, z + 0.02)]))
    parts.append(box("dash", (0.24, -0.16, 1.13), (0.26, 0.16, 1.20)))
    parts.append(quad("mirror", [(0.237, 0.15, 1.195), (0.237, -0.15, 1.195), (0.237, -0.15, 1.135), (0.237, 0.15, 1.135)]))
    return parts


def build_steering():
    """Steering wheel modelled in place at the origin: rim in the YZ plane, axis along X (toward the dash)."""
    bpy.ops.mesh.primitive_torus_add(major_radius=0.19, minor_radius=0.019, major_segments=40, minor_segments=10,
                                     rotation=(0, math.pi / 2, 0))
    rim = tagged(bpy.context.active_object, "steering")
    parts = [rim]
    for a in (90, 210, 330):  # three spokes
        r = math.radians(a)
        parts.append(tube("switch", (0.01, 0, 0), (0.01, math.cos(r) * 0.18, math.sin(r) * 0.18), r=0.012))
    bpy.ops.mesh.primitive_cylinder_add(vertices=20, radius=0.05, depth=0.05, location=(0.02, 0, 0), rotation=(0, math.pi / 2, 0))
    parts.append(tagged(bpy.context.active_object, "steering"))
    return parts


def export_interior(interior, steering, out_dir):
    obj = ObjWriter()
    for part in interior:
        for ps, ns, c, fn, _ in triangles(part):
            obj.add(part["group"], ps, ns, [(0, 0)] * 3)
    n_int = obj.save(os.path.join(out_dir, "interior.obj"), "OpenOval generic stock car interior (generated by Tools/blender/build_stockcar.py)")
    st = ObjWriter()
    for part in steering:
        for ps, ns, c, fn, _ in triangles(part):
            st.add(part["group"], ps, ns, [(0, 0)] * 3)
    n_st = st.save(os.path.join(out_dir, "steering.obj"), "OpenOval steering wheel, axis along X, centred at the origin")
    print(f"EXPORTED interior {n_int} tris, steering {n_st} tris")


def render_interior_preview(interior, steering, render_dir):
    """Driver's-eye render of the cabin with the shell hidden."""
    scene = bpy.context.scene
    colours = {"tin": (0.55, 0.56, 0.58), "cage": (0.80, 0.80, 0.83), "seat": (0.04, 0.04, 0.045), "dash": (0.10, 0.10, 0.11),
               "panel": (0.62, 0.63, 0.66), "gauge": (0.95, 0.95, 0.93), "bezel": (0.02, 0.02, 0.02), "switch": (0.7, 0.7, 0.72),
               "net": (0.02, 0.02, 0.02), "mirror": (0.6, 0.66, 0.74), "steering": (0.03, 0.03, 0.03)}
    mats = {g: material(f"int_{g}", c, metal=0.6 if g in ("cage", "switch", "panel") else 0.0, rough=0.5) for g, c in colours.items()}
    for o in interior:
        o.data.materials.clear(); o.data.materials.append(mats[o["group"]])
    for o in steering:
        o.data.materials.clear(); o.data.materials.append(mats[o["group"]])
        o.location += STEERING_CENTRE
    for o in scene.objects:
        if o.name.startswith(("Body", "BodyPreview", "Splitter", "Skirt", "Spoiler", "Head", "Tail", "Grille")):
            o.hide_render = True
    cam = scene.camera
    cam.data.lens = 18
    cam.location = EYE
    cam.rotation_euler = (Vector((1, 0, -0.08))).to_track_quat('-Z', 'Y').to_euler()
    scene.render.filepath = os.path.join(render_dir, "interior.png")
    bpy.ops.render.render(write_still=True)
    print("RENDERED", scene.render.filepath)


# ----------------------------------------------------------------------------------------------
# Preview renders
# ----------------------------------------------------------------------------------------------
def material(name, rgb, metal=0.0, rough=0.4, alpha=1.0):
    m = bpy.data.materials.new(name)
    m.diffuse_color = (*rgb, alpha)
    m.use_nodes = True
    bsdf = m.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        bsdf.inputs["Base Color"].default_value = (*rgb, 1)
        bsdf.inputs["Metallic"].default_value = metal
        bsdf.inputs["Roughness"].default_value = rough
    return m


def render_previews(body, trim_parts, lights, grille, wheel_parts, render_dir):
    os.makedirs(render_dir, exist_ok=True)
    scene = bpy.context.scene
    paint = material("Paint", (0.75, 0.05, 0.04), rough=0.25)
    glass = material("Glass", (0.02, 0.025, 0.03), rough=0.05)
    trim = material("Trim", (0.03, 0.03, 0.03), rough=0.7)
    light = material("Light", (0.9, 0.85, 0.6), rough=0.3)
    rubber = material("Rubber", (0.025, 0.025, 0.025), rough=0.9)
    steel = material("Steel", (0.08, 0.08, 0.085), metal=0.6, rough=0.4)

    # Body preview colouring: split the evaluated mesh by our classification into a coloured copy.
    me = bpy.data.meshes.new("BodyPreview")
    verts, faces, mats = [], [], []
    for ps, ns, c, fn, mi in triangles(body):
        base = len(verts)
        verts += [tuple(p) for p in ps]
        faces.append((base, base + 1, base + 2))
        group = classify(c, mi); mats.append(1 if group == "glass" else 2 if group == "trim" else 0)
    me.from_pydata(verts, [], faces)
    for m in (paint, glass, trim):
        me.materials.append(m)
    for p, mi in zip(me.polygons, mats):
        p.material_index = mi
        p.use_smooth = True
    preview = bpy.data.objects.new("BodyPreview", me)
    scene.collection.objects.link(preview)
    body.hide_render = True
    for o in trim_parts + [grille]:
        o.data.materials.append(trim)
    for o in lights:
        o.data.materials.append(light)

    tire, rim, lugs = wheel_parts
    wheel_objs = []
    for wx in (WHEEL_X, -WHEEL_X):
        for side in (1, -1):
            for src, mat in ((tire, rubber), (rim, steel)):
                o = src.copy(); o.data = src.data.copy(); o.data.materials.append(mat)
                o.location = (wx, side * WHEEL_Y, WHEEL_R)
                if side < 0:
                    o.scale = (1, -1, 1)
                scene.collection.objects.link(o); wheel_objs.append(o)
    for src in (tire, rim, *lugs):
        src.hide_render = True

    # Ground, light, camera.
    bpy.ops.mesh.primitive_plane_add(size=40, location=(0, 0, 0))
    bpy.context.active_object.data.materials.append(material("Ground", (0.35, 0.35, 0.37), rough=0.8))
    bpy.ops.object.light_add(type='SUN', rotation=(math.radians(50), 0, math.radians(35)))
    bpy.context.active_object.data.energy = 4.0
    scene.world = bpy.data.worlds.new("World")
    scene.world.color = (0.55, 0.62, 0.72)
    scene.render.engine = 'BLENDER_EEVEE'
    scene.render.resolution_x, scene.render.resolution_y = 1280, 720
    scene.render.film_transparent = False

    cam_data = bpy.data.cameras.new("Cam"); cam_data.lens = 50
    cam = bpy.data.objects.new("Cam", cam_data); scene.collection.objects.link(cam); scene.camera = cam

    def shot(name, loc, target=(0, 0, 0.55)):
        cam.location = loc
        d = Vector(target) - Vector(loc)
        cam.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()
        scene.render.filepath = os.path.join(render_dir, name)
        bpy.ops.render.render(write_still=True)
        print("RENDERED", scene.render.filepath)

    shot("front_quarter.png", (6.2, -4.2, 1.9))
    shot("side.png", (0.0, -9.0, 0.9))
    shot("rear_quarter.png", (-6.0, 4.4, 2.0))
    shot("top.png", (0.01, 0.0, 11.0), target=(0, 0, 0))


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    out_dir = argv[0] if argv else os.path.join(os.getcwd(), "stockcar")
    render_dir = argv[1] if len(argv) > 1 else None

    bpy.ops.wm.read_factory_settings(use_empty=True)
    body = build_body()
    trim_parts = build_trim()
    lights, grille = build_lights(body)
    wheel_parts = build_wheel()
    export_car(body, trim_parts, lights, grille, wheel_parts, out_dir)
    interior = build_interior()
    steering = build_steering()
    export_interior(interior, steering, out_dir)
    if render_dir:
        render_previews(body, trim_parts, lights, grille, wheel_parts, render_dir)
        render_interior_preview(interior, steering, render_dir)


main()
