"""
OpenOval: Source - generates original textures for track furniture (no third-party content).

    blender --background --factory-startup --python build_textures.py -- <Assets/materials/openoval>

Writes fence/chainlink_color.png and fence/chainlink_trans.png: a galvanised chain-link mesh, one 512 px tile
covering 0.5 m (ten diamonds), with a translucency mask (white = wire, black = gap) for alpha testing.
"""

import bpy, math, os, sys

SIZE = 512
DIAMONDS = 10          # per tile, each way
WIRE = 0.085           # wire half-thickness, in diamond cells


def save(name, pixels, path):
    img = bpy.data.images.new(name, SIZE, SIZE, alpha=False)
    img.pixels = pixels
    img.filepath_raw = path
    img.file_format = 'PNG'
    img.save()
    print("WROTE", path)


def main():
    out = sys.argv[sys.argv.index("--") + 1]
    os.makedirs(os.path.join(out, "fence"), exist_ok=True)
    color, trans = [], []
    for py in range(SIZE):
        for px in range(SIZE):
            u = (px + 0.5) / SIZE * DIAMONDS
            v = (py + 0.5) / SIZE * DIAMONDS
            # Two families of diagonal wires make the diamonds; distance to the nearest wire of each.
            d1 = abs(((u + v) % 1.0) - 0.5)
            d2 = abs(((u - v) % 1.0) - 0.5)
            d = 0.5 - max(d1, d2)              # 0 on a wire centre line
            wire = d < WIRE
            # Round-ish wire shading: brighter along the centre, darker at the edges.
            shade = 0.45 + 0.35 * (1.0 - d / WIRE) if wire else 0.0
            color += [shade, shade, shade * 1.03, 1.0]
            m = 1.0 if wire else 0.0
            trans += [m, m, m, 1.0]
    save("chainlink_color", color, os.path.join(out, "fence", "chainlink_color.png"))
    save("chainlink_trans", trans, os.path.join(out, "fence", "chainlink_trans.png"))


main()
