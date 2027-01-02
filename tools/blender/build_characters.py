"""Builds every fighter and enemy as a skinned, animated glTF.
Run: blender -b -P tools/blender/build_characters.py   (writes art/characters/*.glb)
Blender axes: +X right, +Y forward (becomes -Z in Godot), +Z up."""
import bpy, math, os, random, sys
from mathutils import Vector, Matrix, Euler, Quaternion

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "art", "characters")
BODY, CLOTH, GLOW, METAL = 0, 1, 2, 3
FPS = 30

def V(*a): return Vector(a)
def rgb(h): return tuple(int(h[i:i + 2], 16) / 255 for i in (0, 2, 4))
def mix(a, b, k): return tuple(a[i] + (b[i] - a[i]) * k for i in range(3))
BLACK = rgb("0c0a12")

# name: (head, neck, parent)
BONES = {
    "root": ((0, 0, 0), (0, 0, .2), None),
    "hips": ((0, 0, .95), (0, 0, 1.08), "root"),
    "chest": ((0, 0, 1.08), (0, 0, 1.44), "hips"),
    "head": ((0, 0, 1.44), (0, 0, 1.86), "chest"),
    "tail1": ((0, -.1, 1.0), (0, -.18, .62), "hips"),
    "tail2": ((0, -.18, .62), (0, -.24, .22), "tail1"),
    "float": ((0, 0, 1.2), (0, 0, 1.5), "root"),
}
for side, s in (("R", 1), ("L", -1)):
    BONES["arm." + side] = ((s * .19, 0, 1.37), (s * .28, 0, 1.09), "chest")
    BONES["fore." + side] = ((s * .28, 0, 1.09), (s * .33, .02, .82), "arm." + side)
    BONES["weapon." + side] = ((s * .34, .03, .77), (s * .34, .33, .77), "fore." + side)
    BONES["thigh." + side] = ((s * .1, 0, .95), (s * .12, .01, .52), "hips")
    BONES["shin." + side] = ((s * .12, .01, .52), (s * .13, -.01, .08), "thigh." + side)
    BONES["side." + side] = ((s * .15, 0, 1.0), (s * .26, -.04, .45), "hips")


def lift(z):
    """Stretches everything below the waist; applied to meshes and bones alike."""
    return z * 1.2 if z < .95 else z + .95 * .2

HEAD = .7      # head and hair are authored large, then scaled about the neck

class Mesh:
    def __init__(self, bulk=1.0):
        self.v, self.f, self.m, self.c, self.w, self.wob = [], [], [], [], [], []
        self.bulk = bulk

    def add(self, verts, faces, mat, color, weight, wobble=0.0):
        """color and weight may be values or functions of the vertex position."""
        base = len(self.v)
        for p in verts:
            p = Vector(p)
            self.v.append(p)
            self.c.append(color(p) if callable(color) else color)
            self.w.append(weight(p) if callable(weight) else dict(weight) if isinstance(weight, dict) else {weight: 1.0})
            self.wob.append(wobble(p) if callable(wobble) else wobble)
        for f in faces:
            self.f.append([base + i for i in f])
            self.m.append(mat)

    # -- primitives ---------------------------------------------------------
    def tube(self, a, b, r0, r1, mat, color, weight, seg=14, caps=True):
        a, b = Vector(a), Vector(b)
        axis = (b - a).normalized()
        x = axis.orthogonal().normalized()
        y = axis.cross(x)
        rings = []
        if caps: rings.append((a - axis * r0 * .7, r0 * .5))
        rings += [(a, r0), (a.lerp(b, .5), (r0 + r1) / 2), (b, r1)]
        if caps: rings.append((b + axis * r1 * .7, r1 * .5))
        verts = [c + (x * math.cos(i * math.tau / seg) + y * math.sin(i * math.tau / seg)) * r for c, r in rings for i in range(seg)]
        faces = []
        for j in range(len(rings) - 1):
            for i in range(seg):
                p, q = j * seg + i, j * seg + (i + 1) % seg
                faces.append([p, q, q + seg, p + seg])
        faces.append([i for i in range(seg)][::-1])
        faces.append([(len(rings) - 1) * seg + i for i in range(seg)])
        self.add(verts, faces, mat, color, weight)

    def ball(self, c, r, mat, color, weight, seg=12, scale=(1, 1, 1)):
        c = Vector(c)
        rows = max(5, seg // 2 + 1)
        verts, faces = [], []
        for j in range(rows + 1):
            t = math.pi * j / rows
            for i in range(seg):
                a = math.tau * i / seg
                verts.append(c + V(math.sin(t) * math.cos(a) * scale[0], math.sin(t) * math.sin(a) * scale[1], -math.cos(t) * scale[2]) * r)
        for j in range(rows):
            for i in range(seg):
                p, q = j * seg + i, j * seg + (i + 1) % seg
                faces.append([p, q, q + seg, p + seg])
        self.add(verts, faces, mat, color, weight)

    def loft(self, pts, radii, mat, color, weights, seg=14, cap=True):
        """One continuous skin through a list of points, so limbs bend smoothly without seams."""
        pts = [Vector(p) for p in pts]
        n = len(pts)
        verts, faces, ws, x = [], [], [], None
        rows = []
        for j in range(n):
            d = (pts[min(j + 1, n - 1)] - pts[max(j - 1, 0)]).normalized()
            x = d.orthogonal().normalized() if x is None else (x - d * x.dot(d)).normalized()
            rows.append((pts[j], x.copy(), d.cross(x), radii[j], weights[j]))
        if cap:
            a, b = rows[0], rows[-1]
            da, db = (pts[1] - pts[0]).normalized(), (pts[-1] - pts[-2]).normalized()
            rows = [(a[0] - da * a[3] * .6, a[1], a[2], a[3] * .55, a[4])] + rows + [(b[0] + db * b[3] * .6, b[1], b[2], b[3] * .55, b[4])]
        for c, x, y, r, w in rows:
            for i in range(seg):
                a = math.tau * i / seg
                verts.append(c + (x * math.cos(a) + y * math.sin(a)) * r)
                ws.append(w)
        for j in range(len(rows) - 1):
            for i in range(seg):
                p, q = j * seg + i, j * seg + (i + 1) % seg
                faces.append([p, q, q + seg, p + seg])
        faces.append([i for i in range(seg)][::-1])
        faces.append([(len(rows) - 1) * seg + i for i in range(seg)])
        base = len(self.v)
        self.add(verts, faces, mat, color, "root")
        for i, w in enumerate(ws):
            self.w[base + i] = {w: 1.0} if isinstance(w, str) else w

    def lock(self, pts, width, mat, c0, c1, weight, flat=.45, wobble=0.0, rows=7, seg=6):
        """A curved, tapering strand along a smooth curve through pts (hair, flames, cloth tongues)."""
        pts = [Vector(p) for p in pts]
        ext = [pts[0] * 2 - pts[1]] + pts + [pts[-1] * 2 - pts[-2]]
        def curve(t):
            k = min(int(t * (len(pts) - 1)), len(pts) - 2)
            u = t * (len(pts) - 1) - k
            a, b, c, d = ext[k:k + 4]
            return (b * 2 + (c - a) * u + (a * 2 - b * 5 + c * 4 - d) * u * u + (b * 3 - a - c * 3 + d) * u * u * u) * .5
        verts, faces, ks, x = [], [], [], None
        for j in range(rows):
            t = j / rows
            d = (curve(min(1, t + .05)) - curve(max(0, t - .05))).normalized()
            if x is None:
                x = d.cross(curve(0) - V(0, 0, 1.66))
                if x.length < .001: x = d.orthogonal()
            x = (x - d * x.dot(d)).normalized()
            y = d.cross(x)
            r = width * (.55 + .45 * math.sin(math.pi * min(1, t * 1.7))) * (1 - t) ** .55
            for i in range(seg):
                a = math.tau * i / seg
                verts.append(curve(t) + (x * math.cos(a) + y * math.sin(a) * flat) * r)
                ks.append(t)
        verts.append(curve(1)); ks.append(1.0)
        for j in range(rows - 1):
            for i in range(seg):
                p, q = j * seg + i, j * seg + (i + 1) % seg
                faces.append([p, q, q + seg, p + seg])
        for i in range(seg):
            faces.append([(rows - 1) * seg + i, (rows - 1) * seg + (i + 1) % seg, rows * seg])
        faces.append([i for i in range(seg)][::-1])
        base = len(self.v)
        self.add(verts, faces, mat, c0, weight)
        for i, k in enumerate(ks):
            self.c[base + i] = mix(c0, c1, k)
            self.wob[base + i] = wobble * k * k

    def restyle(self):
        """Anime proportions: a smaller head and longer legs."""
        neck = V(0, 0, 1.47)
        for i, p in enumerate(self.v):
            head = self.w[i].get("head", 0)
            if head > 0: p = p.lerp(neck + (p - neck) * HEAD, head)
            self.v[i] = V(p.x, p.y, lift(p.z))

    def shard(self, base, tip, width, mat, c0, c1, weight, flat=.45, sides=4, wobble=0.0, belly=.3):
        """Faceted spike from base to tip with a colour gradient."""
        base, tip = Vector(base), Vector(tip)
        axis = tip - base
        n = axis.normalized()
        x = n.cross(V(0, 1, 0))
        if x.length < .01: x = V(1, 0, 0)
        x.normalize()
        y = n.cross(x)
        mid = base + axis * belly
        ring = [mid + (x * math.cos(i * math.tau / sides) + y * math.sin(i * math.tau / sides) * flat) * width for i in range(sides)]
        verts = [base] + ring + [tip]
        faces = []
        for i in range(sides):
            j = (i + 1) % sides
            faces += [[0, 1 + j, 1 + i], [1 + i, 1 + j, sides + 1]]
        length = max(axis.length, .001)
        k = lambda p: max(0, min(1, (p - base).dot(n) / length))
        self.add(verts, faces, mat, lambda p: mix(c0, c1, k(p)), weight, lambda p: wobble * k(p))

    def ribbon(self, pts, widths, mat, c0, c1, weight, side=(1, 0, 0), wobble=0.0):
        side = Vector(side).normalized()
        verts, faces = [], []
        for i, p in enumerate(pts):
            p = Vector(p)
            w = widths[i] if isinstance(widths, (list, tuple)) else widths
            verts += [p - side * w, p + side * w]
        for i in range(len(pts) - 1):
            a = i * 2
            faces.append([a, a + 1, a + 3, a + 2])
        n = len(pts) - 1
        ks = [i / n for i in range(len(pts)) for _ in (0, 1)]
        base = len(self.v)
        self.add(verts, faces, mat, (0, 0, 0), weight, 0)
        for i, k in enumerate(ks):
            self.c[base + i] = mix(c0, c1, k)
            self.wob[base + i] = wobble * k

    def ring(self, c, radius, thick, mat, color, weight, tilt=(0, 0, 0), seg=28, gap=0.0, wobble=0.0):
        c = Vector(c)
        rot = Euler(tilt).to_matrix()
        verts, faces = [], []
        count = int(seg * (1 - gap))
        for i in range(count + 1):
            a = math.tau * i / seg
            d = V(math.cos(a), math.sin(a), 0)
            for j in range(4):
                b = math.tau * j / 4
                verts.append(c + rot @ (d * (radius + math.cos(b) * thick) + V(0, 0, math.sin(b) * thick)))
        for i in range(count):
            for j in range(4):
                p, q = i * 4 + j, i * 4 + (j + 1) % 4
                faces.append([p, q, q + 4, p + 4])
        self.add(verts, faces, mat, color, weight, wobble)

    def build(self, name, arm):
        me = bpy.data.meshes.new(name)
        me.from_pydata(self.v, [], self.f)
        for i, mname in enumerate(("body", "cloth", "glow", "metal")):
            me.materials.append(material(mname))
        me.update()
        shade = []
        for i, vert in enumerate(me.vertices):
            up = max(-1.0, min(1.0, vert.normal.z))
            height = max(0.0, min(1.0, vert.co.z / 1.4))
            shade.append((.86 + .16 * up) * (.8 + .2 * height))
        col = me.color_attributes.new("Col", "FLOAT_COLOR", "CORNER")
        uv = me.uv_layers.new(name="UVMap")
        for pi, poly in enumerate(me.polygons):
            poly.material_index = self.m[pi]
            poly.use_smooth = True
            for li in poly.loop_indices:
                vi = me.loops[li].vertex_index
                c = self.c[vi]
                k = 1.0 if self.m[pi] == GLOW else shade[vi]
                col.data[li].color = (srgb(min(1, c[0] * k)), srgb(min(1, c[1] * k)), srgb(min(1, c[2] * k)), 1)
                uv.data[li].uv = (self.wob[vi], 0)
        # Smooth everywhere, keeping only real creases (blades, plates, hems) crisp.
        me.use_auto_smooth = True
        me.auto_smooth_angle = math.radians(52)
        ob = bpy.data.objects.new(name, me)
        bpy.context.collection.objects.link(ob)
        groups = {}
        for i, weights in enumerate(self.w):
            for bone, value in weights.items():
                if bone not in groups: groups[bone] = ob.vertex_groups.new(name=bone)
                groups[bone].add([i], value, "REPLACE")
        ob.parent = arm
        mod = ob.modifiers.new("skin", "ARMATURE")
        mod.object = arm
        return ob

def srgb(c): return c / 12.92 if c <= .04045 else ((c + .055) / 1.055) ** 2.4

def material(name):
    m = bpy.data.materials.get(name)
    if m: return m
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nodes = m.node_tree.nodes
    attr = nodes.new("ShaderNodeAttribute")
    attr.attribute_name = "Col"
    m.node_tree.links.new(attr.outputs["Color"], nodes["Principled BSDF"].inputs["Base Color"])
    return m

def tail_weight(p):
    """Coat tails bend smoothly from hips to the two tail bones."""
    z = p.z
    if z > .95: return {"hips": 1.0}
    if z > .65:
        k = (.95 - z) / .3
        return {"hips": 1 - k, "tail1": k}
    k = min(1, (.65 - z) / .3)
    return {"tail1": 1 - k, "tail2": k}

def side_weight(side):
    return lambda p: {"hips": 1.0} if p.z > .97 else {"hips": max(0, (p.z - .8) / .17), "side." + side: 1 - max(0, (p.z - .8) / .17)}


# -- shared body --------------------------------------------------------------
GOLD = rgb("e6c26a")

def palette(S):
    coat_ = rgb(S["coat"])
    return dict(
        skin=rgb(S.get("skin", "8e7896")), suit=mix(rgb(S.get("suit", "1a1622")), (.72, .66, .86), .1), coat=coat_, hem=rgb(S["hem"]),
        accent=rgb(S["color"]), accent2=rgb(S["accent2"]), trim=rgb(S.get("edge", "e6c26a")),
        plate=rgb(S.get("plate", "2c2636")), leather=rgb("231d2c"))

def rings(m, sections, mat, color, seg=20, a0=0.0, a1=math.tau):
    """A skin through horizontal ellipses: (z, half width, half depth, forward offset, weights).
    a is measured from straight ahead, so a0/a1 can leave the front open."""
    closed = a1 - a0 >= math.tau - .001
    n = seg if closed else seg + 1
    verts, faces, ws = [], [], []
    for z, rx, ry, y, w in sections:
        for i in range(n):
            a = a0 + (a1 - a0) * i / seg
            verts.append(V(-math.sin(a) * rx, math.cos(a) * ry + y, z))
            ws.append(w)
    for j in range(len(sections) - 1):
        for i in range(seg):
            p, q = j * n + i, j * n + ((i + 1) % n if closed else i + 1)
            faces.append([p, q, q + n, p + n])
    if closed:
        faces.append([i for i in range(n)][::-1])
        faces.append([(len(sections) - 1) * n + i for i in range(n)])
    base = len(m.v)
    m.add(verts, faces, mat, color, "root")
    for i, w in enumerate(ws):
        m.w[base + i] = {w: 1.0} if isinstance(w, str) else w

def plate(m, pts, depth, mat, color, weight, edge=None, inset=.72):
    """A bevelled armour plate over a convex outline, raised away from the body."""
    pts = [Vector(p) for p in pts]
    c = sum(pts, Vector()) / len(pts)
    n = (pts[1] - pts[0]).cross(pts[2] - pts[0]).normalized()
    out = V(c.x, c.y, 0)
    if n.dot(out) < 0:
        pts.reverse(); n = -n
    k = len(pts)
    top = [c + (p - c) * inset + n * depth for p in pts]
    m.add(pts + top, [[i, (i + 1) % k, k + (i + 1) % k, k + i] for i in range(k)], mat, edge or color, weight)
    m.add(top, [list(range(k))], mat, color, weight)

def both(fn):
    for side, s in (("R", 1), ("L", -1)): fn(side, s)

HEAD_RINGS = [(1.472, .022, .022, .118), (1.5, .078, .088, .078), (1.54, .128, .14, .038), (1.59, .168, .176, .012),
              (1.66, .19, .194, 0), (1.74, .188, .196, -.006), (1.81, .156, .168, -.008), (1.852, .092, .104, -.008), (1.872, .02, .022, -.008)]

def face_y(x, z):
    """Forward position of the face surface at (x, z), so features sit on the skin."""
    for a, b in zip(HEAD_RINGS, HEAD_RINGS[1:]):
        if a[0] <= z <= b[0]:
            k = (z - a[0]) / (b[0] - a[0])
            rx, ry, y = (a[i] + (b[i] - a[i]) * k for i in (1, 2, 3))
            return y + ry * math.sqrt(max(0, 1 - (x / rx) ** 2))
    return .19

def head(m, S, P):
    skin = P["skin"]
    rings(m, [(z, rx, ry, y, "head") for z, rx, ry, y in HEAD_RINGS], BODY, skin, seg=24)
    rings(m, [(1.40, .07, .066, -.012, "chest"), (1.47, .058, .056, -.006, {"chest": .5, "head": .5}), (1.56, .06, .06, 0, "head")], BODY, mix(skin, BLACK, .25), seg=12)
    if S.get("faceless"):
        # A blank mask with two lit slits.
        lit = mix(rgb(S["color"]), (1, 1, 1), .35)
        for s in (-1, 1):
            m.add([(x, face_y(x, z) + .006, z) for x, z in ((s * .03, 1.642), (s * .07, 1.668), (s * .138, 1.682), (s * .1, 1.648), (s * .055, 1.634))], [[0, 1, 2, 3, 4]], GLOW, lit, "head")
        return
    def patch(points, mat, color, lift_=.004):
        m.add([(x, face_y(x, z) + lift_, z) for x, z in points], [list(range(len(points)))], mat, color, "head")
    eye = rgb(S.get("eyes", S["color"]))
    for s in (-1, 1):
        patch([(s * .03, 1.638), (s * .058, 1.666), (s * .1, 1.674), (s * .132, 1.66), (s * .108, 1.632), (s * .064, 1.624)], GLOW, (.95, .95, 1), .005)
        patch([(s * .058, 1.628), (s * .06, 1.662), (s * .082, 1.671), (s * .102, 1.66), (s * .1, 1.633), (s * .08, 1.625)], GLOW, mix(eye, (1, 1, 1), .15), .008)
        patch([(s * .072, 1.64), (s * .074, 1.658), (s * .09, 1.658), (s * .088, 1.64)], CLOTH, BLACK, .01)
        patch([(s * .026, 1.64), (s * .055, 1.674), (s * .104, 1.686), (s * .142, 1.664), (s * .104, 1.673), (s * .058, 1.663)], CLOTH, BLACK, .012)
        patch([(s * .03, 1.694), (s * .075, 1.72), (s * .138, 1.706), (s * .136, 1.694), (s * .075, 1.703), (s * .034, 1.682)], CLOTH, mix(rgb(S["color"]), BLACK, .45), .008)
        m.ball((s * .188, -.005, 1.635), .036, BODY, skin, "head", seg=8, scale=(.5, .8, 1.15))
    nose = face_y(0, 1.6)
    m.add([(0, nose + .002, 1.652), (-.018, nose - .004, 1.594), (0, nose + .024, 1.59), (.018, nose - .004, 1.594)], [[0, 1, 2], [0, 2, 3], [2, 1, 3]], BODY, mix(skin, (1, 1, 1), .06), "head")
    patch([(-.034, 1.553), (0, 1.558), (.034, 1.553), (0, 1.545)], CLOTH, mix(skin, BLACK, .6), .004)

def hand(m, S, side, s, skin):
    """Gloved fist with knuckles and thumb."""
    b = S.get("bulk", 1.0) * 1.12
    w = V(*BONES["fore." + side][1])
    palm = w + V(s * .01, .012, -.048)
    bone = "fore." + side
    m.ball(palm, .047 * b, CLOTH, skin, bone, seg=10, scale=(.85, 1.05, 1.1))
    for i in range(4):
        a = palm + V(0, .028 * b, (.03 - i * .022) * b)
        m.tube(a, a + V(-s * .012, .028 * b, -.008), .012 * b, .01 * b, CLOTH, skin, bone, seg=6)
        m.tube(a + V(-s * .012, .028 * b, -.008), a + V(-s * .04 * b, .006, -.012), .01 * b, .009 * b, CLOTH, skin, bone, seg=6)
    m.tube(palm + V(-s * .02, .01, .03), palm + V(-s * .045 * b, .045, -.005), .014 * b, .01 * b, CLOTH, skin, bone, seg=6)

def body(m, S):
    b = S.get("bulk", 1.0)
    P = palette(S)
    fem = S.get("female", False)
    suit, coat_, hem, trim, plate_c, leather = P["suit"], P["coat"], P["hem"], P["trim"], P["plate"], P["leather"]
    sw = .93 if fem else 1.0
    head(m, S, P)
    # Torso: broad shoulders tapering to a narrow waist.
    waist = .084 if fem else .094
    hipw = .128 if fem else .112
    torso = [(.90, .085, .072, 0, "hips"), (.97, hipw, .088, 0, "hips"), (1.06, waist, .07, 0, "hips"),
             (1.12, waist * 1.02, .072, 0, {"hips": .5, "chest": .5}), (1.21, .128 * sw, .094, .004, "chest"),
             (1.30, .168 * sw, .112, .008, "chest"), (1.37, .185 * sw, .1, 0, "chest"), (1.42, .14 * sw, .078, -.004, "chest"), (1.455, .062, .056, -.006, "chest")]
    rings(m, [(z, rx * b, ry * b, y, w) for z, rx, ry, y, w in torso], BODY, suit)
    if fem:
        both(lambda side, s: m.ball((s * .062, .072 * b, 1.27), .056, BODY, suit, "chest", seg=12, scale=(1, .9, .95)))

    # Jacket in the element colour, open down the front.
    jacket = [(1.08, waist * 1.16, .086, 0, "hips"), (1.2, .14 * sw, .106, .004, "chest"), (1.3, .182 * sw, .126, .006, "chest"),
              (1.375, .199 * sw, .114, -.002, "chest"), (1.428, .155 * sw, .09, -.006, "chest"), (1.465, .078, .07, -.01, "chest")]
    rings(m, [(z, rx * b, ry * b, y, w) for z, rx, ry, y, w in jacket], CLOTH, coat_, seg=18, a0=.62, a1=math.tau - .62)
    def lapel(side, s):
        line = []
        for z, rx, ry, y, w in jacket[:5]:
            line.append((s * math.sin(.62) * rx * b, math.cos(.62) * ry * b + y + .012, z))
        m.ribbon(line, [.012, .022, .038, .036, .02], CLOTH, hem, hem, "chest", side=(1, 0, 0))
        m.ribbon([(x - s * .02, y + .008, z) for x, y, z in line], .006, METAL, trim, trim, "chest")
        # Stand-up collar flaring behind the jaw.
        tall = S.get("collar", 1.0)
        plate(m, [(s * .05 * b, -.085, 1.42), (s * .17 * b, -.05, 1.41), (s * (.2 * b), -.085, 1.42 + .17 * tall), (s * .07, -.115, 1.47 + .05 * tall)], .016, CLOTH, coat_, "chest", edge=trim, inset=.8)
        # Cross straps and a collar clasp.
        m.ribbon([(s * .12 * b, .1 * b, 1.38), (s * .04, .128 * b, 1.27), (-s * .05 * b, .095 * b, 1.15)], .013, CLOTH, leather, leather, "chest")
        m.ball((s * .075 * b, .112 * b, 1.375), .018, METAL, trim, "chest", seg=8)
    both(lapel)
    # Breastplate and abdomen plates.
    armour = S.get("armour", .6)
    def chest(side, s):
        plate(m, [(s * .012, .118 * b, 1.35), (s * .11 * b, .104 * b, 1.355), (s * .13 * b, .1 * b, 1.28), (s * .05, .124 * b, 1.23), (s * .012, .126 * b, 1.25)], .014 + .014 * armour, METAL, plate_c, "chest", edge=mix(plate_c, trim, .55))
    both(chest)
    plate(m, [(0, .136 * b, 1.33), (-.028, .134 * b, 1.29), (0, .136 * b, 1.245), (.028, .134 * b, 1.29)], .02, GLOW, mix(P["accent"], (1, 1, 1), .35), "chest", edge=trim, inset=.55)
    for k, z in enumerate((1.19, 1.135)):
        w = (.062 - k * .01) * b
        plate(m, [(-w, .086 * b, z + .022), (w, .086 * b, z + .022), (w * .8, .086 * b, z - .016), (0, .093 * b, z - .028), (-w * .8, .086 * b, z - .016)], .01, METAL if armour > .4 else CLOTH, plate_c, {"hips": .5, "chest": .5}, edge=mix(plate_c, (0, 0, 0), .4))
    # Belt, buckle, pouch and hanging hip plates.
    rings(m, [(z, (waist + .022) * b, .094 * b, 0, "hips") for z in (1.03, 1.085)], CLOTH, leather, seg=20)
    rings(m, [(z, (waist + .03) * b, .102 * b, 0, "hips") for z in (1.05, 1.064)], METAL, trim, seg=20)
    plate(m, [(-.045, .1 * b, 1.09), (.045, .1 * b, 1.09), (.032, .104 * b, 1.035), (0, .106 * b, 1.012), (-.032, .104 * b, 1.035)], .022, METAL, trim, "hips", edge=mix(trim, (0, 0, 0), .35), inset=.6)
    m.ball((0, .128 * b, 1.058), .017, GLOW, P["accent"], "hips", seg=8)
    m.ball((-.1 * b, .078 * b, 1.01), .038, CLOTH, leather, "hips", seg=8, scale=(1, .7, 1.15))
    def tasset(side, s):
        plate(m, [(s * .07 * b, .095 * b, 1.035), (s * .15 * b, .055 * b, 1.035), (s * .18 * b, .06 * b, .86), (s * .12 * b, .11 * b, .81)], .018, METAL if armour > .4 else CLOTH, coat_, side_weight(side), edge=trim, inset=.8)
    both(tasset)
    plate(m, [(-.052, .098 * b, 1.02), (.052, .098 * b, 1.02), (.036, .12 * b, .8), (0, .125 * b, .74), (-.036, .12 * b, .8)], .008, CLOTH, coat_, "hips", edge=trim, inset=.82)

    def limbs(side, s):
        a0, a1 = V(*BONES["arm." + side][0]), V(*BONES["fore." + side][0])
        a2 = V(*BONES["fore." + side][1])
        arm, fore = "arm." + side, "fore." + side
        elbow = {arm: .5, fore: .5}
        # Arm and sleeve.
        m.loft([a0 + V(-s * .03, 0, .015), a0, a0.lerp(a1, .45), a0.lerp(a1, .9), a1, a1.lerp(a2, .18), a1.lerp(a2, .6), a2],
               [.05 * b, .066 * b * sw, .052 * b, .042 * b, .042 * b, .05 * b, .04 * b, .03 * b], BODY, suit,
               [{"chest": .5, arm: .5}, arm, arm, arm, elbow, fore, fore, fore])
        m.loft([a0 + V(-s * .035, 0, .02), a0 + V(s * .004, 0, -.005), a0.lerp(a1, .45), a0.lerp(a1, .82)],
               [.062 * b, .079 * b * sw, .063 * b, .056 * b], CLOTH, coat_, [{"chest": .5, arm: .5}, arm, arm, arm], cap=False)
        m.ring(a0.lerp(a1, .82), .056 * b, .009, METAL, trim, arm, tilt=(0, s * -.31, 0), seg=14)
        # Bracer flaring over the wrist, with an elbow point.
        m.loft([a1.lerp(a2, .22), a1.lerp(a2, .5), a1.lerp(a2, .92)], [.052 * b, .056 * b, .047 * b], METAL, plate_c, [fore, fore, fore], cap=False)
        m.ring(a1.lerp(a2, .24), .055 * b, .009, METAL, trim, fore, tilt=(0, s * -.18, 0), seg=14)
        m.ring(a1.lerp(a2, .9), .05 * b, .011, METAL, trim, fore, tilt=(0, s * -.18, 0), seg=14)
        o = V(s * .052 * b, 0, 0)
        plate(m, [a1.lerp(a2, .06) + o * 1.5 + V(0, -.02, 0), a1.lerp(a2, .45) + o + V(0, .04, 0), a1.lerp(a2, .85) + o * .8, a1.lerp(a2, .45) + o + V(0, -.05, 0)], .018, METAL, coat_, fore, edge=trim, inset=.65)
        m.ball(a1.lerp(a2, .55) + o * 1.25, .014, GLOW, P["accent"], fore, seg=6)
        hand(m, S, side, s, leather)
        plate(m, [a2 + V(s * .05, -.02, -.01), a2 + V(s * .052, .035, -.02), a2 + V(s * .045, .04, -.07), a2 + V(s * .045, -.02, -.065)], .012, METAL, plate_c, fore, edge=trim)
        # Leg: trousers, thigh plate, knee guard and tall boot.
        t0, t1 = V(*BONES["thigh." + side][0]), V(*BONES["shin." + side][0])
        t2 = V(*BONES["shin." + side][1])
        thigh, shin = "thigh." + side, "shin." + side
        m.loft([t0 + V(0, 0, .03), t0, t0.lerp(t1, .35), t0.lerp(t1, .86), t1, t1.lerp(t2, .18), t1.lerp(t2, .42), t2],
               [.078 * b, .096 * b, .084 * b, .058 * b, .056 * b, .07 * b, .064 * b, .038 * b], BODY, suit,
               ["hips", {"hips": .35, thigh: .65}, thigh, thigh, {thigh: .5, shin: .5}, shin, shin, shin])
        m.ring(t0.lerp(t1, .52), .069 * b, .01, CLOTH, leather, thigh, seg=14)
        m.ring(t0.lerp(t1, .62), .063 * b, .008, CLOTH, leather, thigh, seg=14)
        plate(m, [t0.lerp(t1, .2) + V(s * .07 * b, .045, 0), t0.lerp(t1, .22) + V(s * .09 * b, -.01, 0), t0.lerp(t1, .75) + V(s * .062 * b, .005, 0), t0.lerp(t1, .66) + V(s * .05 * b, .045, 0)], .012, METAL, plate_c, thigh, edge=trim)
        k = t1 + V(0, .055 * b, 0)
        plate(m, [k + V(0, .004, .115), k + V(.052 * b, -.004, .035), k + V(.036 * b, .004, -.055), k + V(-.036 * b, .004, -.055), k + V(-.052 * b, -.004, .035)], .03, METAL, coat_ if armour > .4 else plate_c, shin, edge=trim, inset=.55)
        m.loft([t1.lerp(t2, .2), t1.lerp(t2, .46), t1.lerp(t2, .8), t2 + V(0, 0, -.02)], [.071 * b, .068 * b, .049 * b, .047 * b], CLOTH, leather, [shin] * 4, cap=False)
        m.ring(t1.lerp(t2, .2), .074 * b, .012, METAL, trim, shin, seg=16)
        plate(m, [t1.lerp(t2, .22) + V(0, .074 * b, .04), t1.lerp(t2, .42) + V(.04 * b, .062 * b, 0), t1.lerp(t2, .88) + V(.016, .05 * b, 0), t1.lerp(t2, .88) + V(-.016, .05 * b, 0), t1.lerp(t2, .42) + V(-.04 * b, .062 * b, 0)], .016, METAL, plate_c, shin, edge=mix(plate_c, trim, .6))
        m.ring(t2 + V(0, 0, .025), .052 * b, .009, CLOTH, coat_, shin, seg=12)
        x = t2.x
        rings_foot = [(-.062, .036, .052, .02), (.0, .05, .06, .018), (.075, .05, .044, .0), (.145, .03, .024, -.014)]
        verts, faces, seg = [], [], 12
        for y, rx, rz, dz in rings_foot:
            for i in range(seg):
                a = math.tau * i / seg
                z = t2.z - .03 + dz + math.sin(a) * rz
                verts.append(V(x + math.cos(a) * rx * b, y, max(t2.z - .078, z)))
        for j in range(len(rings_foot) - 1):
            for i in range(seg):
                p, q = j * seg + i, j * seg + (i + 1) % seg
                faces.append([q, p, p + seg, q + seg])
        faces += [[i for i in range(seg)], [(len(rings_foot) - 1) * seg + i for i in range(seg)][::-1]]
        m.add(verts, faces, CLOTH, leather, shin)
        m.ribbon([(x, .02, t2.z + .036), (x, .09, t2.z + .004), (x, .148, t2.z - .036)], [.03, .028, .012], METAL, trim, trim, shin)
    both(limbs)

def coat(m, S, length=1.0, ragged=0.0, open_front=True):
    """The long split coat: pointed tails, a contrasting lining and edged hems."""
    b = S.get("bulk", 1.0)
    P = palette(S)
    c0, c1, trim = P["coat"], P["hem"], P["trim"]
    rnd = random.Random(S["name"])
    low = 1.02 - .82 * length

    def panel(a_from, a_to, weight, flare, bottom, point, cols=10, rows=9):
        """a is measured from straight ahead (0) round to the back (pi)."""
        verts = []
        jag = [rnd.random() for _ in range(cols + 1)]
        for j in range(rows + 1):
            k = j / rows
            for i in range(cols + 1):
                u = i / cols
                a = a_from + (a_to - a_from) * u
                a = (a_from + a_to) / 2 + (a - (a_from + a_to) / 2) * (1 - .18 * k ** 2)      # tails separate toward the hem
                fold = 1 + .09 * k * math.cos(u * math.pi * 5)
                rx = (.118 + flare * k ** 1.25) * b * fold
                z = 1.05 - (1.05 - bottom) * k
                edge_rise = abs(u - point) / max(point, 1 - point)
                z += k ** 4 * (edge_rise ** 1.2 * .24 + ragged * jag[i] * .09)
                verts.append((-math.sin(a) * rx, math.cos(a) * rx * .84, z))
        faces = [[j * (cols + 1) + i, j * (cols + 1) + i + 1, (j + 1) * (cols + 1) + i + 1, (j + 1) * (cols + 1) + i] for j in range(rows) for i in range(cols)]
        base = len(m.v)
        m.add(verts, faces, CLOTH, c0, weight)
        for j in range(rows + 1):
            k = j / rows
            for i in range(cols + 1):
                vi = base + j * (cols + 1) + i
                m.c[vi] = mix(c0, c1, k ** 1.7)
                m.wob[vi] = .35 * k * k
        inner = [(x * .93, y * .93, z + .012) for x, y, z in verts]
        start = len(m.v)
        m.add(inner, [f[::-1] for f in faces], CLOTH, mix(c1, BLACK, .45), weight)
        for i in range(len(inner)): m.wob[start + i] = m.wob[base + i]
        def trim_line(points, width, mat, color, toward):
            for n in range(len(points) - 1):
                p, q = Vector(points[n][0]), Vector(points[n + 1][0])
                o1, o2 = V(p.x, p.y, 0).normalized() * .005, V(q.x, q.y, 0).normalized() * .005
                d1 = (Vector(verts[points[n][1] + toward]) - p).normalized() * width
                d2 = (Vector(verts[points[n + 1][1] + toward]) - q).normalized() * width
                m.add([p + o1, p + o1 + d1, q + o2 + d2, q + o2], [[0, 1, 2, 3]], mat, color, weight, .3 * points[n][2])
        left = [(verts[j * (cols + 1)], j * (cols + 1), j / rows) for j in range(rows + 1)]
        right = [(verts[j * (cols + 1) + cols], j * (cols + 1) + cols, j / rows) for j in range(rows + 1)]
        foot = [(verts[rows * (cols + 1) + i], rows * (cols + 1) + i, 1.0) for i in range(cols + 1)]
        trim_line(left, .022, METAL, trim, 1)
        trim_line(right, .022, METAL, trim, -1)
        trim_line(foot, .04, METAL, trim, -(cols + 1))
        # An element-lit stripe just inside the hem.
        stripe = [Vector(verts[(rows - 2) * (cols + 1) + i]) * 1.01 for i in range(cols + 1)]
        for i in range(cols):
            m.add([stripe[i], stripe[i + 1], stripe[i + 1] + V(0, 0, .016), stripe[i] + V(0, 0, .016)], [[0, 1, 2, 3]], GLOW, P["accent"], weight, .2)

    pi = math.pi
    flare = S.get("flare", .31)
    panel(pi - .78, pi + .02, tail_weight, flare, low, .6)                 # back, right of the split
    panel(pi - .02, pi + .78, tail_weight, flare, low, .4)                 # back, left of the split
    panel(.72, pi - .74, side_weight("L"), flare * .88, low + .13, .65)    # a < pi lies on -x
    panel(pi + .74, math.tau - .72, side_weight("R"), flare * .88, low + .13, .35)
    if not open_front:
        panel(-.7, .7, "hips", .1, low + .3, .5, cols=8)

def cape(m, S, length, spread):
    """A long pleated cloak from the shoulders, trimmed in gold."""
    b = S.get("bulk", 1.0)
    c0, c1, gold = rgb(S["coat"]), rgb(S["hem"]), GOLD
    cols, rows = 14, 11
    def weight(p):
        if p.z > 1.25: return {"chest": 1.0}
        if p.z > .98:
            k = (1.25 - p.z) / .27
            return {"chest": 1 - k, "hips": k}
        return tail_weight(p)
    grid = []
    for j in range(rows + 1):
        k = j / rows
        for i in range(cols + 1):
            a = math.pi + (i / cols - .5) * (2.3 + spread * k)
            fold = 1 + .13 * k * math.cos(i * math.pi / 1.75)
            r = (.2 * b + spread * .36 * k ** 1.2) * fold
            z = 1.43 - length * k + .05 * k ** 3 * math.cos(i * math.pi / 2.3)
            grid.append(V(math.sin(a) * r, math.cos(a) * r * .9 - .03 - .1 * k, z))
    faces = [[j * (cols + 1) + i, j * (cols + 1) + i + 1, (j + 1) * (cols + 1) + i + 1, (j + 1) * (cols + 1) + i] for j in range(rows) for i in range(cols)]
    base = len(m.v)
    m.add(grid, faces, CLOTH, c0, weight)
    for j in range(rows + 1):
        for i in range(cols + 1):
            vi = base + j * (cols + 1) + i
            m.c[vi] = mix(c0, c1, (j / rows) ** 1.3 if i % 4 < 2 else (j / rows) ** 2.2)
            m.wob[vi] = .5 * (j / rows) ** 2
    out = lambda p: p + V(p.x, p.y, 0).normalized() * .006
    hem = [out(grid[rows * (cols + 1) + i]) for i in range(cols + 1)]
    for i in range(cols):
        m.add([hem[i], hem[i + 1], hem[i + 1] + V(0, 0, .03), hem[i] + V(0, 0, .03)], [[0, 1, 2, 3]], METAL, gold, weight, .5)

CAPES = {"fire": (.95, .22), "nature": (.9, .2), "darkness": (1.12, .3), "light": (1.08, .24), "wind": (.8, .34), "void": (.95, .26), "catalyst": (1.15, .32), "caster": (.9, .16)}

def wisps(m, S, count=9, height=.45, seed=3):
    """Element tongues licking off the coat and shoulders."""
    rnd = random.Random(S["name"] + str(seed))
    c0 = rgb(S["color"]); c1 = rgb(S["accent2"])
    for i in range(count):
        a = math.pi + (i / max(1, count - 1) - .5) * 3.6
        z = .35 + rnd.random() * .65
        r = .2 + (1 - z) * .2
        base = V(math.sin(a) * r, math.cos(a) * r * .8, z)
        tip = base + V(math.sin(a) * .14, math.cos(a) * .14, height * (.45 + rnd.random() * .55))
        bend = base.lerp(tip, .5) + V(math.sin(a) * .09, math.cos(a) * .09, -.04)
        m.lock([base, bend, tip], .034, GLOW, c0, c1, tail_weight, flat=.25, wobble=1.0, rows=6, seg=5)


# -- hair ---------------------------------------------------------------------
def spikes(m, S, specs, c0, c1, width, wobble=0.0, mat=GLOW):
    for base, tip in specs:
        m.shard(base, tip, width, mat, c0, c1, "head", flat=.55, wobble=wobble, belly=.25)

def scalp(angle, lift, r=.19):
    return V(math.sin(angle) * math.cos(lift) * r, math.cos(angle) * math.cos(lift) * r, 1.66 + math.sin(lift) * r)

def tousle(m, S, c0, c1, length, sweep, count=34, mat=CLOTH, wob=0.0, fringe=True, sides=True):
    """Short layered anime hair: a cap, then locks flowing from a crown point."""
    rnd = random.Random(S["name"] + "hair")
    m.ball((0, -.035, 1.715), .205, mat, mix(c0, BLACK, .35), "head", seg=22, scale=(1.02, .98, .86))
    golden = 2.39996
    for i in range(count):
        a = i * golden
        up = .25 + 1.25 * ((i + .5) / count)
        if math.cos(a) > .45 and up < .8: up = .85 + rnd.random() * .2
        p = scalp(a, up, .19)
        n = (p - V(0, -.02, 1.68)).normalized()
        ln = length * (1.05 + rnd.random() * .85)
        mid = p + n * ln * .55 + sweep * ln * 1.1
        tip = p + n * ln * .55 + sweep * ln * 3.0 + V(0, 0, ln * .25)
        tone = rnd.random() * .22
        m.lock([p - n * .05, mid, tip], .07, mat, mix(c0, BLACK, tone), mix(c1, BLACK, tone * .4), "head", flat=.42, wobble=wob, rows=6, seg=5)
    # Layered nape so the back of the head is covered: it is what the chase camera sees.
    for row, (up, count_) in enumerate(((.12, 9), (-.22, 7))):
        for i in range(count_):
            a = math.pi + (i / (count_ - 1) - .5) * (2.7 - row * .5)
            p = scalp(a, up, .19)
            n = (p - V(0, -.02, 1.68)).normalized()
            ln = length * (.8 + rnd.random() * .5)
            m.lock([p - n * .04 + V(0, 0, .03), p + n * ln * .3 + V(0, 0, -ln * .35), p + n * ln * .45 + V(0, 0, -ln * .85) + sweep * ln * .5],
                   .07, mat, mix(c0, BLACK, .18), mix(c1, BLACK, .1), "head", flat=.4, wobble=wob * .5, rows=6, seg=5)
    if fringe:
        for i, x in enumerate((-.11, -.06, -.012, .04, .09, .125)):
            z = 1.752 + abs(x) * .2 + rnd.random() * .02
            m.lock([(x * .45, .1, 1.87), (x * .95 + .015, .22, 1.825), (x * 1.25 + .03, face_y(min(.16, abs(x * 1.25 + .03)), z) + .03, z)], .042, mat, c0, c1, "head", flat=.3, rows=6, seg=5)
    if sides:
        for k in (-1, 1):
            m.lock([(k * .16, .03, 1.8), (k * .215, .07, 1.68), (k * .185, .095, 1.56)], .046, mat, c0, c1, "head", flat=.4, wobble=wob * .5)

def hair(m, S):
    kind = S.get("hair")
    c0, c1 = rgb(S["color"]), rgb(S["accent2"])
    rnd = random.Random(S["name"] + "hair")
    white = (1, 1, 1)
    if kind == "flame":
        tousle(m, S, rgb("c8140a"), rgb("ff6a1a"), .17, V(0, -.05, .03), wob=.5)
    elif kind == "frost":
        tousle(m, S, rgb("c8dcf8"), white, .16, V(.03, -.06, .015))
    elif kind == "bolt":
        tousle(m, S, rgb("d89a00"), rgb("fff070"), .19, V(0, -.03, .11), count=38, mat=CLOTH, wob=.25)
        for a, h in ((-.6, .3), (0, .37), (.7, .3), (2.6, .26), (3.6, .26)):
            p = scalp(a, 1.0, .18)
            m.lock([p, p + V(math.sin(a) * .07, math.cos(a) * .05 - .04, h * .55), p + V(math.sin(a) * .06, -.1, h)], .055, GLOW, c0, c1, "head", flat=.4)
    elif kind == "leaf":
        tousle(m, S, rgb("1f7a2a"), rgb("8af050"), .14, V(-.03, -.06, .045))
        for i in range(7):
            a = math.pi * .55 + i / 6 * math.pi * .9
            p = scalp(a, .75, .2)
            n = (p - V(0, 0, 1.68)).normalized()
            m.shard(p, p + n * .17 + V(0, -.05, .05), .06, CLOTH, rgb("1d5a25"), c0, "head", flat=.16, wobble=.25, belly=.45)
    elif kind == "shadow":
        tousle(m, S, rgb("3a1470"), rgb("b060ff"), .18, V(-.05, -.05, .05), wob=.35)
    elif kind == "waves":
        # A wavy bob with two long tresses that ripple like water.
        deep, foam = rgb("3a78e0"), rgb("d8f4ff")
        tousle(m, S, deep, foam, .13, V(.06, -.06, -.04), count=30, sides=False)
        for i in range(9):
            a = math.pi + (i - 4) * .34
            p = scalp(a, .35, .2)
            out = V(math.sin(a), math.cos(a), 0)
            m.lock([p, p + out * .09 + V(0, 0, -.14), p + out * .03 + V(.04, 0, -.27), p + out * .14 + V(0, -.02, -.36)], .085, CLOTH, deep, foam, "head", flat=.35, wobble=.6, rows=9)
        for k in (-1, 1):
            m.lock([(k * .17, .03, 1.78), (k * .235, .06, 1.6), (k * .17, .1, 1.46), (k * .25, .06, 1.3)], .05, CLOTH, deep, foam, "head", flat=.35, wobble=.8, rows=10)
    elif kind == "gale":
        tousle(m, S, rgb("dfe8f8"), white, .19, V(.16, -.07, .02), wob=.7)
        m.ribbon([(-.05, -.12, 1.86), (.14, -.24, 1.98), (.36, -.34, 1.9), (.5, -.42, 2.0)], [.03, .045, .03, .003], GLOW, white, c1, "head", side=(0, .2, 1), wobble=.9)
        m.ribbon([(-.1, -.14, 1.78), (-.32, -.26, 1.82), (-.46, -.34, 1.68), (-.62, -.4, 1.74)], [.03, .04, .026, .003], GLOW, white, c1, "head", side=(0, .2, 1), wobble=.9)
    elif kind == "radiant":
        gold, pale = rgb("e8b840"), rgb("fff4c0")
        tousle(m, S, gold, pale, .13, V(0, -.08, -.01), count=30)
        for i in range(7):
            a = math.pi + (i - 3) * .3
            p = scalp(a, .3, .2)
            out = V(math.sin(a), math.cos(a), 0)
            m.lock([p, p + out * .09 + V(0, -.03, -.2), p + out * .11 + V(0, -.05, -.45), p + out * .2 + V(0, -.08, -.62)], .078, CLOTH, gold, pale, "head", flat=.32, wobble=.5, rows=10)
    elif kind == "crown":
        # Earth: swept bronze hair under a stone-and-gold crest.
        tousle(m, S, rgb("6a3e18"), rgb("d89a4a"), .15, V(0, -.07, .06), sides=False)
        stone, gem = rgb("a8742c"), rgb("ffd870")
        plate(m, [(-.12, .17, 1.76), (0, .2, 1.74), (.12, .17, 1.76), (.08, .18, 1.81), (0, .21, 1.8), (-.08, .18, 1.81)], .02, METAL, stone, "head", edge=gem)
        m.shard((0, .17, 1.79), (0, .12, 2.07), .075, METAL, stone, gem, "head", flat=.35, belly=.3)
        for k in (-1, 1):
            m.shard((k * .13, .12, 1.8), (k * .23, .04, 1.99), .055, METAL, stone, gem, "head", flat=.4, belly=.3)
            m.shard((k * .18, .02, 1.72), (k * .31, -.1, 1.86), .06, METAL, stone, gem, "head", flat=.4, belly=.3)
    elif kind == "knight":
        # Metal: a closed helm with a lit visor and a swept crest.
        steel, dk = rgb("b8c0d0"), rgb("3a404e")
        rings(m, [(z, rx * 1.1, ry * 1.1, y, "head") for z, rx, ry, y in HEAD_RINGS[3:]], METAL, steel, seg=24, a0=.85, a1=math.tau - .85)
        rings(m, [(z, rx * 1.1, ry * 1.1, y, "head") for z, rx, ry, y in HEAD_RINGS[5:]], METAL, steel, seg=16, a0=-.85, a1=.85)
        def cheek(side, s):
            plate(m, [(s * .17, .13, 1.66), (s * .06, .21, 1.6), (s * .018, .2, 1.49), (s * .1, .17, 1.48), (s * .18, .09, 1.55)], .022, METAL, steel, "head", edge=dk)
            m.shard((s * .19, .02, 1.72), (s * .27, -.2, 1.98), .07, METAL, dk, steel, "head", flat=.22, belly=.3)
            plate(m, [(s * .02, .232, 1.655), (s * .14, .19, 1.685), (s * .145, .188, 1.665), (s * .03, .232, 1.635)], .004, GLOW, mix(c0, (1, 1, 1), .5), "head")
        both(cheek)
        plate(m, [(-.02, .225, 1.74), (.02, .225, 1.74), (.012, .235, 1.56), (-.012, .235, 1.56)], .016, METAL, dk, "head", edge=steel)
        m.shard((0, .13, 1.86), (0, -.18, 2.16), .085, METAL, steel, (1, 1, 1), "head", flat=.14, belly=.4)
    elif kind == "antlers":
        leaf, deep = c0, rgb("1d4d22")
        m.ball((0, -.02, 1.72), .205, CLOTH, deep, "head", seg=12, scale=(1, 1, .82))
        for i in range(20):
            a = i / 20 * math.tau * 2
            p = scalp(a, .4 + (i % 3) * .32)
            n = (p - V(0, 0, 1.66)).normalized()
            m.shard(p, p + n * .17 + V(0, -.07, -.02), .075, CLOTH, deep, leaf, "head", flat=.18, wobble=.3, belly=.45)
        gold = rgb("d8c46a")
        for s in (-1, 1):
            a, b, c = V(s * .09, 0, 1.83), V(s * .24, -.03, 2.0), V(s * .25, -.02, 2.2)
            m.tube(a, b, .024, .018, CLOTH, gold, "head", seg=6)
            m.tube(b, c, .018, .006, CLOTH, gold, "head", seg=6)
            m.tube(b, b + V(s * .15, 0, .09), .015, .004, CLOTH, gold, "head", seg=6)
            m.tube(a.lerp(b, .6), a.lerp(b, .6) + V(-s * .03, 0, .15), .012, .003, CLOTH, gold, "head", seg=6)
    elif kind == "rock":
        stone, gem = rgb(S["hem"]), c1
        m.ball((0, -.02, 1.72), .208, CLOTH, rgb("2a1d12"), "head", seg=8, scale=(1, 1, .8))
        for i in range(11):
            a = math.pi * .45 + i / 10 * math.pi * 1.1
            p = scalp(a, .5 + (i % 2) * .35)
            n = (p - V(0, 0, 1.66)).normalized()
            m.shard(p - n * .04, p + n * (.15 + (i % 3) * .04) + V(0, -.04, .06), .07, CLOTH, stone, gem, "head", flat=.8, belly=.35)
        for s in (-1, 1):
            m.shard((s * .13, .08, 1.82), (s * .27, .02, 2.02), .055, METAL, stone, gem, "head", flat=.7)
    elif kind == "void":
        halo, hi = rgb(S["color"]), rgb(S["accent2"])
        m.ring((0, -.18, 1.74), .36, .03, GLOW, halo, "head", tilt=(math.pi / 2, 0, 0), wobble=.35)
        m.ring((0, -.19, 1.76), .45, .012, GLOW, hi, "head", tilt=(math.pi / 2, .2, 0), gap=.18, wobble=.6)
        m.ball((0, -.035, 1.715), .2, CLOTH, rgb("1a0a2c"), "head", seg=20, scale=(1.04, 1, .9))
        m.ring((0, -.02, 2.04), .15, .022, GLOW, c0, "head", tilt=(math.pi / 2, 0, 0), wobble=.3)
        m.ring((.09, -.02, 2.2), .07, .015, GLOW, c1, "head", tilt=(math.pi / 2, .6, 0), wobble=.5)
        m.ribbon([(0, -.02, 1.86), (-.06, -.02, 1.93), (.0, -.02, 1.9)], [.02, .02, .02], GLOW, c0, c1, "head", wobble=.4)
    elif kind == "hood":
        dk, lt = rgb(S["coat"]), rgb(S["hem"])
        for i in range(12):
            a = math.pi * .38 + i / 11 * math.pi * 1.24
            m.ribbon([scalp(a, -.35, .23), scalp(a, .35, .235), scalp(a, .95, .25), V(0, -.1, 1.98)], [.06, .075, .06, .005], CLOTH, lt, dk, "head", side=(math.cos(a), -math.sin(a), 0))
    elif kind == "horns":
        dk = rgb("1a1622")
        for s in (-1, 1):
            m.shard((s * .12, 0, 1.8), (s * .36, -.08, 2.06), .06, CLOTH, dk, c0, "head", flat=.8, belly=.25)
    elif kind == "helm":
        steel = rgb(S["hem"])
        m.ball((0, -.01, 1.72), .215, METAL, steel, "head", seg=10, scale=(1, 1.02, .8))
        m.shard((0, .05, 1.85), (0, -.22, 2.08), .09, METAL, steel, c0, "head", flat=.18, belly=.4)


# -- weapons (authored along +Y from the hand) ----------------------------------
def weapon(m, S, kind, side="R"):
    s = 1 if side == "R" else -1
    w = "weapon." + side
    o = V(*BONES[w][0])
    c0, c1 = rgb(S["color"]), rgb(S["accent2"])
    white = mix(c0, (1, 1, 1), .65)
    dark, steel = rgb("231c2c"), rgb("c4cbd8")
    at = lambda x, y, z=0: o + V(x, y, z)
    def grip(back=-.14, front=.12):
        m.tube(at(0, back), at(0, front), .024, .024, CLOTH, dark, w, seg=8)
        n = 5
        for i in range(n):
            m.ring(at(0, back + (front - back) * (i + .5) / n), .027, .006, CLOTH, c0 if i % 2 == 0 else steel, w, tilt=(math.pi / 2, 0, 0), seg=10)
        m.shard(at(0, back), at(0, back - .1), .03, GLOW, white, c0, w, flat=1)
        m.ribbon([at(0, back), at(.02, back - .14, -.1), at(.0, back - .2, -.22)], [.018, .022, .003], CLOTH, c0, c1, w, side=(1, 0, 0), wobble=.8)
    if kind in ("flameblade", "crystalblade", "boltblade", "sword", "greatblade"):
        grip()
        m.ball(at(0, -.17), .038, GLOW, c0, w, seg=8)
        if kind == "flameblade":
            m.shard(at(0, .1), at(0, 1.35), .13, GLOW, c1, c0, w, flat=.2, belly=.22)
            m.shard(at(0, .12), at(0, 1.05), .055, GLOW, (1, 1, .85), c1, w, flat=1.2, belly=.2)
            for k in (-1, 1):
                m.shard(at(0, .13), at(0, .42, k * .25), .06, GLOW, c0, c1, w, flat=.3, wobble=.6)
                m.shard(at(0, .55, k * .08), at(0, .9, k * .2), .035, GLOW, c0, c1, w, flat=.3, wobble=1)
        elif kind == "crystalblade":
            m.shard(at(0, .08), at(0, 1.5), .17, GLOW, white, c0, w, flat=.22, belly=.28, sides=5)
            for k, y, l in ((1, .2, .34), (-1, .34, .3), (1, .6, .2), (-1, .12, .24)):
                m.shard(at(0, y), at(0, y + l, k * l * .8), .055, GLOW, white, c0, w, flat=.35)
        elif kind == "boltblade":
            pts = [at(0, .1), at(0, .45, .12), at(0, .55, -.04), at(0, .95, .09), at(0, 1.0, -.05), at(0, 1.42, .02)]
            for i in range(len(pts) - 1):
                m.shard(pts[i], pts[i + 1] + (pts[i + 1] - pts[i]) * .18, .065 - i * .007, GLOW, white, c0, w, flat=.3, belly=.45)
            for k in (-1, 1): m.shard(at(0, .12), at(0, .34, k * .22), .04, GLOW, c0, c1, w, flat=.3)
        elif kind == "sword":
            for k in (-1, 1): m.shard(at(0, .14), at(0, .08, k * .26), .045, METAL, rgb("e8c860"), (1, .95, .7), w, flat=.4)
            m.shard(at(0, .12), at(0, 1.3), .09, GLOW, (1, 1, 1), c0, w, flat=.18, belly=.7)
        else:
            m.tube(at(0, .12, -.16), at(0, .12, .16), .03, .03, METAL, dark, w, seg=6)
            m.shard(at(0, .08), at(0, 1.5), .2, METAL, rgb("555d6e"), steel, w, flat=.14, belly=.72)
            m.shard(at(0, .2), at(0, 1.3), .035, GLOW, c0, white, w, flat=1.3, belly=.7)
    elif kind in ("staff", "scythe", "trident", "hammer"):
        shaft = dark if kind != "staff" else rgb("4a3318")
        m.tube(at(0, -.55), at(0, .85), .026, .026, CLOTH, shaft, w, seg=6)
        if kind == "staff":
            for i in range(14):
                y = -.4 + i * .09
                a = i * 1.4
                m.tube(at(math.cos(a) * .04, y, math.sin(a) * .04), at(math.cos(a + 1.4) * .04, y + .09, math.sin(a + 1.4) * .04), .012, .012, CLOTH, c0, w, seg=4)
            m.ball(at(0, .98), .07, GLOW, c1, w, seg=8)
            for k in range(5):
                a = k * math.tau / 5
                m.shard(at(0, .86), at(math.cos(a) * .2, 1.12, math.sin(a) * .2), .06, CLOTH, rgb("1d5a25"), c0, w, flat=.2, belly=.5)
        elif kind == "scythe":
            m.ball(at(0, .86), .055, GLOW, c0, w, seg=8)
            pts = [at(0, .86), at(0, .98, -.24), at(0, .9, -.52), at(0, .66, -.72)]
            for i in range(3):
                m.shard(pts[i], pts[i + 1], .1 - i * .02, GLOW, c0 if i else dark, c1, w, flat=.2, belly=.4)
            m.shard(at(0, .86), at(0, .98, .22), .04, METAL, dark, steel, w)
            m.ring(at(0, -.58), .06, .012, METAL, steel, w, tilt=(0, math.pi / 2, 0), seg=10)
        elif kind == "trident":
            m.shard(at(0, .84), at(0, 1.35), .065, GLOW, white, c0, w, flat=.3)
            for k in (-1, 1):
                m.tube(at(0, .86), at(0, .92, k * .17), .02, .02, METAL, steel, w, seg=6)
                m.shard(at(0, .9, k * .17), at(0, 1.22, k * .2), .045, GLOW, white, c0, w, flat=.3)
        else:
            stone = rgb(S["hem"])
            m.tube(at(0, .9, -.3), at(0, .9, .3), .17, .17, CLOTH, stone, w, seg=8)
            for k in (-1, 1): m.shard(at(0, .9, k * .3), at(0, .9, k * .52), .12, METAL, stone, c1, w, flat=1)
            m.ring(at(0, .9), .185, .022, GLOW, c0, w, tilt=(0, 0, 0), seg=16)
    elif kind == "daggers":
        grip(-.1, .08)
        m.shard(at(0, .08), at(0, .62), .06, GLOW, white, c0, w, flat=.2, belly=.3)
        for k in (-1, 1): m.shard(at(0, .08), at(0, .2, k * .14), .03, METAL, dark, steel, w)
    elif kind == "rings":
        grip(-.05, .05)
        m.ring(at(0, .06), .25, .025, GLOW, c0, w, tilt=(0, math.pi / 2, 0), wobble=.3)
        m.ring(at(0, .06), .2, .012, GLOW, white, w, tilt=(0, math.pi / 2, 0))
        for i in range(5):
            a = i * math.tau / 5
            d = V(0, math.cos(a), math.sin(a))
            tang = V(0, -math.sin(a), math.cos(a))
            m.shard(at(0, .06) + d * .26, at(0, .06) + d * .34 + tang * .13, .04, GLOW, c0, c1, w, flat=.25)
    elif kind == "gauntlets":
        stone = rgb(S["hem"])
        m.ball(at(0, .02), .14, CLOTH, stone, w, seg=8, scale=(1, 1.15, 1))
        for k in range(4):
            m.shard(at((k - 1.5) * .06, .08, .03), at((k - 1.5) * .09, .32, .07), .055, METAL, stone, c1, w, flat=.8)
        m.shard(at(s * .08, 0), at(s * .27, -.12, .1), .07, METAL, stone, c1, w, flat=.8)
        m.ring(at(0, -.1), .12, .016, GLOW, c0, w, tilt=(math.pi / 2, 0, 0), seg=12)
    elif kind == "fans":
        grip(-.08, .06)
        for i in range(9):
            a = (i - 4) * .26
            tip = at(0, .08 + math.cos(a) * .48, math.sin(a) * .48)
            m.shard(at(0, .06), tip, .05, GLOW, (1, 1, 1), c0, w, flat=.12, belly=.75)
    elif kind == "voidorb":
        m.ball(at(0, .16), .09, BODY, (0, 0, 0), w, seg=12)
        for i, col in enumerate((c0, c1, mix(c0, c1, .5))):
            m.ring(at(0, .16), .14 + i * .025, .01, GLOW, col, w, tilt=(i * 1.0, i * .7, 0), gap=.12)


def chain(m, pts, color, weight):
    for i in range(len(pts) - 1):
        a, b = Vector(pts[i]), Vector(pts[i + 1])
        n = max(2, int((b - a).length / .06))
        for k in range(n):
            p = a.lerp(b, (k + .5) / n)
            m.ring(p, .033, .008, METAL, color, weight, tilt=(math.pi / 2, 0, (k % 2) * math.pi / 2), seg=8)


# -- element outfits -------------------------------------------------------------
def pauldrons(m, S, size, color0, color1, mat=METAL, count=3):
    """Layered shoulder guards with a swept crest of count points."""
    b = S.get("bulk", 1.0)
    trim = palette(S)["trim"]
    def one(side, s):
        base = V(s * .2 * b, -.005, 1.385)
        for layer in range(3):
            r = size * (1.05 - layer * .14)
            c = base + V(s * layer * size * .42, 0, -layer * size * .36)
            verts, faces, seg, rows = [], [], 14, 4
            for j in range(rows + 1):
                t = (j / rows) * math.pi * .5
                for i in range(seg):
                    a = math.tau * i / seg
                    v = V(math.cos(a) * math.cos(t) * r * 1.05, math.sin(a) * math.cos(t) * r * 1.0, math.sin(t) * r * .78)
                    v = Matrix.Rotation(s * (.3 + layer * .22), 3, "Y") @ v
                    verts.append(c + v)
            for j in range(rows):
                for i in range(seg):
                    p, q = j * seg + i, j * seg + (i + 1) % seg
                    faces.append([p, q, q + seg, p + seg])
            m.add(verts, faces, mat, color0, "chest")
            for i in range(seg):
                p, q = verts[i], verts[(i + 1) % seg]
                up = V(0, 0, .016)
                m.add([p * 1.0, q * 1.0, q + up, p + up], [[0, 1, 2, 3]], METAL, trim, "chest")
        for i in range(count):
            tip = base + V(s * size * (1.9 - i * .45), -i * size * .35, size * (.8 + i * .45))
            m.shard(base + V(s * size * (.65 - i * .2), -i * .025, size * .35), tip, size * .34, mat, color0, color1, "chest", flat=.4, belly=.28)
    both(one)

def outfit(m, S):
    kind = S.get("extra")
    c0, c1 = rgb(S["color"]), rgb(S["accent2"])
    hem = rgb(S["hem"])
    b = S.get("bulk", 1.0)
    if kind == "fire":
        pauldrons(m, S, .09, rgb("6a1408"), c0, CLOTH, 2)
    elif kind == "ice":
        pauldrons(m, S, .12, (1, 1, 1), c0, GLOW, 3)
    elif kind == "lightning":
        pauldrons(m, S, .08, rgb("2a2208"), c0, METAL, 2)
        for s in (-1, 1):
            m.ribbon([(s * .03, .18, 1.34), (s * .13, .17, 1.22), (s * .05, .17, 1.2), (s * .12, .16, 1.08)], .011, GLOW, (1, 1, .8), c0, "chest")
    elif kind == "nature":
        for i in range(9):
            a = math.pi + (i - 4) * .3
            base = V(math.sin(a) * .18, math.cos(a) * .15, 1.38)
            m.shard(base, base + V(math.sin(a) * .22, math.cos(a) * .2, -.42 - (i % 2) * .16), .1, CLOTH, rgb("1d5a25"), c0, "chest", flat=.14, belly=.45, wobble=.25)
    elif kind == "water":
        for s in (-1, 1):
            pts = [V(s * .17, -.05, 1.42), V(s * .42, -.22, 1.3), V(s * .5, -.2, .92), V(s * .36, -.28, .62), V(s * .56, -.36, .4)]
            m.ribbon(pts, [.03, .08, .07, .05, .004], GLOW, (.85, .97, 1), c0, "chest", side=(0, .3, 1), wobble=1)
        m.ring((0, -.02, 1.43), .17, .028, CLOTH, c0, "chest", seg=16)
    elif kind == "earth":
        stone, gem = hem, c1
        pauldrons(m, S, .17, stone, gem, METAL, 3)
        m.shard((0, .1, 1.45), (0, .2, 1.08), .18, METAL, gem, stone, "chest", flat=.4, belly=.3)
        for side, s in (("R", 1), ("L", -1)):
            knee = V(s * .12, .07, .55)
            m.shard(knee + V(0, 0, -.1), knee + V(0, .04, .14), .08, METAL, stone, gem, "shin." + side, flat=.5, belly=.5)
    elif kind == "wind":
        m.ring((0, .01, 1.45), .15, .055, CLOTH, (.93, .96, 1), "chest", seg=16)
        m.ribbon([(-.1, -.14, 1.44), (-.3, -.42, 1.5), (-.2, -.7, 1.3), (-.38, -.95, 1.42)], [.08, .07, .05, .004], CLOTH, (1, 1, 1), c0, "chest", side=(.2, 0, 1), wobble=1)
    elif kind == "metal":
        steel, dk = rgb("c4cbd8"), rgb("454c5c")
        pauldrons(m, S, .14, dk, steel, METAL, 3)
        m.shard((0, .13, 1.44), (0, .2, 1.1), .16, METAL, steel, dk, "chest", flat=.35, belly=.35)
        chain(m, [(-.2, .12, 1.36), (-.02, .2, 1.16), (.2, .12, 1.0)], steel, "chest")
        chain(m, [(.22, .06, 1.0), (.3, -.02, .72), (.24, -.1, .5)], steel, side_weight("R"))
    elif kind == "dark":
        pauldrons(m, S, .09, rgb("1a0f2c"), c0, CLOTH, 3)
        steel = rgb("6a5a8a")
        chain(m, [(.18, .14, 1.34), (-.05, .19, 1.12), (-.2, .1, 1.02)], steel, "chest")
        chain(m, [(-.2, .08, 1.0), (-.34, 0, .66), (-.28, -.12, .34)], steel, side_weight("L"))
    elif kind == "void":
        m.ring((0, 0, 1.05), .36, .016, GLOW, c0, "float", tilt=(.35, .1, 0), gap=.15, wobble=.5)
        m.ring((0, 0, .66), .3, .012, GLOW, c1, "float", tilt=(-.3, .2, 0), gap=.25, wobble=.5)
        for i in range(6):
            a = i * math.tau / 6
            m.ball((math.cos(a) * .48, math.sin(a) * .48, .9 + (i % 3) * .28), .026, GLOW, c1, "float", seg=6)
    elif kind == "light":
        gold = rgb("e8c860")
        pauldrons(m, S, .11, gold, (1, 1, .85), METAL, 3)
        m.ring((0, -.14, 1.72), .29, .012, GLOW, c0, "head", tilt=(math.pi / 2, 0, 0))
    elif kind == "armour":
        steel = hem
        pauldrons(m, S, .13, steel, c0, METAL, 2)
        m.shard((0, .12, 1.44), (0, .19, 1.1), .15, METAL, steel, rgb("22202a"), "chest", flat=.35)
    elif kind == "shield":
        steel = hem
        pauldrons(m, S, .15, steel, c0, METAL, 2)
        o = V(*BONES["weapon.L"][0])
        m.tube(o + V(-.1, .02, 0), o + V(-.1, .08, 0), .42, .42, METAL, steel, "weapon.L", seg=8)
        m.ring(o + V(-.1, .1, 0), .3, .03, GLOW, c0, "weapon.L", tilt=(math.pi / 2, 0, 0), seg=8)
        m.shard(o + V(-.1, .09, 0), o + V(-.1, .24, 0), .12, METAL, steel, c0, "weapon.L", flat=1, sides=6)
    elif kind == "catalyst":
        cols = ["ff4a1c", "2a8cff", "ffd21e", "8fd8ff", "3ccf4e", "c98a3a", "e4f2ff", "ffe98a", "7a2be0", "e040ff"]
        m.ring((0, -.28, 1.45), .62, .018, GLOW, (1, 1, 1), "float", tilt=(math.pi / 2, 0, 0))
        for i, h in enumerate(cols):
            a = i * math.tau / 10
            m.ball((math.sin(a) * .62, -.28, 1.45 + math.cos(a) * .62), .065, GLOW, rgb(h), "float", seg=8)
    elif kind == "straw":
        straw, wood = rgb("c8a860"), rgb("6a4a28")
        m.tube((0, 0, .1), (0, 0, 1.0), .07, .07, CLOTH, wood, "root", seg=8)
        m.tube((0, 0, .98), (0, 0, 1.42), .2, .23, CLOTH, straw, "chest", seg=10)
        for z in (1.08, 1.3): m.ring((0, 0, z), .225, .022, CLOTH, wood, "chest", seg=14)


def awaken_form(m, S):
    """The transformation: shown only while awakened (or for bosses in later phases)."""
    kind = S.get("extra")
    c0, c1 = rgb(S["color"]), rgb(S["accent2"])
    white = mix(c0, (1, 1, 1), .6)

    def wings(n, length, width, col0, col1, lift=.5, wobble=.8, droop=.0):
        for s in (-1, 1):
            root = V(s * .1, -.16, 1.34)
            for i in range(n):
                k = i / max(1, n - 1)
                d = V(s * (1 - k * .45), -.25, lift + .55 - k * (1.25 + droop)).normalized()
                m.shard(root, root + d * length * (1 - k * .35), width, GLOW, col0, col1, "chest", flat=.16, wobble=wobble, belly=.4)

    if kind == "fire":
        wings(7, 1.3, .14, c1, c0, wobble=1.3)
        m.ring((0, 0, .08), .6, .03, GLOW, c0, "root", wobble=.6)
    elif kind == "ice":
        wings(5, 1.25, .13, (1, 1, 1), c0, wobble=0)
        for i in range(5):
            a = (i - 2) * .45
            m.shard((math.sin(a) * .16, -.02, 1.86), (math.sin(a) * .34, -.02, 2.02 + math.cos(a) * .22), .05, GLOW, white, c0, "head")
    elif kind == "lightning":
        m.ring((0, -.3, 1.5), .62, .025, GLOW, c0, "float", tilt=(math.pi / 2, 0, 0))
        for i in range(8):
            a = i * math.tau / 8
            p = V(math.sin(a) * .62, -.3, 1.5 + math.cos(a) * .62)
            q = V(math.sin(a + .2) * .86, -.3, 1.5 + math.cos(a + .2) * .86)
            r = V(math.sin(a - .05) * 1.05, -.3, 1.5 + math.cos(a - .05) * 1.05)
            m.shard(p, q, .06, GLOW, white, c0, "float", flat=.3, wobble=.8)
            m.shard(q, r, .035, GLOW, c0, c1, "float", flat=.3, wobble=1)
    elif kind == "nature":
        wings(6, 1.15, .2, rgb("1d5a25"), c0, lift=.3, wobble=.4)
        for s in (-1, 1):
            m.tube((s * .2, -.02, 2.1), (s * .52, -.05, 2.34), .024, .006, GLOW, c1, "head", seg=5)
            m.tube((s * .36, -.03, 2.22), (s * .34, -.03, 2.46), .016, .004, GLOW, c1, "head", seg=5)
    elif kind == "water":
        m.ring((0, -.26, 1.52), .6, .05, GLOW, c0, "float", tilt=(math.pi / 2, 0, 0), wobble=.9)
        m.ring((0, -.28, 1.52), .76, .022, GLOW, white, "float", tilt=(math.pi / 2, 0, 0), wobble=1.2)
        for s in (-1, 1):
            m.ribbon([(s * .15, -.18, 1.3), (s * .8, -.3, 1.7), (s * 1.15, -.4, 1.25), (s * .9, -.5, .7), (s * 1.3, -.6, .5)], [.05, .14, .12, .07, .004], GLOW, white, c0, "chest", side=(0, .2, 1), wobble=1.2)
    elif kind == "earth":
        stone = rgb(S["hem"])
        for i in range(7):
            a = (i - 3) * .45
            m.shard((math.sin(a) * .12, -.14, 1.28), (math.sin(a) * .95, -.55, 1.45 + math.cos(a) * .65), .17, METAL, stone, c1, "chest", flat=.7)
        for i in range(6):
            a = i * math.tau / 6
            p = V(math.cos(a) * .75, math.sin(a) * .75, .55 + (i % 3) * .3)
            m.shard(p, p + V(0, 0, .26), .12, METAL, stone, c1, "float", flat=1, belly=.5)
    elif kind == "wind":
        wings(8, 1.35, .1, (1, 1, 1), c0, lift=.45, wobble=.7)
        for i, z in enumerate((.2, .55, .95)):
            m.ring((0, 0, z), .5 + i * .14, .012, GLOW, white, "float", tilt=(.15 * (i - 1), .1, i), gap=.3, wobble=1)
    elif kind == "metal":
        steel, dk = rgb("c4cbd8"), rgb("454c5c")
        for s in (-1, 1):
            for i in range(3):
                base = V(s * (.35 + i * .2), -.3, 1.75 - i * .22)
                m.shard(base, base + V(s * .2, -.05, -.85), .11, METAL, steel, dk, "float", flat=.18, belly=.25)
                m.ball(base, .05, GLOW, c0 if i else white, "float", seg=8)
        m.ring((0, -.3, 1.5), .34, .045, METAL, dk, "float", tilt=(math.pi / 2, 0, 0), seg=16)
    elif kind == "dark":
        wings(6, 1.45, .17, rgb("12081f"), c0, lift=.35, wobble=.9, droop=.2)
        for s in (-1, 1): m.shard((s * .13, .02, 1.82), (s * .34, -.1, 2.28), .055, GLOW, rgb("2a1048"), c1, "head", flat=.6)
    elif kind == "void":
        for i, (r, col) in enumerate(((.72, c0), (.92, c1), (1.1, white))):
            m.ring((0, -.25, 1.45), r, .018, GLOW, col, "float", tilt=(math.pi / 2 + i * .25, i * .5, 0), gap=.1, wobble=.6)
        m.ball((0, -.45, 1.9), .2, BODY, (0, 0, 0), "float", seg=14)
        m.ring((0, -.45, 1.9), .25, .035, GLOW, c0, "float", tilt=(math.pi / 2, 0, 0), wobble=.5)
    elif kind == "light":
        wings(6, 1.3, .12, (1, 1, 1), c0, lift=.55, wobble=.25)
        for i in range(7):
            a = (i - 3) * .42
            p = V(math.sin(a) * .5, -.34, 1.72 + math.cos(a) * .5)
            m.shard(p, p + V(math.sin(a) * .42, 0, math.cos(a) * .42), .06, GLOW, (1, 1, 1), c0, "float", flat=.2)
    else:  # bosses and rivals
        wings(5, 1.1, .15, rgb("15101f"), c0, lift=.3, wobble=.6)
        m.ring((0, -.2, 1.86), .33, .02, GLOW, c0, "head", tilt=(math.pi / 2, 0, 0), wobble=.5)


# -- animation --------------------------------------------------------------------
def pose(arm, frame, rots, offsets=None):
    """rots: bone -> (x, y, z) radians about armature axes. +X swings a hanging limb forward."""
    for pb in arm.pose.bones:
        rest = pb.bone.matrix_local.to_quaternion()
        e = rots.get(pb.name, (0, 0, 0))
        q = Euler(e, "XYZ").to_quaternion()
        pb.rotation_mode = "QUATERNION"
        pb.rotation_quaternion = rest.inverted() @ q @ rest
        off = (offsets or {}).get(pb.name, (0, 0, 0))
        pb.location = rest.inverted() @ Vector(off)
        pb.keyframe_insert("rotation_quaternion", frame=frame)
        pb.keyframe_insert("location", frame=frame)

def clip(arm, name, keys):
    action = bpy.data.actions.new(name)
    arm.animation_data_create()
    arm.animation_data.action = action
    for frame, rots, offs in keys:
        pose(arm, frame, rots, offs)
    track = arm.animation_data.nla_tracks.new()
    track.name = name
    track.strips.new(name, 0, action)
    arm.animation_data.action = None

def merge(*ds):
    out = {}
    for d in ds: out.update(d)
    return out

def animations(arm, S):
    kind = S.get("stance", "blade")
    two = kind in ("heavy",)
    # Relaxed fighting stance: weapon lowered and forward, knees soft, weight turned.
    ready = {
        "hips": (0, 0, -.18), "chest": (-.06, 0, .06), "head": (0, 0, .1),
        "arm.R": (.25, -.22, 0), "fore.R": (.45, 0, 0), "weapon.R": (-.95, 0, -.15),
        "arm.L": (.1, .3, 0), "fore.L": (.55, 0, 0), "weapon.L": (-.9, 0, .2),
        "thigh.R": (-.12, -.1, 0), "shin.R": (-.16, 0, 0), "thigh.L": (.22, .12, 0), "shin.L": (-.24, 0, 0),
    }
    if kind == "polearm":
        ready = merge(ready, {"arm.R": (.35, -.3, 0), "fore.R": (.75, 0, 0), "weapon.R": (.35, 0, 0)})
    if kind == "heavy":
        ready = merge(ready, {"arm.R": (.15, -.4, 0), "fore.R": (.35, 0, 0), "arm.L": (.1, .45, 0), "chest": (-.14, 0, .05)})
    TAU = math.tau

    # idle: breathing, drifting cloth, orbiting extras.
    keys = []
    for i in range(9):
        k = i / 8
        s = math.sin(k * TAU)
        keys.append((i * 8, merge(ready, {
            "chest": (ready["chest"][0] + s * .03, 0, ready["chest"][2]),
            "head": (-s * .025, 0, .1), "arm.R": (ready["arm.R"][0] + s * .04, ready["arm.R"][1] - s * .03, 0),
            "arm.L": (ready["arm.L"][0] - s * .04, ready["arm.L"][1] + s * .03, 0),
            "tail1": (-.05 - s * .06, 0, 0), "tail2": (-.06 - math.sin(k * TAU - 1) * .1, 0, 0),
            "side.R": (0, -s * .05, 0), "side.L": (0, s * .05, 0), "float": (0, 0, k * TAU)}),
            {"hips": (0, 0, s * .012 - .02), "float": (0, 0, s * .06)}))
    clip(arm, "idle", keys)

    # run: low anime sprint, arms swept back.
    keys = []
    for i in range(9):
        k = i / 8
        s, c = math.sin(k * TAU), math.cos(k * TAU)
        arms = {"arm.R": (-.85 + s * .18, -.38, 0), "fore.R": (.25, 0, 0), "weapon.R": (-1.0, 0, -.2),
                "arm.L": (-.85 - s * .18, .38, 0), "fore.L": (.25, 0, 0), "weapon.L": (-1.0, 0, .2)}
        if kind in ("polearm", "heavy"):
            arms = merge(arms, {"arm.R": (-.35 + s * .2, -.3, 0), "fore.R": (.6, 0, 0), "weapon.R": (-.5, 0, -.3)})
        keys.append((i * 2.5, merge({
            "hips": (-.12, 0, s * .16), "chest": (-.38, 0, -s * .24), "head": (.3, 0, s * .06),
            "thigh.R": (s * 1.05 + .15, 0, 0), "shin.R": (-.55 - max(0, -c) * 1.2 - .2 * abs(s), 0, 0),
            "thigh.L": (-s * 1.05 + .15, 0, 0), "shin.L": (-.55 - max(0, c) * 1.2 - .2 * abs(s), 0, 0),
            "tail1": (-.85 - abs(s) * .15, 0, s * .1), "tail2": (-.4 - abs(c) * .3, 0, -s * .15),
            "side.R": (-.6 - s * .15, -.25, 0), "side.L": (-.6 + s * .15, .25, 0), "float": (0, 0, k * TAU)}, arms),
            {"hips": (0, 0, abs(c) * .07 - .07)}))
    clip(arm, "run", keys)

    air = {"thigh.R": (1.15, 0, 0), "shin.R": (-1.6, 0, 0), "thigh.L": (-.25, 0, 0), "shin.L": (-.8, 0, 0),
           "arm.R": (-.2, -1.0, 0), "arm.L": (.3, 1.05, 0), "fore.L": (.5, 0, 0), "chest": (-.1, 0, 0),
           "tail1": (-.7, 0, 0), "tail2": (-.7, 0, 0), "side.R": (0, -.5, 0), "side.L": (0, .5, 0), "weapon.R": (-.6, 0, 0)}
    clip(arm, "jump", [(0, merge(ready, air), {}), (15, merge(ready, air, {"tail2": (-.3, 0, 0), "thigh.R": (.9, 0, 0)}), {})])

    dash = {"hips": (-.45, 0, 0), "chest": (-.55, 0, 0), "head": (.7, 0, 0), "arm.R": (-1.35, -.35, 0), "arm.L": (-1.35, .35, 0),
            "fore.R": (.2, 0, 0), "fore.L": (.2, 0, 0), "weapon.R": (-.4, 0, 0), "weapon.L": (-.4, 0, 0),
            "thigh.R": (1.2, 0, 0), "shin.R": (-1.3, 0, 0), "thigh.L": (-.5, 0, 0), "shin.L": (-.5, 0, 0),
            "tail1": (-1.2, 0, 0), "tail2": (-.3, 0, 0), "side.R": (-1.1, -.3, 0), "side.L": (-1.1, .3, 0)}
    clip(arm, "dodge", [(0, dash, {"hips": (0, 0, -.3)}), (10, dash, {"hips": (0, 0, -.34)})])

    hurt = merge(ready, {"chest": (.45, 0, .25), "head": (.3, 0, 0), "arm.R": (-.4, -.8, 0), "arm.L": (-.2, .9, 0), "tail1": (.1, 0, 0)})
    clip(arm, "hurt", [(0, ready, {}), (3, hurt, {"hips": (0, -.08, -.04)}), (12, ready, {})])

    charge = merge(ready, {"hips": (0, 0, -.55), "chest": (-.2, 0, -.55), "head": (.1, 0, .85),
                           "arm.R": (-.75, -.45, 0), "fore.R": (.75, 0, 0), "weapon.R": (-.35, 0, .2), "arm.L": (.85, .1, 0), "fore.L": (.6, 0, 0),
                           "thigh.R": (-.5, -.2, 0), "shin.R": (-.4, 0, 0), "thigh.L": (.7, .2, 0), "shin.L": (-.9, 0, 0), "tail1": (-.3, 0, -.3), "tail2": (-.35, 0, 0)})
    keys = [(i * 3, merge(charge, {"tail2": (-.35 - (i % 2) * .15, 0, 0), "float": (0, 0, i / 8 * TAU)}), {"hips": (0, 0, -.17 - (i % 2) * .008)}) for i in range(9)]
    clip(arm, "charge", keys)

    up = merge(ready, {"chest": (.18, 0, 0), "head": (.28, 0, 0), "arm.R": (2.85, -.25, 0), "fore.R": (.15, 0, 0), "weapon.R": (-1.2, 0, 0),
                       "arm.L": (.2, 1.35, 0), "fore.L": (.35, 0, 0), "thigh.R": (-.05, -.22, 0), "thigh.L": (.1, .22, 0),
                       "tail1": (-.65, 0, 0), "tail2": (-.55, 0, 0), "side.R": (0, -.6, 0), "side.L": (0, .6, 0)})
    low = merge(ready, {"chest": (-.5, 0, 0), "head": (.3, 0, 0), "arm.R": (-.5, -.6, 0), "arm.L": (-.5, .6, 0),
                        "thigh.R": (.7, -.2, 0), "shin.R": (-1.2, 0, 0), "thigh.L": (.7, .2, 0), "shin.L": (-1.2, 0, 0)})
    clip(arm, "cast", [(0, ready, {}), (6, low, {"hips": (0, 0, -.24)}), (12, up, {"hips": (0, 0, .03)}),
                       (21, merge(up, {"tail2": (-.9, 0, 0), "float": (0, 0, 2.5)}), {"hips": (0, 0, .09)}), (30, up, {"hips": (0, 0, .03)})])

    # Attacks: wind-up at 40 %, contact at 55 %, follow-through to 100 %. Code retimes each phase.
    def blend(a, b, k):
        keys = set(a) | set(b)
        return {n: tuple(x + (y - x) * k for x, y in zip(a.get(n, (0, 0, 0)), b.get(n, (0, 0, 0)))) for n in keys}
    def attack(name, wind, hit, follow, wo=None, ho=None):
        base = ready
        w, h, f = merge(base, wind), merge(base, hit), merge(base, follow)
        wz, hz = wo or {}, ho or {}
        # Anticipation past the wind-up, an in-between that draws the arc, and an eased recovery.
        clip(arm, name, [(0, base, {}), (9, blend(base, w, 1.1), wz), (12, w, wz), (15, blend(w, h, .6), blend(wz, hz, .6)), (17, h, hz),
                         (19, blend(h, f, .75), hz), (22, f, hz), (26, blend(f, base, .65), blend(hz, {}, .65)), (30, base, {})])

    step = {"thigh.R": (.65, -.1, 0), "shin.R": (-.6, 0, 0), "thigh.L": (-.45, .1, 0), "shin.L": (-.25, 0, 0)}
    back = {"thigh.R": (-.3, -.1, 0), "shin.R": (-.45, 0, 0), "thigh.L": (.45, .1, 0), "shin.L": (-.7, 0, 0)}
    attack("Right",
           merge(back, {"hips": (0, 0, -.6), "chest": (0, 0, -.7), "head": (0, 0, 1.0), "arm.R": (.6, -1.75, -.5), "fore.R": (.5, 0, 0), "weapon.R": (0, 0, -.5), "arm.L": (.9, .2, 0), "tail1": (-.25, 0, -.25)}),
           merge(step, {"hips": (0, 0, .35), "chest": (-.2, 0, .55), "head": (0, 0, -.6), "arm.R": (1.5, -.2, .5), "fore.R": (.1, 0, 0), "weapon.R": (0, 0, .2), "arm.L": (-.5, .5, 0), "tail1": (-.4, 0, .5), "tail2": (-.3, 0, .5), "side.R": (-.4, -.3, 0)}),
           merge(step, {"hips": (0, 0, .6), "chest": (-.2, 0, .9), "head": (0, 0, -1.1), "arm.R": (1.0, .2, 1.1), "fore.R": (.2, 0, 0), "weapon.R": (0, 0, .5), "arm.L": (-.6, .6, 0), "tail1": (-.3, 0, .7)}),
           {"hips": (0, -.06, -.05)}, {"hips": (0, .14, -.12)})
    attack("Left",
           merge(step, {"hips": (0, 0, .6), "chest": (0, 0, .85), "head": (0, 0, -1.1), "arm.R": (1.0, .4, 1.1), "fore.R": (.6, 0, 0), "weapon.R": (0, 0, .6), "arm.L": (.5, 1.4, .4), "tail1": (-.25, 0, .3)}),
           merge(back, {"hips": (0, 0, -.35), "chest": (-.2, 0, -.55), "head": (0, 0, .65), "arm.R": (1.45, -.9, -.4), "fore.R": (.1, 0, 0), "weapon.R": (0, 0, -.2), "arm.L": (1.2, .3, -.5), "tail1": (-.4, 0, -.5), "side.L": (-.4, .3, 0)}),
           merge(back, {"hips": (0, 0, -.55), "chest": (-.15, 0, -.85), "head": (0, 0, 1.1), "arm.R": (.6, -1.6, -.6), "weapon.R": (0, 0, -.6), "arm.L": (.6, 1.0, -.6), "tail1": (-.3, 0, -.7)}),
           {"hips": (0, .05, -.06)}, {"hips": (0, .12, -.11)})
    attack("Thrust",
           merge(back, {"hips": (0, 0, -.6), "chest": (0, 0, -.6), "head": (0, 0, 1.0), "arm.R": (-.9, -.5, 0), "fore.R": (1.9, 0, 0), "weapon.R": (-1.0, 0, .3), "arm.L": (1.3, .2, 0), "fore.L": (.3, 0, 0)}),
           merge(step, {"hips": (0, 0, .3), "chest": (-.45, 0, .35), "head": (.3, 0, -.5), "arm.R": (1.75, -.05, 0), "fore.R": (0, 0, 0), "weapon.R": (-1.75 + 1.45, 0, 0), "arm.L": (-1.1, .5, 0), "tail1": (-.9, 0, 0), "tail2": (-.5, 0, 0), "thigh.R": (1.0, 0, 0), "shin.R": (-.9, 0, 0), "thigh.L": (-.75, 0, 0), "side.R": (-.6, -.3, 0), "side.L": (-.6, .3, 0)}),
           merge(step, {"chest": (-.4, 0, .3), "head": (.25, 0, -.45), "arm.R": (1.65, -.1, 0), "weapon.R": (-.3, 0, 0), "arm.L": (-.9, .6, 0), "tail1": (-.6, 0, 0)}),
           {"hips": (0, -.12, -.1)}, {"hips": (0, .34, -.24)})
    attack("Overhead",
           merge(back, {"chest": (.35, 0, 0), "head": (-.1, 0, 0), "arm.R": (3.05, -.15, 0), "fore.R": (.8, 0, 0), "weapon.R": (.3, 0, 0), "arm.L": (2.7, .2, 0), "fore.L": (.8, 0, 0), "tail1": (.05, 0, 0)}),
           merge(step, {"chest": (-.75, 0, 0), "head": (.5, 0, 0), "arm.R": (.95, -.1, 0), "fore.R": (.1, 0, 0), "weapon.R": (-.7, 0, 0), "arm.L": (.9, .15, 0), "tail1": (-.9, 0, 0), "tail2": (-.8, 0, 0), "thigh.R": (.95, -.1, 0), "shin.R": (-1.2, 0, 0), "side.R": (-.3, -.6, 0), "side.L": (-.3, .6, 0)}),
           merge(step, {"chest": (-.8, 0, 0), "head": (.55, 0, 0), "arm.R": (.6, -.15, 0), "weapon.R": (-.75, 0, 0), "arm.L": (.55, .25, 0), "tail1": (-.55, 0, 0), "thigh.R": (.95, -.1, 0), "shin.R": (-1.2, 0, 0)}),
           {"hips": (0, -.06, .08)}, {"hips": (0, .18, -.3)})
    attack("Kick",
           {"hips": (.15, 0, -.4), "chest": (.1, 0, -.2), "thigh.R": (.7, 0, 0), "shin.R": (-2.0, 0, 0), "thigh.L": (.05, .1, 0), "shin.L": (-.3, 0, 0), "arm.R": (-.3, -.8, 0), "arm.L": (.9, .5, 0)},
           {"hips": (.4, 0, .25), "chest": (.3, 0, .2), "head": (-.45, 0, -.3), "thigh.R": (1.75, 0, 0), "shin.R": (-.05, 0, 0), "thigh.L": (-.35, .1, 0), "shin.L": (-.25, 0, 0), "arm.R": (-1.0, -.7, 0), "arm.L": (.3, 1.2, 0), "tail1": (-.5, 0, 0), "side.R": (-.4, -.4, 0)},
           {"hips": (.25, 0, .4), "chest": (.2, 0, .2), "head": (-.3, 0, -.4), "thigh.R": (1.3, 0, 0), "shin.R": (-.5, 0, 0), "thigh.L": (-.25, .1, 0), "arm.R": (-.6, -.6, 0), "arm.L": (.3, 1.0, 0)},
           {"hips": (0, -.04, 0)}, {"hips": (0, .12, .04)})
    # Spin: the whole body turns once.
    spread = {"arm.R": (.35, -1.5, 0), "fore.R": (.15, 0, 0), "weapon.R": (0, 0, -.4), "arm.L": (.35, 1.5, 0), "fore.L": (.15, 0, 0),
              "chest": (-.2, 0, 0), "thigh.R": (.45, -.25, 0), "shin.R": (-.8, 0, 0), "thigh.L": (-.2, .25, 0), "shin.L": (-.5, 0, 0),
              "tail1": (-.75, 0, 0), "tail2": (-.65, 0, 0), "side.R": (0, -.9, 0), "side.L": (0, .9, 0)}
    def turn(a, o=-.1):
        return merge(ready, spread, {"root": (0, 0, a)}), {"hips": (0, 0, o)}
    frames = [(0, ready, {})]
    for f, a in ((10, -.9), (13, .7), (15, 2.3), (17, 3.9), (20, 5.3), (23, TAU + .25), (26, TAU + .1)):
        p, o = turn(a)
        frames.append((f, p, o))
    frames.append((30, merge(ready, {"root": (0, 0, TAU)}), {}))
    clip(arm, "Spin", frames)
    signature(arm, S, ready)
    # Touch-down: a quick squash that springs back.
    squat = merge(ready, {"chest": (-.4, 0, 0), "head": (.25, 0, 0), "thigh.R": (.75, -.2, 0), "shin.R": (-1.35, 0, 0), "thigh.L": (.75, .2, 0), "shin.L": (-1.35, 0, 0),
                          "arm.R": (-.2, -.75, 0), "arm.L": (-.2, .75, 0), "tail1": (-.6, 0, 0), "tail2": (-.7, 0, 0), "side.R": (0, -.6, 0), "side.L": (0, .6, 0)})
    clip(arm, "land", [(0, squat, {"hips": (0, 0, -.28)}), (3, squat, {"hips": (0, 0, -.32)}), (9, ready, {})])
    # Knocked into the air: back arched, limbs trailing.
    flung = merge(ready, {"root": (.55, 0, 0), "chest": (.5, 0, .2), "head": (.4, 0, 0), "arm.R": (1.9, -.8, 0), "arm.L": (1.5, .9, 0), "fore.R": (.3, 0, 0),
                          "thigh.R": (.9, -.15, 0), "shin.R": (-.9, 0, 0), "thigh.L": (.25, .15, 0), "shin.L": (-.5, 0, 0), "tail1": (.5, 0, 0), "tail2": (.4, 0, 0)})
    clip(arm, "launched", [(0, flung, {}), (10, merge(flung, {"root": (.8, 0, 0), "arm.R": (2.2, -.9, 0), "thigh.L": (.55, .15, 0)}), {}), (20, flung, {})])
    # Victory: sweep the weapon up, then settle into a proud stance.
    raise_ = merge(ready, {"hips": (0, 0, 0), "chest": (.2, 0, -.2), "head": (.3, 0, .2), "arm.R": (2.95, -.2, 0), "fore.R": (.1, 0, 0), "weapon.R": (-1.5, 0, 0),
                           "arm.L": (.15, .9, 0), "fore.L": (1.2, 0, 0), "thigh.R": (-.05, -.14, 0), "shin.R": (0, 0, 0), "thigh.L": (.14, .14, 0), "shin.L": (-.18, 0, 0),
                           "tail1": (-.5, 0, 0), "tail2": (-.4, 0, 0), "side.R": (0, -.4, 0), "side.L": (0, .4, 0)})
    wind = merge(ready, {"chest": (-.3, 0, .5), "head": (.1, 0, -.4), "arm.R": (-.5, -.5, 0), "fore.R": (.8, 0, 0), "thigh.R": (.4, -.1, 0), "shin.R": (-.8, 0, 0), "thigh.L": (.4, .1, 0), "shin.L": (-.8, 0, 0)})
    keys = [(0, ready, {}), (7, wind, {"hips": (0, 0, -.14)}), (14, blend(wind, raise_, 1.08), {"hips": (0, 0, .03)}), (20, raise_, {})]
    for i in range(1, 7):
        breath = math.sin(i / 6 * math.tau)
        keys.append((20 + i * 10, merge(raise_, {"chest": (.2 + breath * .04, 0, -.2), "tail2": (-.4 - breath * .15, 0, 0)}), {"hips": (0, 0, breath * .01)}))
    clip(arm, "victory", keys)
    # Defeat: stagger, drop to the knees, fall back.
    hit = merge(ready, {"chest": (.5, 0, .3), "head": (.5, 0, 0), "arm.R": (-.3, -1.0, 0), "arm.L": (-.2, 1.1, 0), "thigh.R": (-.3, -.1, 0), "shin.R": (-.5, 0, 0)})
    kneel = merge(ready, {"chest": (-.45, 0, 0), "head": (-.5, 0, 0), "arm.R": (.25, -.3, 0), "arm.L": (.25, .3, 0), "fore.R": (.15, 0, 0), "fore.L": (.15, 0, 0), "weapon.R": (-.4, 0, 0),
                          "thigh.R": (.25, -.14, 0), "shin.R": (-1.85, 0, 0), "thigh.L": (.25, .14, 0), "shin.L": (-1.85, 0, 0), "tail1": (.3, 0, 0), "tail2": (.9, 0, 0)})
    down = merge(ready, {"root": (1.5, 0, 0), "chest": (.1, 0, .15), "head": (-.15, 0, .5), "arm.R": (.2, -1.3, 0), "arm.L": (.3, 1.1, 0), "fore.R": (.3, 0, 0), "weapon.R": (0, 0, 0),
                         "thigh.R": (.2, -.22, 0), "shin.R": (-.5, 0, 0), "thigh.L": (0, .16, 0), "shin.L": (-.1, 0, 0), "tail1": (.1, 0, 0), "tail2": (.1, 0, 0)})
    clip(arm, "defeat", [(0, ready, {}), (5, hit, {"hips": (0, -.08, -.04)}), (15, kneel, {"hips": (0, 0, -.52)}), (24, kneel, {"hips": (0, 0, -.54)}),
                         (36, down, {"root": (0, 0, .16)}), (40, merge(down, {"head": (.1, 0, .5)}), {"root": (0, 0, .13)}), (45, down, {"root": (0, 0, .14)})])
    # guard: braced low behind crossed arms and weapon.
    keys = []
    for i in range(5):
        k = i / 4
        s = math.sin(k * TAU)
        keys.append((i * 8, merge(ready, {
            "hips": (0, 0, -.5), "chest": (-.3 + s * .02, 0, .25), "head": (.25, 0, -.15),
            "arm.R": (1.25, .55, 0), "fore.R": (1.35, 0, 0), "weapon.R": (.35, 0, -.9),
            "arm.L": (1.15, -.55, 0), "fore.L": (1.45, 0, 0), "weapon.L": (.2, 0, .9),
            "thigh.R": (-.45, -.2, 0), "shin.R": (-.55, 0, 0), "thigh.L": (.75, .2, 0), "shin.L": (-.95, 0, 0),
            "tail1": (-.3 - s * .05, 0, 0), "float": (0, 0, k * TAU)}), {"hips": (0, 0, -.2 + s * .006)}))
    clip(arm, "guard", keys)


# -- signature techniques ------------------------------------------------------
def signature(arm, S, ready):
    """"skill": 1 s, releases at frame 12. "burst": 2 s, wind-up to frame 30, releases at frame 36."""
    kind = S.get("extra", "")
    TAU, P = math.tau, math.pi
    def p(**d):
        """Pose shorthand: aR=upper arm right, fR=forearm, wR=weapon, tR=thigh, sR=shin, c=chest, h=head."""
        names = dict(aR="arm.R", fR="fore.R", wR="weapon.R", aL="arm.L", fL="fore.L", wL="weapon.L",
                     tR="thigh.R", sR="shin.R", tL="thigh.L", sL="shin.L", c="chest", h="head", hp="hips",
                     r="root", t1="tail1", t2="tail2", dR="side.R", dL="side.L", fl="float")
        return merge(ready, {names[k]: v for k, v in d.items()})
    wide = dict(tR=(.1, -.5, 0), sR=(-.5, 0, 0), tL=(.1, .5, 0), sL=(-.5, 0, 0))
    crouch = p(c=(-.55, 0, 0), h=(.45, 0, 0), tR=(1.1, -.2, 0), sR=(-1.8, 0, 0), tL=(.6, .2, 0), sL=(-1.5, 0, 0),
               aR=(-.5, -.5, 0), aL=(-.5, .5, 0), t1=(-.2, 0, 0), dR=(0, -.5, 0), dL=(0, .5, 0))
    both_up = p(c=(.25, 0, 0), h=(.35, 0, 0), aR=(2.9, -.3, 0), fR=(.3, 0, 0), aL=(2.9, .3, 0), fL=(.3, 0, 0),
                wR=(-.4, 0, 0), t1=(-.7, 0, 0), t2=(-.6, 0, 0), dR=(0, -.8, 0), dL=(0, .8, 0), **wide)
    slam = p(c=(-.9, 0, 0), h=(.65, 0, 0), aR=(.8, -.15, 0), aL=(.8, .15, 0), wR=(-.6, 0, 0), t1=(-1.0, 0, 0), t2=(-.7, 0, 0),
             tR=(1.2, -.3, 0), sR=(-1.6, 0, 0), tL=(.3, .5, 0), sL=(-1.2, 0, 0), dR=(-.3, -.8, 0), dL=(-.3, .8, 0))
    lunge = p(c=(-.6, 0, .3), h=(.45, 0, -.4), aR=(1.65, -.1, 0), fR=(0, 0, 0), wR=(-.25, 0, 0), aL=(-1.2, .5, 0),
              tR=(1.15, 0, 0), sR=(-1.0, 0, 0), tL=(-.8, 0, 0), sL=(-.2, 0, 0), t1=(-1.2, 0, 0), t2=(-.4, 0, 0), dR=(-1.0, -.3, 0), dL=(-1.0, .3, 0))
    coil = p(hp=(0, 0, -.8), c=(-.25, 0, -.7), h=(.1, 0, 1.2), aR=(-.9, -.6, 0), fR=(1.3, 0, 0), wR=(-.5, 0, 0), aL=(1.3, .2, -.4), fL=(.6, 0, 0),
             tR=(-.5, -.3, 0), sR=(-.6, 0, 0), tL=(.8, .2, 0), sL=(-1.1, 0, 0))
    sweep = p(hp=(0, 0, .55), c=(-.2, 0, .75), h=(0, 0, -1.0), aR=(1.4, .1, .9), fR=(.1, 0, 0), aL=(-.8, .9, 0), t1=(-.4, 0, .7), t2=(-.3, 0, .7), **wide)
    palms = p(c=(-.1, 0, 0), h=(.1, 0, 0), aR=(1.55, .3, 0), fR=(.1, 0, 0), aL=(1.55, -.3, 0), fL=(.1, 0, 0), wR=(.3, 0, 0),
              tR=(.6, -.3, 0), sR=(-.7, 0, 0), tL=(-.5, .3, 0), sL=(-.3, 0, 0), t1=(-.8, 0, 0))
    gather = p(c=(.15, 0, 0), h=(-.2, 0, 0), aR=(.7, -.2, .8), fR=(1.5, 0, 0), aL=(.7, .2, -.8), fL=(1.5, 0, 0), **wide)
    raise_one = p(c=(.2, 0, 0), h=(.4, 0, 0), aR=(3.0, -.12, 0), fR=(0, 0, 0), wR=(-1.55, 0, 0), aL=(.2, 1.2, 0), t1=(-.6, 0, 0), t2=(-.5, 0, 0), **wide)
    point = p(c=(-.2, 0, .5), h=(.1, 0, -.6), aR=(1.57, -.05, 0), fR=(0, 0, 0), wR=(-.05, 0, 0), aL=(-.7, .8, 0), tR=(.7, 0, 0), sR=(-.7, 0, 0), tL=(-.6, .2, 0), t1=(-.7, 0, 0))
    cross = p(c=(-.3, 0, 0), aR=(1.2, .7, 0), fR=(1.0, 0, 0), aL=(1.2, -.7, 0), fL=(1.0, 0, 0), wR=(.4, 0, -.5), wL=(.4, 0, .5), tR=(.9, 0, 0), sR=(-1.3, 0, 0), tL=(.2, 0, 0), sL=(-.9, 0, 0))
    open_ = p(c=(.3, 0, 0), h=(.3, 0, 0), aR=(.5, -1.7, 0), fR=(.1, 0, 0), aL=(.5, 1.7, 0), fL=(.1, 0, 0), wR=(-.3, 0, -.6), wL=(-.3, 0, .6),
              tR=(.2, -.2, 0), sR=(-.2, 0, 0), tL=(-.3, .2, 0), sL=(-.7, 0, 0), t1=(-.5, 0, 0), t2=(-.5, 0, 0), dR=(0, -1.0, 0), dL=(0, 1.0, 0))
    def turned(q, a): return merge(q, {"root": (0, 0, a)})

    # (wind-up, release, follow-through), with hip heights
    skill = {
        "fire":      ((coil, -.22), (lunge, -.3), (lunge, -.26)),
        "water":     ((coil, -.14), (turned(open_, 3.6), 0), (turned(open_, TAU), -.04)),
        "lightning": ((crouch, -.34), (lunge, -.22), (sweep, -.18)),
        "ice":       ((raise_one, .04), (slam, -.36), (slam, -.36)),
        "nature":    ((both_up, .06), (slam, -.34), (palms, -.12)),
        "earth":     ((both_up, .12), (slam, -.42), (slam, -.4)),
        "wind":      ((crouch, -.3), (turned(open_, 4.2), .25), (turned(open_, TAU), .12)),
        "light":     ((raise_one, .02), (point, -.14), (point, -.14)),
        "dark":      ((coil, -.2), (turned(sweep, 2.5), -.18), (turned(sweep, TAU), -.16)),
        "metal":     ((coil, -.28), (slam, -.34), (slam, -.32)),
        "void":      ((gather, -.12), (palms, -.16), (palms, -.14)),
    }.get(kind, ((coil, -.2), (lunge, -.2), (lunge, -.2)))
    (w, wz), (r, rz), (f, fz) = skill
    lift = lambda z: {"hips": (0, 0, z)}
    clip(arm, "skill", [(0, ready, {}), (8, w, lift(wz)), (12, r, lift(rz)), (20, f, lift(fz)), (30, turned(ready, TAU) if kind in ("water", "wind", "dark") else ready, {})])

    # Ultimates: gather, rise into the air, then release with the whole body.
    hover = dict(tR=(.7, -.1, 0), sR=(-1.3, 0, 0), tL=(-.2, .1, 0), sL=(-.4, 0, 0))
    rise = {
        "earth": merge(both_up, {"thigh.R": (1.4, -.3, 0), "shin.R": (-1.9, 0, 0)}),
        "metal": merge(raise_one, {"arm.L": (2.8, .2, 0), "fore.L": (.4, 0, 0)}),
        "water": turned(open_, TAU), "wind": turned(open_, TAU * 2), "light": raise_one,
        "lightning": raise_one, "void": merge(open_, {"thigh.R": hover["tR"], "shin.R": hover["sR"]}),
        "dark": merge(both_up, {"chest": (.5, 0, 0)}), "nature": open_, "ice": both_up,
        "fire": merge(coil, {"thigh.R": hover["tR"], "shin.R": hover["sR"], "arm.R": (2.7, -.6, 0)}),
    }.get(kind, both_up)
    release = {"fire": slam, "water": palms, "lightning": point, "ice": slam, "nature": slam, "earth": slam,
               "wind": turned(sweep, TAU), "light": point, "dark": sweep, "metal": slam, "void": palms}.get(kind, slam)
    if kind == "water": release = turned(palms, TAU)
    if kind == "wind": release = turned(sweep, TAU * 2)
    height = {"earth": .9, "water": .45, "wind": .8, "lightning": .5, "light": .55, "void": .6, "dark": .7, "fire": .75, "ice": .6, "nature": .3, "metal": .85}.get(kind, .5)
    low = {"fire": -.34, "ice": -.38, "nature": -.36, "earth": -.45, "metal": -.42}.get(kind, -.16)
    keys = [(0, ready, {}), (7, crouch, lift(-.34)), (10, crouch, lift(-.36))]
    if kind in ("water", "wind"):
        turns = 1 if kind == "water" else 2
        for i in range(1, turns * 4 + 1):
            keys.append((10 + i * 20 // (turns * 4), turned(open_, i * TAU / 4), lift(height * i / (turns * 4))))
    else:
        keys += [(18, rise, lift(height * .8)), (30, merge(rise, {"float": (0, 0, 4)}), lift(height))]
    keys += [(33, merge(rise, {"float": (0, 0, 5)}), lift(height + .06)), (36, release, lift(low)), (48, release, lift(low + .02)), (60, turned(ready, release.get("root", (0, 0, 0))[2]), {})]
    clip(arm, "burst", keys)

    # "pose": a held stance that shows the fighter off in menus.
    shoulder = p(hp=(0, 0, -.35), c=(.06, 0, -.25), h=(-.05, 0, .55), aR=(2.35, -.45, 0), fR=(1.5, 0, 0), wR=(-2.0, 0, 0), aL=(.25, .55, 0), fL=(1.5, 0, 0),
                 tR=(-.05, -.2, 0), sR=(-.05, 0, 0), tL=(.35, .22, 0), sL=(-.5, 0, 0), t1=(-.35, 0, .2))
    salute = p(c=(.14, 0, -.2), h=(.12, 0, .25), aR=(.2, -1.15, 0), fR=(.2, 0, 0), wR=(-.5, 0, -.3), aL=(1.35, .15, -.3), fL=(1.25, 0, 0),
               tR=(-.08, -.22, 0), tL=(.18, .22, 0), sL=(-.2, 0, 0), t1=(-.45, 0, 0), t2=(-.4, 0, 0), dR=(0, -.45, 0), dL=(0, .45, 0))
    dance = p(hp=(0, 0, .25), c=(.12, .12, .2), h=(-.05, -.1, -.25), aR=(2.5, -.9, 0), fR=(.6, 0, 0), aL=(.5, 1.35, 0), fL=(.3, 0, 0),
              tR=(.85, -.05, 0), sR=(-1.65, 0, 0), tL=(-.08, .1, 0), t1=(-.5, 0, .4), t2=(-.4, 0, .4), dR=(0, -.9, 0), dL=(0, .6, 0))
    # Square-on with the hands open at the sides, as on the reference board.
    hero = p(hp=(0, 0, 0), c=(.06, 0, -.1), h=(0, 0, .18), aR=(.1, -.36, 0), fR=(.4, 0, 0), wR=(-1.35, 0, -.15), aL=(.1, .36, 0), fL=(.4, 0, 0), wL=(-1.35, 0, .15),
             tR=(-.02, -.09, 0), sR=(-.03, 0, 0), tL=(.08, .11, 0), sL=(-.1, 0, 0), t1=(-.12, 0, 0), t2=(-.08, 0, 0))
    ready_low = p(hp=(0, 0, -.4), c=(-.35, 0, -.1), h=(.3, 0, .4), aR=(-.75, -.6, 0), fR=(.5, 0, 0), wR=(-.8, 0, 0), aL=(1.3, .3, 0), fL=(.9, 0, 0),
                  tR=(-.4, -.3, 0), sR=(-.55, 0, 0), tL=(.95, .3, 0), sL=(-1.2, 0, 0), t1=(-.5, 0, -.3))
    chosen, depth = {"water": (dance, 0), "nature": (dance, 0), "wind": (dance, .02), "dark": (shoulder, -.03),
                     "void": (gather, -.08), "lightning": (ready_low, -.24), "metal": (shoulder, -.04)}.get(kind, (hero, -.01))
    keys = []
    for i in range(5):
        s = math.sin(i / 4 * TAU)
        breath = dict(chosen)
        chest = breath.get("chest", (0, 0, 0))
        breath["chest"] = (chest[0] + s * .035, chest[1], chest[2])
        breath["tail2"] = (-.3 - s * .12, 0, 0)
        breath["float"] = (0, 0, i / 4 * TAU)
        keys.append((i * 14, breath, lift(depth + s * .008)))
    clip(arm, "pose", keys)


# -- assembly -----------------------------------------------------------------------
def armature(name):
    data = bpy.data.armatures.new(name)
    arm = bpy.data.objects.new("Skeleton", data)
    bpy.context.collection.objects.link(arm)
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode="EDIT")
    for bn, (head, tail, parent) in BONES.items():
        eb = data.edit_bones.new(bn)
        eb.head, eb.tail = (head[0], head[1], lift(head[2])), (tail[0], tail[1], lift(tail[2]))
        if parent: eb.parent = data.edit_bones[parent]
    bpy.ops.object.mode_set(mode="OBJECT")
    return arm

def make(S):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.render.fps = FPS
    arm = armature(S["name"])
    m = Mesh(S.get("bulk", 1.0))
    if S.get("extra") == "straw":
        outfit(m, S)
        m.ball((0, 0, 1.66), .2, CLOTH, rgb("c8a860"), "head", seg=12)
        for s in (-1, 1):
            m.tube((0, 0, 1.3), (s * .52, 0, 1.3), .045, .04, CLOTH, rgb("6a4a28"), "chest", seg=6)
            m.shard((s * .06, .19, 1.62), (s * .11, .17, 1.72), .02, CLOTH, BLACK, BLACK, "head")
    else:
        body(m, S)
        coat(m, S, S.get("length", 1.0), S.get("ragged", 0.0), S.get("open", True))
        hair(m, S)
        outfit(m, S)
        if S["name"] in CAPES: cape(m, S, *CAPES[S["name"]])
        wisps(m, S, S.get("wisps", 8))
        w = S["weapon"]
        weapon(m, S, w, "R")
        if S.get("dual"): weapon(m, S, w, "L")
    m.restyle()
    m.build("Body", arm)
    a = Mesh()
    awaken_form(a, S)
    a.restyle()
    a.build("Awaken", arm)
    animations(arm, S)
    path = os.path.join(OUT, S["name"] + ".glb")
    bpy.ops.export_scene.gltf(filepath=path, export_format="GLB", export_animation_mode="NLA_TRACKS",
                              export_yup=True, export_tangents=False, export_optimize_animation_size=False,
                              export_force_sampling=True, export_def_bones=False)
    print(f"BUILT {S['name']}: {len(m.v)} + {len(a.v)} verts")


def F(name, color, accent2, coat_, hem, **kw):
    return dict(name=name, color=color, accent2=accent2, coat=coat_, hem=hem, trim=coat_, **kw)

SPECS = [
    # fighters (file name = element), following the reference board
    F("fire", "ff4a1c", "ffc02a", "a8140e", "ff3818", hair="flame", extra="fire", weapon="flameblade", wisps=10, plate="3a1016", suit="1c1018"),
    F("water", "2a8cff", "8ae8ff", "1b55c8", "8fd0ff", hair="waves", extra="water", weapon="rings", dual=True, stance="light", female=True, wisps=7, plate="163066", edge="cfe8ff", armour=.3, flare=.37),
    F("lightning", "ffd21e", "fff6a0", "564414", "e8aa10", hair="bolt", extra="lightning", weapon="boltblade", wisps=9, bulk=.96, plate="b88a10", edge="ffe070", suit="17141c"),
    F("ice", "7fd0ff", "eaffff", "e8f0ff", "5a96e8", hair="frost", extra="ice", weapon="crystalblade", wisps=6, plate="9ab8e0", edge="ffffff", suit="16223e", flare=.34),
    F("nature", "4fe04a", "d8ff7a", "2a7a2c", "8ad848", hair="leaf", extra="nature", weapon="staff", stance="polearm", wisps=6, plate="1c3a1c", suit="121c14"),
    F("earth", "e0a040", "ffd870", "6a4420", "c08a40", hair="crown", extra="earth", weapon="gauntlets", dual=True, stance="heavy", bulk=1.28, length=.8, wisps=2, plate="9a6c30", armour=1.0, suit="1e150e", collar=.6),
    F("wind", "d8ecff", "9ac8ff", "eef2fa", "a8c8f8", hair="gale", extra="wind", weapon="fans", dual=True, stance="light", bulk=.94, wisps=5, plate="dfe8f6", edge="7fb8f0", suit="1c2848", armour=.3, flare=.37),
    F("light", "ffe27a", "ffffff", "f6efdc", "e8c050", hair="radiant", extra="light", weapon="sword", wisps=4, plate="f0e0b0", edge="d8a830", suit="3a3044", skin="a08a9a", armour=.8),
    F("darkness", "9a3cff", "e070ff", "3a1266", "8a2ad0", hair="shadow", extra="dark", weapon="scythe", stance="polearm", ragged=.9, plate="1c0c30", edge="a868e0", suit="0e0a16", wisps=8),
    F("metal", "aab8d0", "ffffff", "2c3240", "7a8498", hair="knight", extra="metal", weapon="greatblade", stance="heavy", bulk=1.14, wisps=0, plate="8a94a8", edge="e8ecf4", armour=1.0, collar=.8, faceless=True),
    F("void", "e040ff", "7a5cff", "240a40", "7a18c0", hair="void", extra="void", weapon="voidorb", stance="light", bulk=.9, length=.9, wisps=5, plate="1a0a30", edge="d070ff", faceless=False, skin="3a2450", eyes="ff90ff"),
    # enemies
    F("elementless", "c8c4e0", "8880a8", "1c1a26", "4a4660", extra="", hair="horns", weapon="sword", ragged=1.0, wisps=0, length=.75, faceless=True, edge="6f6a80", armour=.5),
    F("caster", "b070ff", "d0b0ff", "241638", "56387a", hair="hood", extra="", weapon="staff", stance="polearm", wisps=3, open=False, faceless=True, edge="6f6a80", armour=.5),
    F("bulwark", "a8b4c8", "e0e8ff", "20242e", "626c80", hair="helm", extra="shield", weapon="hammer", stance="heavy", bulk=1.4, length=.6, wisps=0, faceless=True, edge="6f6a80", armour=.5),
    F("flanker", "6affc8", "c0ffe8", "10241f", "24705a", hair="hood", extra="", weapon="daggers", dual=True, bulk=.85, length=.55, wisps=2, faceless=True, edge="6f6a80", armour=.5),
    F("warden", "8ae070", "d8ff9a", "14241a", "3e6a38", hair="horns", extra="armour", weapon="trident", stance="polearm", bulk=1.12, faceless=True, edge="6f6a80", armour=.5),
    F("wisp", "ffe860", "ffffff", "2a2610", "8a7820", hair="void", extra="void", weapon="voidorb", stance="light", bulk=.75, length=.5, wisps=8, faceless=True, edge="6f6a80", armour=.5),
    F("elite", "ff6a4a", "ffc0a0", "24100e", "70302a", hair="helm", extra="armour", weapon="greatblade", stance="heavy", bulk=1.3, wisps=6, ragged=.5, faceless=True, edge="6f6a80", armour=.5),
    F("titan", "ffb040", "ffe090", "2a2018", "6a5238", hair="rock", extra="earth", weapon="hammer", stance="heavy", bulk=1.75, length=.65, wisps=4, faceless=True, edge="6f6a80", armour=.5),
    F("catalyst", "f0e8ff", "c080ff", "1a1028", "d8d0f0", hair="void", extra="catalyst", weapon="scythe", stance="polearm", bulk=1.05, wisps=14, faceless=True, edge="6f6a80", armour=.5),
    F("dummy", "c8a860", "e8d090", "6a4a28", "c8a860", extra="straw", weapon="sword", wisps=0),
]

if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    only = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    for spec in SPECS:
        if not only or spec["name"] in only:
            make(spec)
