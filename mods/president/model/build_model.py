"""Build the OpenBonk "President" character entirely from code.

A chunky low-poly cartoon man in a dark suit with a huge chestnut mane, long
sideburns and a chainsaw held in both hands, plus the rig, weights, the five
looping OpenBonk actions and the surfboard. Nothing external is used (no
model, texture or image) and the output is deterministic.

Usage (Blender 5.1):
  blender --factory-startup -b --python-exit-code 1 \
      --python mods/president/model/build_model.py -- OUTPUT_DIR

Writes OUTPUT_DIR/president.blend and OUTPUT_DIR/president.fbx and prints a
PRESIDENT_REPORT line (triangles, height, bones, clips, IK reach).
"""
import json
import math
import os
import random
import sys

import bmesh
import bpy
from mathutils import Matrix, Quaternion, Vector

FPS = 30
TAU = 2.0 * math.pi
# The model is designed in metres below and uniformly scaled by this factor at
# the end (mesh, bones and location keys), giving a total height of about 2.4.
FINAL_SCALE = 1.025
UP = Vector((0.0, 0.0, 1.0))


# ---------------------------------------------------------------------------
# Math helpers

def lerp(a, b, t):
    return a + (b - a) * t


def smoothstep(e0, e1, x):
    t = min(1.0, max(0.0, (x - e0) / (e1 - e0)))
    return t * t * (3.0 - 2.0 * t)


def rot(pitch=0.0, roll=0.0, yaw=0.0):
    """Rotation in armature axes, in degrees. +pitch leans toward -Y (the
    character's front), +roll toward +X (its left), +yaw turns it left."""
    return (Quaternion((0.0, 0.0, 1.0), math.radians(yaw))
            @ Quaternion((0.0, 1.0, 0.0), math.radians(roll))
            @ Quaternion((1.0, 0.0, 0.0), math.radians(pitch)))


def m4(q, origin=None):
    m = q.to_matrix().to_4x4()
    if origin is not None:
        m.translation = origin
    return m


def frame(origin, y_axis, z_hint):
    """Bone-style matrix: Y along y_axis, Z toward z_hint, X = Y x Z."""
    y = y_axis.normalized()
    z = z_hint - y * z_hint.dot(y)
    if z.length < 1e-6:
        z = Vector((0.0, -1.0, 0.0)) if abs(y.y) < 0.9 else UP.copy()
        z = z - y * z.dot(y)
    z.normalize()
    x = y.cross(z)
    m = Matrix((x, y, z)).transposed().to_4x4()
    m.translation = origin
    return m


def ik(shoulder, target, l1, l2, pole):
    """Two-bone IK. Returns elbow, reached wrist, bend direction, reach ratio, miss."""
    d = target - shoulder
    dist = max(d.length, 1e-6)
    dirv = d / dist
    dc = min(max(dist, abs(l1 - l2) + 1e-3), (l1 + l2) * 0.9995)
    a = (l1 * l1 - l2 * l2 + dc * dc) / (2.0 * dc)
    h = math.sqrt(max(0.0, l1 * l1 - a * a))
    pp = pole - dirv * pole.dot(dirv)
    if pp.length < 1e-6:
        pp = dirv.orthogonal()
    pp.normalize()
    elbow = shoulder + dirv * a + pp * h
    wrist = shoulder + dirv * dc
    return elbow, wrist, pp, dist / (l1 + l2), (target - wrist).length


# ---------------------------------------------------------------------------
# Mesh accumulation: one skinned mesh, per-face material and smoothing,
# per-vertex bone weights.

MATERIALS = [  # name, sRGB 0-255, roughness, metallic
    ('Skin', (241, 188, 150), 0.8, 0.0),
    ('Hair', (88, 50, 30), 0.85, 0.0),
    ('HairLight', (114, 68, 40), 0.85, 0.0),
    ('Dark', (36, 24, 18), 0.8, 0.0),
    ('Suit', (40, 42, 50), 0.8, 0.0),
    ('Shirt', (240, 240, 234), 0.8, 0.0),
    ('Tie', (32, 44, 92), 0.7, 0.0),
    ('Black', (20, 20, 22), 0.65, 0.0),
    ('Eye', (248, 248, 242), 0.6, 0.0),
    ('Mouth', (104, 26, 30), 0.8, 0.0),
    ('Tongue', (196, 84, 86), 0.8, 0.0),
    ('SawBody', (236, 100, 18), 0.7, 0.0),
    ('SawBar', (60, 64, 70), 0.55, 0.35),
    ('SawChain', (204, 208, 214), 0.45, 0.5),
    ('Board', (116, 172, 223), 0.7, 0.0),
    ('Sun', (246, 180, 14), 0.7, 0.0),
]
MAT_NAMES = [m[0] for m in MATERIALS]
SMOOTH = 1.0   # smoothing angle (radians) for rounded parts; None = flat
HAIR_SMOOTH = 1.45


class Builder:
    def __init__(self):
        self.verts, self.weights = [], []
        self.faces, self.face_mat, self.face_smooth = [], [], []

    def add(self, verts, faces, mat, weights, smooth=None):
        base = len(self.verts)
        for v in verts:
            v = Vector(v)
            self.verts.append(v)
            self.weights.append(weights(v) if callable(weights) else {weights: 1.0})
        mi = MAT_NAMES.index(mat)
        for f in faces:
            self.faces.append([base + i for i in f])
            self.face_mat.append(mi)
            self.face_smooth.append(smooth)

    def add_bm(self, bm, matrix, mat, weights, smooth=None):
        if matrix.to_3x3().determinant() < 0.0:
            bmesh.ops.reverse_faces(bm, faces=bm.faces[:])
        bm.verts.index_update()
        verts = [matrix @ v.co for v in bm.verts]
        faces = [[v.index for v in f.verts] for f in bm.faces]
        bm.free()
        self.add(verts, faces, mat, weights, smooth)


def bm_new(verts, faces, recalc=True):
    bm = bmesh.new()
    vs = [bm.verts.new(Vector(v)) for v in verts]
    for f in faces:
        bm.faces.new([vs[i] for i in f])
    if recalc:
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    return bm


def bm_sphere(u, v):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=u, v_segments=v, radius=1.0)
    return bm


def bm_box(sx, sy, sz, chamfer=0.0):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=(sx, sy, sz), verts=bm.verts[:])
    if chamfer > 0.0:
        bmesh.ops.bevel(bm, geom=bm.edges[:], offset=chamfer, offset_type='OFFSET', segments=1,
                        profile=0.5, affect='EDGES', clamp_overlap=True)
    return bm


def bm_cylinder(segments, r1, r2, depth):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=segments,
                          radius1=r1, radius2=r2, depth=depth)
    return bm


def tube(points, radii, sides=8, up=UP, angle0=0.0, cap_start=True, cap_end=True):
    """Rings around a polyline (parallel-transported frame). A radius of 0
    collapses a ring to a tip; a (rx, ry) pair gives an elliptic section with
    rx along the up-hint direction."""
    pts = [Vector(p) for p in points]
    n = len(pts)
    tangents = [(pts[min(i + 1, n - 1)] - pts[max(i - 1, 0)]).normalized() for i in range(n)]
    nrm = up - tangents[0] * up.dot(tangents[0])
    if nrm.length < 1e-6:
        nrm = tangents[0].orthogonal()
    nrm.normalize()
    verts, rings, prev = [], [], tangents[0]
    for i, p in enumerate(pts):
        t = tangents[i]
        if i:
            nrm = prev.rotation_difference(t) @ nrm
            nrm = (nrm - t * nrm.dot(t)).normalized()
        prev = t
        side = t.cross(nrm)
        r = radii[i]
        rx, ry = (r, r) if isinstance(r, (int, float)) else r
        if rx <= 0.0 and ry <= 0.0:
            rings.append([len(verts)])
            verts.append(p)
            continue
        ring = []
        for k in range(sides):
            a = angle0 + TAU * k / sides
            ring.append(len(verts))
            verts.append(p + nrm * (math.cos(a) * rx) + side * (math.sin(a) * ry))
        rings.append(ring)
    faces = []
    for i in range(n - 1):
        a, b = rings[i], rings[i + 1]
        for k in range(sides):
            k2 = (k + 1) % sides
            if len(b) == 1:
                faces.append([a[k], a[k2], b[0]])
            elif len(a) == 1:
                faces.append([a[0], b[k2], b[k]])
            else:
                faces.append([a[k], a[k2], b[k2], b[k]])
    if cap_start and len(rings[0]) > 1:
        faces.append(rings[0][::-1])
    if cap_end and len(rings[-1]) > 1:
        faces.append(rings[-1])
    return verts, faces


def box_tube(points, half_thick, half_width, up):
    """Rectangular-section tube (sides aligned with up-hint and its normal)."""
    radii = [(half_thick * math.sqrt(2.0), half_width * math.sqrt(2.0)) if (half_thick or half_width) else 0.0
             for half_thick, half_width in zip(half_thick, half_width)]
    return tube(points, radii, sides=4, up=up, angle0=math.pi / 4.0)


def superellipse(hw, hd, n, p=3.0, cx=0.0, cy=0.0, z=0.0):
    pts = []
    for k in range(n):
        a = -math.pi / 2.0 + TAU * k / n
        c, s = math.cos(a), math.sin(a)
        pts.append(Vector((cx + hw * math.copysign(abs(c) ** (2.0 / p), c),
                           cy + hd * math.copysign(abs(s) ** (2.0 / p), s), z)))
    return pts


def loft(rings, cap_start=True, cap_end=True):
    verts, faces, idx = [], [], []
    for ring in rings:
        idx.append(list(range(len(verts), len(verts) + len(ring))))
        verts.extend(ring)
    n = len(rings[0])
    for i in range(len(rings) - 1):
        a, b = idx[i], idx[i + 1]
        for k in range(n):
            k2 = (k + 1) % n
            faces.append([a[k], a[k2], b[k2], b[k]])
    if cap_start:
        faces.append(idx[0][::-1])
    if cap_end:
        faces.append(idx[-1])
    return verts, faces


# ---------------------------------------------------------------------------
# Skeleton (rest pose = standing, chainsaw held at the waist)

HIP_X, HIP_Z, KNEE_Z, ANKLE_Z = 0.120, 0.700, 0.413, 0.125
SHOULDER_X, SHOULDER_Z = 0.300, 1.245
ARM_L1, ARM_L2, HAND_OFFSET = 0.300, 0.280, 0.055
LEG_L1, LEG_L2 = HIP_Z - KNEE_Z, KNEE_Z - ANKLE_Z
ARM_POLE = {'L': Vector((0.80, 0.30, -0.52)), 'R': Vector((-0.80, 0.30, -0.52))}
# Chainsaw frame: origin at the rear-handle grip, bar along -Y, slightly raised.
C_BASE = Matrix.Translation((-0.060, -0.285, 0.905)) @ m4(rot(pitch=-6.0, yaw=-18.0))
GRIP_LOCAL = {'R': Vector((0.0, 0.0, 0.0)), 'L': Vector((0.025, -0.125, 0.198))}
GRIP_AXIS_LOCAL = {'R': Vector((0.0, 1.0, 0.0)), 'L': Vector((1.0, 0.0, 0.0))}
SIDES = (('L', 1.0), ('R', -1.0))

BONE_ORDER = ['Hips', 'Spine', 'Chest', 'Neck', 'Head',
              'UpperArm.L', 'LowerArm.L', 'Hand.L', 'UpperArm.R', 'LowerArm.R', 'Hand.R', 'Chainsaw',
              'UpperLeg.L', 'LowerLeg.L', 'Foot.L', 'UpperLeg.R', 'LowerLeg.R', 'Foot.R']
PARENT = {'Hips': None, 'Spine': 'Hips', 'Chest': 'Spine', 'Neck': 'Chest', 'Head': 'Neck',
          'UpperArm.L': 'Chest', 'LowerArm.L': 'UpperArm.L', 'Hand.L': 'LowerArm.L',
          'UpperArm.R': 'Chest', 'LowerArm.R': 'UpperArm.R', 'Hand.R': 'LowerArm.R', 'Chainsaw': 'Hand.R',
          'UpperLeg.L': 'Hips', 'LowerLeg.L': 'UpperLeg.L', 'Foot.L': 'LowerLeg.L',
          'UpperLeg.R': 'Hips', 'LowerLeg.R': 'UpperLeg.R', 'Foot.R': 'LowerLeg.R'}


def rest_skeleton():
    fwd = Vector((0.0, -1.0, 0.0))
    bones = {
        'Hips': ((0, 0, 0.74), (0, 0, 0.88), fwd),
        'Spine': ((0, 0, 0.88), (0, 0, 1.08), fwd),
        'Chest': ((0, 0, 1.08), (0, 0, 1.34), fwd),
        'Neck': ((0, 0, 1.34), (0, 0, 1.47), fwd),
        'Head': ((0, 0, 1.47), (0, 0, 1.95), fwd),
    }
    grips = {}
    for side, sx in SIDES:
        bones['UpperLeg.' + side] = ((sx * HIP_X, 0, HIP_Z), (sx * HIP_X, 0, KNEE_Z), fwd)
        bones['LowerLeg.' + side] = ((sx * HIP_X, 0, KNEE_Z), (sx * HIP_X, 0, ANKLE_Z), fwd)
        bones['Foot.' + side] = ((sx * HIP_X, 0, ANKLE_Z), (sx * HIP_X, -0.16, 0.03), UP)
        shoulder = Vector((sx * SHOULDER_X, 0.0, SHOULDER_Z))
        grip = C_BASE @ GRIP_LOCAL[side]
        u = (grip - shoulder).normalized()
        for _ in range(8):
            elbow, wrist, bend, _, _ = ik(shoulder, grip - u * HAND_OFFSET, ARM_L1, ARM_L2, ARM_POLE[side])
            u = (grip - elbow).normalized()
        bones['UpperArm.' + side] = (shoulder, elbow, bend)
        bones['LowerArm.' + side] = (elbow, wrist, bend)
        bones['Hand.' + side] = (wrist, wrist + u * 0.09, C_BASE.to_3x3() @ UP)
        grips[side] = (grip, u)
    saw_up = C_BASE.to_3x3() @ UP
    bones['Chainsaw'] = (C_BASE.translation, C_BASE @ Vector((0.0, -0.3, 0.0)), saw_up)
    return {k: (Vector(h), Vector(t), Vector(z)) for k, (h, t, z) in bones.items()}, grips


# ---------------------------------------------------------------------------
# Head: skull surface and helpers for features placed on it

HC = Vector((0.0, 0.012, 1.775))
SKULL = (0.272, 0.265, 0.305)


def head_dir(theta, phi):
    """theta 0 = front (-Y), +90 = character's left (+X); phi = elevation."""
    t, p = math.radians(theta), math.radians(phi)
    return Vector((math.cos(p) * math.sin(t), -math.cos(p) * math.cos(t), math.sin(p)))


def skull_r(d):
    d = d.normalized()
    r = 1.0 / math.sqrt((d.x / SKULL[0]) ** 2 + (d.y / SKULL[1]) ** 2 + (d.z / SKULL[2]) ** 2)
    if d.z < -0.25:  # a slightly narrower jaw
        k = smoothstep(-0.25, -0.95, d.z)
        r *= 1.0 - 0.14 * k * (d.x * d.x / max(1e-6, d.x * d.x + d.y * d.y))
    return r


def skull_point(d, offset=0.0):
    d = d.normalized()
    return HC + d * (skull_r(d) + offset)


def skull_normal(d):
    d = d.normalized()
    t1 = d.cross(UP if abs(d.z) < 0.95 else Vector((1.0, 0.0, 0.0))).normalized()
    t2 = d.cross(t1).normalized()
    p0 = skull_point(d)
    n = (skull_point(d + t1 * 1e-3) - p0).cross(skull_point(d + t2 * 1e-3) - p0).normalized()
    return n if n.dot(d) > 0.0 else -n


def surface_frame(theta, phi, offset=0.0):
    """Matrix on the skull surface: X along the surface to the character's
    left, Y into the head, Z up along the surface."""
    d = head_dir(theta, phi)
    n = skull_normal(d)
    y = -n
    z = (UP - n * UP.dot(n)).normalized()
    x = y.cross(z)
    m = Matrix((x, y, z)).transposed().to_4x4()
    m.translation = skull_point(d, offset)
    return m


def face_plate(b, theta, phi, shape, offset, depth, mat, smooth=SMOOTH):
    """A thin prism whose outline (x, z in the surface frame) is projected on the skull."""
    f = surface_frame(theta, phi)
    front, back = [], []
    for x, z in shape:
        d = (f @ Vector((x, 0.0, z))) - HC
        front.append(skull_point(d, offset))
        back.append(skull_point(d, offset - depth))
    n = len(shape)
    faces = [list(range(n)), [n + i for i in reversed(range(n))]]
    faces += [[i, (i + 1) % n, n + (i + 1) % n, n + i] for i in range(n)]
    b.add_bm(bm_new(front + back, faces), Matrix.Identity(4), mat, 'Head', smooth)


# Hair -----------------------------------------------------------------------

def dir_angles(d):
    d = d.normalized()
    return math.degrees(math.atan2(d.x, -d.y)), math.degrees(math.asin(max(-1.0, min(1.0, d.z))))


def hair_phi_min(theta):
    a = abs(theta)
    if a <= 28.0:
        return 42.0
    if a <= 84.0:
        return lerp(42.0, 0.0, smoothstep(28.0, 84.0, a))
    if a <= 118.0:
        return lerp(0.0, -12.0, smoothstep(84.0, 118.0, a))
    return lerp(-12.0, -58.0, smoothstep(118.0, 168.0, a))


_bump_rng = random.Random(1987)
HAIR_BUMPS = [(head_dir(_bump_rng.uniform(-180.0, 180.0), _bump_rng.uniform(-20.0, 80.0)),
               _bump_rng.uniform(0.008, 0.02)) for _ in range(14)]


def hair_thickness(d):
    """Cap thickness: fuller at the sides and back than on top."""
    theta, phi = dir_angles(d)
    t = 0.05 + 0.05 * abs(theta) / 180.0
    t += 0.065 * max(0.0, math.sin(math.radians(phi)))
    t += 0.075 * abs(math.sin(math.radians(theta))) * max(0.0, math.cos(math.radians(phi)))
    for bd, amp in HAIR_BUMPS:
        t += amp * math.exp(-(1.0 - d.normalized().dot(bd)) / 0.035)
    return t


def shell_point(d, lift=0.0):
    """Point on the outer surface of the hair cap (plus lift) in direction d."""
    d = d.normalized()
    phi = math.degrees(math.asin(max(-1.0, min(1.0, d.z))))
    return HC + d * (skull_r(d) + hair_thickness(d) + lift) + Vector((0.0, 0.04 * max(0.0, math.sin(math.radians(phi))), 0.0))


def build_hair_cap(b):
    cols, rows, phi_top = 14, 5, 76.0
    verts = []

    def add(v):
        verts.append(v)
        return len(verts) - 1

    outer = [[0] * (rows + 1) for _ in range(cols)]
    inner = [[0] * (rows + 1) for _ in range(cols)]
    for i in range(cols):
        theta = -180.0 + 360.0 * i / cols
        pmin = hair_phi_min(theta)
        for j in range(rows + 1):
            d = head_dir(theta, lerp(pmin, phi_top, j / rows))
            outer[i][j] = add(shell_point(d))
            inner[i][j] = add(skull_point(d, -0.03))
    ring = [verts[outer[i][rows]] for i in range(cols)]
    top_o = add(sum(ring, Vector()) / cols + Vector((0.0, 0.0, 0.03)))
    top_i = add(skull_point(UP, -0.03))
    faces = []
    for i in range(cols):
        i2 = (i + 1) % cols
        for j in range(rows):
            faces.append([outer[i][j], outer[i2][j], outer[i2][j + 1], outer[i][j + 1]])
            faces.append([inner[i][j], inner[i][j + 1], inner[i2][j + 1], inner[i2][j]])
        faces.append([outer[i][rows], outer[i2][rows], top_o])
        faces.append([inner[i][rows], top_i, inner[i2][rows]])
        faces.append([inner[i][0], inner[i2][0], outer[i2][0], outer[i][0]])
    b.add_bm(bm_new(verts, faces), Matrix.Identity(4), 'Hair', 'Head', SMOOTH)


# Broad, rounded, wavy clumps lying on the cap; each flows along it
# (back / down / out) and lifts away at the end. Mirrored unless on the
# centre line. theta, phi, length, width, thickness, (back, down, out), lift, light
HAIR_CLUMPS = [
    # front: swept up and back from the hairline
    (0, 44, 0.40, 0.22, 0.12, (1.0, -0.30, 0.0), 0.04, 1),
    (28, 41, 0.40, 0.21, 0.12, (1.0, -0.10, 0.40), 0.06, 0),
    # top (kept lower than the sides)
    (22, 64, 0.38, 0.23, 0.12, (1.0, 0.25, 0.35), 0.08, 0),
    (0, 74, 0.40, 0.23, 0.12, (1.0, 0.35, 0.0), 0.08, 1),
    # upper sides, swept back and flaring out like a mane
    (60, 36, 0.38, 0.22, 0.12, (1.0, 0.40, 0.60), 0.15, 1),
    (102, 36, 0.38, 0.23, 0.12, (0.9, 0.55, 0.60), 0.15, 0),
    # over the ears: the widest part, swept back rather than down
    (86, 14, 0.34, 0.23, 0.125, (1.0, 0.30, 0.70), 0.17, 0),
    (124, 8, 0.36, 0.23, 0.125, (0.7, 0.70, 0.60), 0.14, 1),
    # back, long enough to fall over the collar
    (180, 38, 0.44, 0.24, 0.125, (0.6, 1.0, 0.0), 0.08, 1),
    (148, 34, 0.44, 0.23, 0.125, (0.6, 1.0, 0.25), 0.10, 0),
    (180, 0, 0.40, 0.24, 0.125, (0.15, 1.0, 0.0), 0.11, 0),
    (154, -4, 0.40, 0.23, 0.125, (0.15, 1.0, 0.30), 0.13, 1),
    # crown
    (126, 66, 0.40, 0.22, 0.12, (1.0, 0.60, 0.30), 0.09, 0),
]
# A few thin loose strands sticking out of the mass.
HAIR_STRANDS = [  # theta, phi, length, (back, down, out), lift, twist
    (40, 52, 0.22, (0.5, -0.6, 0.5), 0.14, 25.0),
    (-74, 44, 0.22, (0.6, 0.0, 1.0), 0.15, -20.0),
    (100, 20, 0.22, (0.5, 0.3, 1.0), 0.16, 25.0),
    (164, 54, 0.22, (1.0, -0.3, 0.3), 0.14, -25.0),
    (-140, 10, 0.22, (0.6, 0.6, 1.0), 0.13, 15.0),
]


def hair_clump(b, theta, phi, length, width, thick, flow, lift, twist, wave, mat, strand=False):
    d0 = head_dir(theta, phi)
    side = math.copysign(1.0, d0.x) if abs(d0.x) > 1e-3 else 0.0
    want = Vector((side * flow[2], flow[0], -flow[1]))
    f = want - d0 * want.dot(d0)
    if f.length < 1e-4:
        f = Vector((0.0, 1.0, 0.0)) - d0 * d0.y
    f = Quaternion(d0, math.radians(twist)) @ f.normalized()
    lateral = d0.cross(f).normalized()
    angle = length / (shell_point(d0) - HC).length
    ts = (0.0, 0.25, 0.5, 0.75, 1.0) if strand else (0.0, 0.22, 0.45, 0.68, 0.88, 1.0)
    prof = (1.0, 0.9, 0.7, 0.4, 0.0) if strand else (1.0, 1.08, 1.0, 0.84, 0.58, 0.24)
    pts = []
    for t in ts:
        d = d0 * math.cos(angle * t) + f * math.sin(angle * t)
        sink = 0.03 if strand else 0.05
        p = shell_point(d, -sink + (lift + sink) * t ** 1.5)
        pts.append(p + lateral * (wave * math.sin(math.pi * 1.7 * t) * t))
    radii = [(thick * 0.5 * k, width * 0.5 * k) if k else 0.0 for k in prof]
    v, fc = tube(pts, radii, sides=4 if strand else 6, up=d0)
    b.add_bm(bm_new(v, fc), Matrix.Identity(4), mat, 'Head', HAIR_SMOOTH)


def build_hair(b):
    build_hair_cap(b)
    rng = random.Random(2023)
    for theta, phi, length, width, thick, flow, lift, light in HAIR_CLUMPS:
        for sign in ((1.0,) if theta in (0, 180) else (1.0, -1.0)):
            hair_clump(b, sign * theta + rng.uniform(-5.0, 5.0), phi + rng.uniform(-3.0, 3.0),
                       length * rng.uniform(0.88, 1.1), width * rng.uniform(0.85, 1.1), thick * rng.uniform(0.9, 1.1),
                       flow, lift * rng.uniform(0.8, 1.2), rng.uniform(-16.0, 16.0),
                       rng.choice((-1.0, 1.0)) * 0.03, 'HairLight' if light else 'Hair')
    for theta, phi, length, flow, lift, twist in HAIR_STRANDS:
        hair_clump(b, theta, phi, length, 0.075, 0.042, flow, lift, twist, 0.04, 'Hair', strand=True)
    # long thick sideburns down to the jaw line, in front of the ears
    for side, s in SIDES:
        pts = [skull_point(head_dir(s * 75, 10), 0.012), skull_point(head_dir(s * 73, -8), 0.024),
               skull_point(head_dir(s * 69, -24), 0.024), skull_point(head_dir(s * 64, -39), 0.014)]
        n = skull_normal(head_dir(s * 71, -15))
        v, f = box_tube(pts, [0.024, 0.028, 0.026, 0.020], [0.064, 0.064, 0.058, 0.048], n)
        b.add_bm(bm_new(v, f), Matrix.Identity(4), 'Hair', 'Head', 0.8)


def build_head(b):
    bm = bm_sphere(16, 10)
    for v in bm.verts:
        v.co = skull_point(v.co)
    b.add_bm(bm, Matrix.Identity(4), 'Skin', 'Head', SMOOTH)
    # ears (the mane covers their top half)
    for side, s in SIDES:
        c = skull_point(head_dir(s * 93, -9), 0.004)
        m = Matrix.Translation(c) @ m4(rot(yaw=-12.0 * s)) @ Matrix.Diagonal((0.030, 0.050, 0.074, 1.0))
        b.add_bm(bm_sphere(6, 4), m, 'Skin', 'Head', SMOOTH)
    # eyes: whites and pupils looking slightly inward (intense stare)
    for side, s in SIDES:
        f = surface_frame(s * 20.5, 2.0)
        b.add_bm(bm_sphere(8, 5), f @ Matrix.Diagonal((0.042, 0.020, 0.049, 1.0)), 'Eye', 'Head', SMOOTH)
        p = f @ Matrix.Translation((-s * 0.006, -0.016, -0.004)) @ Matrix.Diagonal((0.021, 0.010, 0.024, 1.0))
        b.add_bm(bm_sphere(6, 4), p, 'Dark', 'Head', SMOOTH)
    # thick angry eyebrows: inner ends low
    for side, s in SIDES:
        pts = [skull_point(head_dir(s * 7, 9.0), 0.014), skull_point(head_dir(s * 18, 13.0), 0.017),
               skull_point(head_dir(s * 31, 14.5), 0.012)]
        n = skull_normal(head_dir(s * 18, 13.0))
        v, f = box_tube(pts, [0.017, 0.019, 0.013], [0.024, 0.027, 0.018], n)
        b.add_bm(bm_new(v, f), Matrix.Identity(4), 'Dark', 'Head', None)
    # nose
    f = surface_frame(0.0, -12.0)
    b.add_bm(bm_sphere(8, 6), f @ Matrix.Translation((0.0, -0.018, -0.004)) @ Matrix.Diagonal((0.044, 0.042, 0.056, 1.0)),
             'Skin', 'Head', SMOOTH)
    # open, shouting mouth with upper teeth
    mouth = [(-0.076, 0.030), (-0.025, 0.036), (0.025, 0.036), (0.076, 0.030), (0.068, -0.004),
             (0.046, -0.038), (0.0, -0.054), (-0.046, -0.038), (-0.068, -0.004)]
    face_plate(b, 0.0, -30.0, mouth, 0.004, 0.035, 'Mouth')
    teeth = [(-0.062, 0.028), (0.062, 0.028), (0.057, 0.006), (-0.057, 0.006)]
    face_plate(b, 0.0, -30.0, teeth, 0.008, 0.02, 'Eye')
    tongue = [(-0.040, -0.020), (0.040, -0.020), (0.030, -0.040), (0.0, -0.047), (-0.030, -0.040)]
    face_plate(b, 0.0, -30.0, tongue, 0.007, 0.02, 'Tongue')
    # neck
    b.add_bm(bm_cylinder(8, 0.080, 0.080, 0.30), Matrix.Translation((0.0, 0.012, 1.45)), 'Skin', 'Neck', SMOOTH)


# Torso ----------------------------------------------------------------------

TORSO = [  # z, half-width, half-depth, y-centre
    (0.615, 0.232, 0.168, 0.000),
    (0.700, 0.246, 0.180, 0.000),
    (0.860, 0.256, 0.192, -0.004),
    (1.020, 0.262, 0.193, -0.004),
    (1.160, 0.271, 0.184, 0.000),
    (1.255, 0.266, 0.170, 0.004),
    (1.330, 0.222, 0.150, 0.008),
    (1.372, 0.128, 0.112, 0.010),
]
TORSO_P = 3.0


def torso_params(z):
    z = min(max(z, TORSO[0][0]), TORSO[-1][0])
    for a, b2 in zip(TORSO, TORSO[1:]):
        if a[0] <= z <= b2[0]:
            t = (z - a[0]) / (b2[0] - a[0])
            return tuple(lerp(a[i], b2[i], t) for i in (1, 2, 3))
    return TORSO[-1][1:]


def torso_front_y(z, x=0.0):
    hw, hd, yc = torso_params(z)
    t = min(abs(x) / hw, 0.999)
    return yc - hd * (1.0 - t ** TORSO_P) ** (1.0 / TORSO_P)


def torso_weights(v):
    wh = 1.0 - smoothstep(0.80, 0.94, v.z)
    wc = smoothstep(1.04, 1.16, v.z)
    ws = max(0.0, 1.0 - wh - wc)
    return {k: w for k, w in (('Hips', wh), ('Spine', ws), ('Chest', wc)) if w > 1e-3}


def front_plate(b, rows, offset, thickness, mat, smooth=None):
    verts, idx = [], []
    for row in rows:
        idx.append([])
        for x, z in row:
            idx[-1].append(len(verts))
            verts.append(Vector((x, torso_front_y(z, x) - offset, z)))
    faces = []
    for a, c in zip(idx, idx[1:]):
        if len(c) == 1:
            faces += [[a[k], a[k + 1], c[0]] for k in range(len(a) - 1)]
        else:
            faces += [[a[k], a[k + 1], c[k + 1], c[k]] for k in range(len(a) - 1)]
    bm = bm_new(verts, faces, recalc=False)
    for f in bm.faces:
        f.normal_update()
    if sum(f.normal.y for f in bm.faces) > 0.0:
        bmesh.ops.reverse_faces(bm, faces=bm.faces[:])
    bmesh.ops.solidify(bm, geom=bm.faces[:], thickness=thickness)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    b.add_bm(bm, Matrix.Identity(4), mat, torso_weights, smooth)


V_TOP, V_BOTTOM, V_HALF = 1.352, 0.955, 0.100


def v_half(z):
    return V_HALF * (z - V_BOTTOM) / (V_TOP - V_BOTTOM)


def build_torso(b):
    rings = [superellipse(hw, hd, 16, TORSO_P, 0.0, yc, z) for z, hw, hd, yc in TORSO]
    v, f = loft(rings)
    b.add_bm(bm_new(v, f), Matrix.Identity(4), 'Suit', torso_weights, SMOOTH)
    # white shirt in the jacket's V opening
    zs = [V_TOP, 1.27, 1.19, 1.11, 1.03]
    rows = [[(-v_half(z), z), (0.0, z), (v_half(z), z)] for z in zs] + [[(0.0, V_BOTTOM)]]
    front_plate(b, rows, 0.004, 0.02, 'Shirt', SMOOTH)
    # tie: knot at the collar, blade tucked behind the lapels
    tie = [[(-0.024, 1.318), (0.024, 1.318)], [(-0.031, 1.22), (0.031, 1.22)],
           [(-0.035, 1.12), (0.035, 1.12)], [(-0.030, 1.06), (0.030, 1.06)], [(0.0, 1.02)]]
    front_plate(b, tie, 0.008, 0.008, 'Tie', SMOOTH)
    knot_z = 1.334
    knot = Matrix.Translation((0.0, torso_front_y(knot_z) - 0.012, knot_z)) @ m4(rot(pitch=-28.0))
    b.add_bm(bm_box(0.054, 0.034, 0.044, 0.008), knot, 'Tie', torso_weights, None)
    # lapels: raised jacket strips along the V
    for side, s in SIDES:
        lap = []
        for z in zs + [V_BOTTOM + 0.02]:
            w = 0.016 + 0.026 * (z - V_BOTTOM) / (V_TOP - V_BOTTOM)
            lap.append([(s * (v_half(z) - 0.006), z), (s * (v_half(z) + w), z - 0.004)])
        front_plate(b, lap, 0.011, 0.012, 'Suit', SMOOTH)
    # buttons
    for z in (0.905, 0.80):
        m = Matrix.Translation((0.0, torso_front_y(z) - 0.002, z)) @ m4(rot(pitch=90.0))
        b.add_bm(bm_cylinder(8, 0.016, 0.016, 0.014), m, 'Black', torso_weights, None)
    # shirt collar around the neck and its two points
    rings = [superellipse(0.128, 0.118, 12, 2.4, 0.0, 0.006, 1.322),
             superellipse(0.112, 0.104, 12, 2.4, 0.0, 0.008, 1.432)]
    v, f = loft(rings, False, False)
    bm = bm_new(v, f, recalc=False)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    for face in bm.faces:
        face.normal_update()
    bmesh.ops.solidify(bm, geom=bm.faces[:], thickness=0.016)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    b.add_bm(bm, Matrix.Identity(4), 'Shirt', 'Chest', SMOOTH)
    for side, s in SIDES:
        pts = [(s * 0.014, 1.356), (s * 0.080, 1.376)]
        front_plate(b, [pts, [(s * 0.052, 1.292)]], 0.014, 0.012, 'Shirt', None)
    # jacket collar behind the neck
    arc = []
    for z, hw, hd in ((1.325, 0.150, 0.140), (1.408, 0.136, 0.128)):
        ring = superellipse(hw, hd, 16, 2.6, 0.0, 0.012, z)
        arc.append(ring[3:14])  # back half (k=4..12 is y>0)
    verts = arc[0] + arc[1]
    n = len(arc[0])
    faces = [[k, k + 1, n + k + 1, n + k] for k in range(n - 1)]
    bm = bm_new(verts, faces, recalc=False)
    for face in bm.faces:
        face.normal_update()
    if sum((face.calc_center_median() - Vector((0, 0.012, 1.36))).dot(face.normal) for face in bm.faces) < 0.0:
        bmesh.ops.reverse_faces(bm, faces=bm.faces[:])
    bmesh.ops.solidify(bm, geom=bm.faces[:], thickness=0.022)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    b.add_bm(bm, Matrix.Identity(4), 'Suit', 'Chest', SMOOTH)


# Limbs ----------------------------------------------------------------------

def build_arms(b, rest, grips):
    for side, s in SIDES:
        up_m, lo_m = rest['UpperArm.' + side], rest['LowerArm.' + side]
        sh, el = up_m.translation, lo_m.translation
        y1, z1 = (el - sh).normalized(), up_m.col[2].xyz
        wr = rest['Hand.' + side].translation
        y2, z2 = (wr - el).normalized(), lo_m.col[2].xyz
        v, f = tube([sh - y1 * 0.035, sh + y1 * 0.08, el - y1 * 0.01, el + y1 * 0.035, el + y1 * 0.058],
                    [0.084, 0.086, 0.080, 0.066, 0.032], 8, z1)
        b.add_bm(bm_new(v, f), Matrix.Identity(4), 'Suit', 'UpperArm.' + side, SMOOTH)
        b.add_bm(bm_sphere(8, 6), Matrix.Translation(sh) @ Matrix.Diagonal((0.097, 0.097, 0.097, 1.0)),
                 'Suit', 'UpperArm.' + side, SMOOTH)
        v, f = tube([el - y2 * 0.03, el + y2 * 0.05, wr - y2 * 0.035, wr - y2 * 0.02],
                    [0.073, 0.074, 0.072, 0.073], 8, z2)
        b.add_bm(bm_new(v, f), Matrix.Identity(4), 'Suit', 'LowerArm.' + side, SMOOTH)
        v, f = tube([wr - y2 * 0.05, wr + y2 * 0.008], [0.061, 0.061], 8, z2)
        b.add_bm(bm_new(v, f), Matrix.Identity(4), 'Shirt', 'LowerArm.' + side, SMOOTH)
        # fist wrapped around the handle
        grip, u = grips[side]
        a = C_BASE.to_3x3() @ GRIP_AXIS_LOCAL[side]
        e1 = (a - u * a.dot(u)).normalized()
        e3 = e1.cross(u)
        if e3.z < 0.0:
            e1, e3 = -e1, -e3
        m = Matrix((e1, u, e3)).transposed().to_4x4()
        m.translation = grip + u * 0.004
        b.add_bm(bm_box(0.098, 0.104, 0.086, 0.022), m, 'Skin', 'Hand.' + side, SMOOTH)


def build_legs(b, rest):
    for side, s in SIDES:
        hip = rest['UpperLeg.' + side].translation
        knee = rest['LowerLeg.' + side].translation
        ankle = rest['Foot.' + side].translation
        fwd = Vector((0.0, -1.0, 0.0))
        down = (knee - hip).normalized()
        v, f = tube([hip + Vector((0, 0, 0.06)), hip, knee, knee + down * 0.03, knee + down * 0.05],
                    [0.110, 0.112, 0.102, 0.090, 0.05], 8, fwd)
        b.add_bm(bm_new(v, f), Matrix.Identity(4), 'Suit', 'UpperLeg.' + side, SMOOTH)
        v, f = tube([knee - down * 0.025, knee + down * 0.05, ankle + Vector((0, 0, 0.04)), ankle + Vector((0, 0, 0.012))],
                    [0.096, 0.097, 0.098, 0.102], 8, fwd)
        b.add_bm(bm_new(v, f), Matrix.Identity(4), 'Suit', 'LowerLeg.' + side, SMOOTH)
        bm = bm_box(0.160, 0.330, 0.130, 0.036)
        for vert in bm.verts:
            y = vert.co.y - 0.075
            if vert.co.z > 0.0:
                vert.co.z -= 0.045 * smoothstep(-0.02, -0.20, y) * (vert.co.z / 0.065)
            vert.co.x *= 1.0 - 0.18 * smoothstep(-0.10, -0.235, y)
        m = Matrix.Translation((ankle.x + s * 0.004, -0.08, 0.065))
        b.add_bm(bm, m, 'Black', 'Foot.' + side, SMOOTH)


# Chainsaw (built in its own frame: origin at the rear grip, bar along -Y)

BAR_BACK, BAR_TIP, BAR_ZC, BAR_H, BAR_T = -0.32, -1.16, -0.03, 0.072, 0.015


def bar_outline(back=BAR_BACK, grow=0.0, arc_steps=8):
    h = BAR_H + grow
    front = BAR_TIP + BAR_H
    pts = [Vector((0.0, back, BAR_ZC + h))]
    for k in range(arc_steps + 1):
        a = math.pi / 2.0 + math.pi * k / arc_steps
        pts.append(Vector((0.0, front + math.cos(a) * h, BAR_ZC + math.sin(a) * h)))
    pts.append(Vector((0.0, back, BAR_ZC - h)))
    return pts


def build_chainsaw(b):
    def put(bm, local, mat, smooth=None):
        b.add_bm(bm, C_BASE @ local, mat, 'Chainsaw', smooth)

    def solid(verts, faces, mat, smooth=None):
        put(bm_new(verts, faces), Matrix.Identity(4), mat, smooth)

    # engine housing, top cover, starter cover, front muffler
    put(bm_box(0.180, 0.290, 0.220, 0.032), Matrix.Translation((0.0, -0.215, 0.012)), 'SawBody')
    put(bm_box(0.124, 0.160, 0.028, 0.008), Matrix.Translation((0.0, -0.225, 0.130)), 'SawChain')
    put(bm_cylinder(10, 0.066, 0.062, 0.022), Matrix.Translation((0.096, -0.200, 0.004)) @ m4(rot(roll=90.0)), 'SawBar')
    put(bm_box(0.124, 0.030, 0.086, 0.008), Matrix.Translation((0.0, -0.366, 0.040)), 'SawBar')
    # rear handle loop (right hand) and wrap-around top handle (left hand)
    put(bm_box(0.044, 0.136, 0.044, 0.010), Matrix.Translation((0.0, 0.0, 0.0)), 'Black')
    v, f = box_tube([(0, 0.062, 0.0), (0, 0.062, -0.080), (0, -0.085, -0.080)],
                    [0.02, 0.02, 0.02], [0.018, 0.018, 0.018], Vector((1.0, 0.0, 0.0)))
    put(bm_new(v, f), Matrix.Identity(4), 'Black')
    v, f = box_tube([(0.104, -0.150, 0.0), (0.110, -0.125, 0.198), (-0.090, -0.125, 0.198), (-0.098, -0.150, 0.0)],
                    [0.018] * 4, [0.018] * 4, Vector((0.0, -1.0, 0.0)))
    put(bm_new(v, f), Matrix.Identity(4), 'Black')
    # front hand guard
    put(bm_box(0.160, 0.018, 0.120, 0.006), Matrix.Translation((0.0, -0.245, 0.195)) @ m4(rot(pitch=16.0)), 'Black')
    # guide bar
    outline = bar_outline()
    n = len(outline)
    verts = [p + Vector((BAR_T, 0, 0)) for p in outline] + [p - Vector((BAR_T, 0, 0)) for p in outline]
    faces = [list(range(n)), [n + i for i in reversed(range(n))]]
    faces += [[i, (i + 1) % n, n + (i + 1) % n, n + i] for i in range(n)]
    solid(verts, faces, 'SawBar')
    # chain running round the exposed edge, with raked teeth
    ring = bar_outline(-0.36, 0.008, 10)
    path = []
    for a, c in zip(ring, ring[1:]):
        steps = max(1, int(round((c - a).length / 0.09)))
        path += [a.lerp(c, k / steps) for k in range(steps)]
    path.append(ring[-1])
    v, f = tube(path, [(0.021 * math.sqrt(2.0), 0.007 * math.sqrt(2.0))] * len(path), 4,
                Vector((1.0, 0.0, 0.0)), math.pi / 4.0)
    solid(v, f, 'SawChain')
    lengths = [0.0]
    for a, c in zip(path, path[1:]):
        lengths.append(lengths[-1] + (c - a).length)
    total = lengths[-1]
    count = int(total / 0.056)
    front_y = BAR_TIP + BAR_H
    for k in range(count):
        dist = (k + 0.5) * total / count
        i = max(j for j in range(len(lengths) - 1) if lengths[j] <= dist)
        t = (dist - lengths[i]) / max(1e-6, lengths[i + 1] - lengths[i])
        p = path[i].lerp(path[i + 1], t)
        tang = (path[i + 1] - path[i]).normalized()
        outward = (p - Vector((0.0, min(max(p.y, front_y), BAR_BACK), BAR_ZC))).normalized()
        base = p + outward * 0.005
        tri = [base - tang * 0.019, base + tang * 0.019, base + outward * 0.026 + tang * 0.014]
        verts = [q + Vector((0.024, 0.0, 0.0)) for q in tri] + [q - Vector((0.024, 0.0, 0.0)) for q in tri]
        solid(verts, [[0, 1, 2], [5, 4, 3], [0, 3, 4, 1], [1, 4, 5, 2], [2, 5, 3, 0]], 'SawChain')


# Surfboard (separate object; the game shows it only while surfing)

def board_half_width(y):
    if y < -0.05:
        return 0.255 * math.sqrt(max(0.0, 1.0 - ((y + 0.05) / 0.75) ** 2)) ** 0.85
    return 0.255 - 0.08 * ((y + 0.05) / 0.75) ** 2


BOARD_TOP = 0.078


def build_board():
    b = Builder()
    stations = [-0.80 + 1.50 * k / 11 for k in range(12)]
    stations[0] = -0.80
    rings = []
    for y in stations[1:]:
        hw = board_half_width(y)
        ring = [Vector((hw * 0.90, y, 0.012)), Vector((hw, y, 0.046)), Vector((hw * 0.90, y, BOARD_TOP)),
                Vector((-hw * 0.90, y, BOARD_TOP)), Vector((-hw, y, 0.046)), Vector((-hw * 0.90, y, 0.012))]
        rings.append(ring)
    v, f = loft(rings, cap_start=False, cap_end=True)
    nose = len(v)
    v.append(Vector((0.0, -0.80, 0.045)))
    f += [[k, nose, (k + 1) % 6] for k in range(6)]
    b.add_bm(bm_new(v, f), Matrix.Identity(4), 'Board', 'Board', 0.9)
    # white centre band (flag style) and a small sun
    band = []
    for y in [-0.62 + 1.24 * k / 10 for k in range(11)]:
        hw = board_half_width(y) * 0.9 / 3.0
        band.append([Vector((-hw, y, BOARD_TOP + 0.004)), Vector((hw, y, BOARD_TOP + 0.004))])
    verts = [p for row in band for p in row]
    faces = [[2 * k, 2 * k + 1, 2 * k + 3, 2 * k + 2] for k in range(len(band) - 1)]
    bm = bm_new(verts, faces, recalc=False)
    for face in bm.faces:
        face.normal_update()
    if sum(face.normal.z for face in bm.faces) < 0.0:
        bmesh.ops.reverse_faces(bm, faces=bm.faces[:])
    bmesh.ops.solidify(bm, geom=bm.faces[:], thickness=0.006)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces[:])
    b.add_bm(bm, Matrix.Identity(4), 'Shirt', 'Board', None)
    star = []
    for k in range(16):
        r = 0.068 if k % 2 == 0 else 0.040
        a = TAU * k / 16
        star.append(Vector((math.cos(a) * r, math.sin(a) * r, BOARD_TOP + 0.012)))
    verts = star + [p - Vector((0.0, 0.0, 0.008)) for p in star]
    faces = [list(range(16)), [16 + i for i in reversed(range(16))]]
    faces += [[i, (i + 1) % 16, 16 + (i + 1) % 16, 16 + i] for i in range(16)]
    b.add_bm(bm_new(verts, faces), Matrix.Identity(4), 'Sun', 'Board', None)
    return b


# ---------------------------------------------------------------------------
# Scene objects

def make_materials():
    mats = {}
    for name, rgb, rough, metal in MATERIALS:
        col = tuple((c / 255.0) / 12.92 if c / 255.0 <= 0.04045 else ((c / 255.0 + 0.055) / 1.055) ** 2.4
                    for c in rgb) + (1.0,)
        m = bpy.data.materials.new(name)
        m.diffuse_color = col
        m.roughness = rough
        m.metallic = metal
        bsdf = next(n for n in m.node_tree.nodes if n.type == 'BSDF_PRINCIPLED')
        bsdf.inputs['Base Color'].default_value = col
        bsdf.inputs['Roughness'].default_value = rough
        bsdf.inputs['Metallic'].default_value = metal
        mats[name] = m
    return mats


def make_mesh_object(name, b, mats, groups=True):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata([tuple(v) for v in b.verts], [], b.faces)
    used = sorted(set(b.face_mat))
    for i in used:
        mesh.materials.append(mats[MAT_NAMES[i]])
    remap = {i: k for k, i in enumerate(used)}
    mesh.polygons.foreach_set('material_index', [remap[i] for i in b.face_mat])
    bm = bmesh.new()
    bm.from_mesh(mesh)
    bm.faces.ensure_lookup_table()
    for face in bm.faces:
        face.smooth = b.face_smooth[face.index] is not None
    for edge in bm.edges:
        faces = edge.link_faces
        if len(faces) != 2:
            edge.smooth = False
            continue
        a1, a2 = b.face_smooth[faces[0].index], b.face_smooth[faces[1].index]
        edge.smooth = a1 is not None and a2 is not None and edge.calc_face_angle(math.pi) <= min(a1, a2)
    bmesh.ops.triangulate(bm, faces=bm.faces[:], quad_method='BEAUTY', ngon_method='BEAUTY')
    bm.to_mesh(mesh)
    bm.free()
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    if groups:
        vgroups = {}
        for i, weights in enumerate(b.weights):
            for bone, w in weights.items():
                if bone not in vgroups:
                    vgroups[bone] = obj.vertex_groups.new(name=bone)
                vgroups[bone].add([i], w, 'REPLACE')
    return obj


def make_armature(bones):
    data = bpy.data.armatures.new('Armature')
    arm = bpy.data.objects.new('Armature', data)
    bpy.context.scene.collection.objects.link(arm)
    bpy.context.view_layer.objects.active = arm
    arm.select_set(True)
    bpy.ops.object.mode_set(mode='EDIT')
    for name in BONE_ORDER:
        head, tail, zhint = bones[name]
        eb = data.edit_bones.new(name)
        eb.head, eb.tail = head, tail
        eb.align_roll(zhint)
        eb.use_connect = False
        eb.use_deform = True
        if PARENT[name]:
            eb.parent = data.edit_bones[PARENT[name]]
    bpy.ops.object.mode_set(mode='OBJECT')
    data.display_type = 'STICK'
    return arm


# ---------------------------------------------------------------------------
# Animation: each clip is a periodic function of the loop phase s in [0, 1)

def rumble(s, amp, ks, seed):
    rng = random.Random(seed)
    ph = [[rng.uniform(0.0, TAU) for _ in ks] for _ in range(6)]

    def n(i):
        return sum(math.sin(TAU * k * s + ph[i][j]) for j, k in enumerate(ks)) / len(ks)
    return Matrix.Translation(Vector((n(3), n(4), n(5))) * (0.004 * amp)) @ m4(
        rot(pitch=1.4 * amp * n(0), roll=0.9 * amp * n(1), yaw=0.9 * amp * n(2)))


def gait(phase, stance, y_front, y_back, lift, pitch_off, pitch_land, kick=0.0):
    p = phase % 1.0
    if p < stance:
        u = p / stance
        y = lerp(y_front, y_back, u)
        pitch = pitch_land * (1.0 - smoothstep(0.0, 0.18, u)) + pitch_off * 0.6 * smoothstep(0.72, 1.0, u)
        return y, 0.0, pitch
    u = (p - stance) / (1.0 - stance)
    e = 0.5 - 0.5 * math.cos(math.pi * u)
    y = lerp(y_back, y_front, e) + kick * math.sin(math.pi * u) * (1.0 - u) * 2.0
    z = lift * math.sin(math.pi * u) ** 0.85
    pitch = lerp(pitch_off * 0.6, pitch_land, smoothstep(0.05, 0.95, u)) + pitch_off * 0.4 * math.sin(math.pi * min(1.0, u * 2.0))
    return y, z, pitch


def pose_defaults():
    return {'hips_loc': Vector(), 'hips_rot': Quaternion(), 'spine': Quaternion(), 'chest': Quaternion(),
            'neck': Quaternion(), 'head': Quaternion(), 'saw': None, 'jitter': Matrix.Identity(4), 'feet': {}}


def clip_idle(s):
    w = TAU * s
    p = pose_defaults()
    p['hips_loc'] = Vector((0.004 * math.sin(w), 0.0, -0.024 - 0.006 * math.cos(w)))
    p['hips_rot'] = rot(roll=0.8 * math.sin(w))
    p['spine'] = rot(pitch=-1.0 * math.sin(w), roll=-0.6 * math.sin(w))
    p['chest'] = rot(pitch=-1.6 * math.sin(w))
    p['neck'] = rot(yaw=3.0 * math.sin(w))
    p['head'] = rot(pitch=1.2 * math.sin(2 * w + 0.4), yaw=2.0 * math.sin(w + 0.6))
    p['saw'] = ('chest', Matrix.Translation((0.0, 0.0, 0.004 * math.sin(6 * w))) @ m4(rot(pitch=1.0 * math.sin(6 * w + 1.0))))
    p['jitter'] = rumble(s, 0.7, (15, 19, 23), 11)
    p['feet'] = {'L': dict(x=0.132, y=0.0, lift=0.0, pitch=0.0, yaw=7.0),
                 'R': dict(x=-0.132, y=0.0, lift=0.0, pitch=0.0, yaw=-7.0)}
    return p


def clip_walk(s):
    w = TAU * s
    p = pose_defaults()
    p['hips_loc'] = Vector((0.016 * math.sin(w), 0.0, -0.048 - 0.016 * math.cos(2 * w)))
    p['hips_rot'] = rot(pitch=3.0, roll=-2.5 * math.sin(w), yaw=-6.0 * math.cos(w))
    p['spine'] = rot(pitch=2.0, yaw=3.0 * math.cos(w))
    p['chest'] = rot(pitch=1.0, roll=1.5 * math.sin(w), yaw=3.0 * math.cos(w))
    p['neck'] = rot(pitch=-2.0)
    p['head'] = rot(pitch=-2.0 + 2.0 * math.cos(2 * w + 0.5), roll=1.0 * math.sin(w))
    p['saw'] = ('chest', Matrix.Translation((0.0, 0.0, 0.012 * math.cos(2 * w + 0.8))) @ m4(rot(pitch=2.5 * math.sin(2 * w + 0.4))))
    p['jitter'] = rumble(s, 0.8, (7, 9, 11), 12)
    for side, sx, off in (('L', 1.0, 0.0), ('R', -1.0, 0.5)):
        y, z, pitch = gait(s + off, 0.6, -0.17, 0.17, 0.09, 22.0, -14.0)
        p['feet'][side] = dict(x=sx * 0.125, y=y, lift=z, pitch=pitch, yaw=sx * 4.0)
    return p


def clip_run(s):
    w = TAU * s
    p = pose_defaults()
    p['hips_loc'] = Vector((0.012 * math.sin(w), 0.0, -0.085 - 0.03 * math.cos(2 * (w - TAU * 0.19))))
    p['hips_rot'] = rot(pitch=15.0, roll=-3.0 * math.sin(w), yaw=-8.0 * math.cos(w))
    p['spine'] = rot(pitch=5.0, yaw=4.0 * math.cos(w))
    p['chest'] = rot(pitch=3.0, yaw=4.0 * math.cos(w))
    p['neck'] = rot(pitch=-9.0)
    p['head'] = rot(pitch=-12.0 + 2.0 * math.cos(2 * w))

    def saw(M):
        base = (M['Chest'] @ REST_INV['Chest'] @ C_BASE).translation
        thrust = Vector((-0.02, -0.10 - 0.025 * math.sin(2 * w), 0.05 + 0.015 * math.sin(2 * w + 1.0)))
        return Matrix.Translation(base + thrust) @ m4(rot(pitch=-10.0 + 3.0 * math.sin(2 * w), yaw=-20.0 - 2.0 * math.cos(w)))
    p['saw'] = ('func', saw)
    p['jitter'] = rumble(s, 1.0, (5, 6, 7), 13)
    for side, sx, off in (('L', 1.0, 0.0), ('R', -1.0, 0.5)):
        y, z, pitch = gait(s + off, 0.38, -0.27, 0.22, 0.20, 35.0, -10.0, kick=0.10)
        p['feet'][side] = dict(x=sx * 0.12, y=y, lift=z, pitch=pitch, yaw=sx * 3.0)
    return p


def clip_jump(s):
    w = TAU * s
    p = pose_defaults()
    p['hips_loc'] = Vector((0.0, 0.02, 0.03 + 0.015 * math.sin(w)))
    p['hips_rot'] = rot(pitch=8.0 + 3.0 * math.sin(w))
    p['spine'] = rot(pitch=-6.0)
    p['chest'] = rot(pitch=-6.0 - 2.0 * math.sin(w))
    p['neck'] = rot(pitch=-3.0)
    p['head'] = rot(pitch=-5.0 + 2.0 * math.sin(w + 0.5))
    lift = Vector((0.0, 0.0, 0.02 * math.sin(w)))
    p['saw'] = ('world', Matrix.Translation(Vector((-0.08, -0.37, 1.10)) + lift)
                @ m4(rot(pitch=-36.0 + 4.0 * math.sin(w), roll=-6.0, yaw=-10.0)))
    p['jitter'] = rumble(s, 1.2, (6, 8, 9), 14)
    p['feet'] = {'L': dict(x=0.13, y=0.03, lift=0.24 + 0.03 * math.sin(w), pitch=35.0, yaw=4.0),
                 'R': dict(x=-0.13, y=0.09, lift=0.19 + 0.03 * math.sin(w + 1.2), pitch=40.0, yaw=-4.0)}
    return p


def clip_surf(s):
    w = TAU * s
    p = pose_defaults()
    p['hips_loc'] = Vector((0.0, 0.0, BOARD_TOP - 0.085 + 0.012 * math.sin(2 * w)))
    p['hips_rot'] = rot(pitch=6.0, roll=3.5 * math.sin(w), yaw=-72.0)
    p['spine'] = rot(yaw=22.0, roll=-1.5 * math.sin(w))
    p['chest'] = rot(pitch=-2.0, yaw=20.0)
    p['neck'] = rot(yaw=15.0)
    p['head'] = rot(yaw=12.0, roll=-2.0 * math.sin(w))
    p['saw'] = ('world', Matrix.Translation((-0.19, -0.29, 1.12 + 0.012 * math.sin(2 * w)))
                @ m4(rot(pitch=-34.0, roll=-8.0 + 5.0 * math.sin(w + 0.6), yaw=-22.0 + 4.0 * math.sin(w))))
    p['jitter'] = rumble(s, 1.0, (7, 9, 11), 15)
    p['feet'] = {'L': dict(x=0.015, y=-0.27, lift=0.0, pitch=0.0, yaw=-62.0, ground=BOARD_TOP),
                 'R': dict(x=-0.015, y=0.27, lift=0.0, pitch=0.0, yaw=-82.0, ground=BOARD_TOP)}
    return p


CLIPS = [('OpenBonk idle', 2.0, clip_idle), ('OpenBonk walk', 1.0, clip_walk),
         ('OpenBonk run', 0.6, clip_run), ('OpenBonk jump', 0.8, clip_jump),
         ('OpenBonk surf', 1.0, clip_surf)]

REST, REST_INV, REL = {}, {}, {}
HEEL, BALL = Vector((0.0, 0.085, -ANKLE_Z)), Vector((0.0, -0.238, -ANKLE_Z))  # shoe heel and toe tip


def foot_matrix(side, spec):
    q = rot(pitch=spec['pitch'], yaw=spec['yaw'])
    pivot = BALL if spec['pitch'] >= 0.0 else HEEL
    base = Vector((spec['x'], spec['y'], spec.get('ground', 0.0) + spec['lift'] + ANKLE_Z))
    ankle = base + rot(yaw=spec['yaw']).to_matrix() @ pivot - q.to_matrix() @ pivot
    return Matrix.Translation(ankle) @ m4(q) @ REST['Foot.' + side].to_3x3().to_4x4(), q


def conj(q, name):
    r = REST[name].to_3x3()
    return (r.inverted() @ q.to_matrix() @ r).to_4x4()


def solve_pose(p, stats):
    M = {}
    hips = REST['Hips']
    M['Hips'] = Matrix.Translation(hips.translation + p['hips_loc']) @ m4(p['hips_rot']) @ hips.to_3x3().to_4x4()
    for name, key in (('Spine', 'spine'), ('Chest', 'chest'), ('Neck', 'neck'), ('Head', 'head')):
        M[name] = M[PARENT[name]] @ REL[name] @ conj(p[key], name)
    kind, value = p['saw']
    if kind == 'chest':
        C = M['Chest'] @ REST_INV['Chest'] @ C_BASE @ value
    elif kind == 'func':
        C = value(M)
    else:
        C = value
    chest_rot = M['Chest'].to_3x3() @ REST['Chest'].to_3x3().inverted()
    for side, sx in SIDES:
        hand = C @ C_BASE.inverted() @ REST['Hand.' + side]
        shoulder = (M['Chest'] @ REL['UpperArm.' + side]).translation
        elbow, wrist, bend, reach, miss = ik(shoulder, hand.translation, ARM_L1, ARM_L2, chest_rot @ ARM_POLE[side])
        stats['arm_reach'] = max(stats.get('arm_reach', 0.0), reach)
        stats['arm_miss'] = max(stats.get('arm_miss', 0.0), miss)
        M['UpperArm.' + side] = frame(shoulder, elbow - shoulder, bend)
        M['LowerArm.' + side] = frame(elbow, wrist - elbow, bend)
        hand.translation = wrist
        M['Hand.' + side] = hand
    M['Chainsaw'] = C @ C_BASE.inverted() @ REST['Chainsaw'] @ p['jitter']
    for side, sx in SIDES:
        foot, q = foot_matrix(side, p['feet'][side])
        hip = (M['Hips'] @ REL['UpperLeg.' + side]).translation
        pole = q.to_matrix() @ Vector((sx * 0.12, -1.0, 0.0))
        knee, ankle, bend, reach, miss = ik(hip, foot.translation, LEG_L1, LEG_L2, pole)
        stats['leg_reach'] = max(stats.get('leg_reach', 0.0), reach)
        stats['leg_miss'] = max(stats.get('leg_miss', 0.0), miss)
        M['UpperLeg.' + side] = frame(hip, knee - hip, bend)
        M['LowerLeg.' + side] = frame(knee, ankle - knee, bend)
        foot.translation = ankle
        M['Foot.' + side] = foot
    basis = {}
    for name in BONE_ORDER:
        parent = PARENT[name]
        if parent is None:
            basis[name] = REST_INV[name] @ M[name]
        else:
            basis[name] = REL[name].inverted() @ M[parent].inverted() @ M[name]
    return basis


def bake_actions(arm):
    arm.animation_data_create()
    for pb in arm.pose.bones:
        pb.rotation_mode = 'QUATERNION'
    report = []
    for name, seconds, fn in CLIPS:
        frames = int(round(seconds * FPS))
        action = bpy.data.actions.new(name)
        action.use_fake_user = True
        arm.animation_data.action = action
        stats, prev = {}, {}
        for f in range(frames + 1):
            basis = solve_pose(fn((f / frames) % 1.0), stats)
            for bone in BONE_ORDER:
                loc, q, scale = basis[bone].decompose()
                if bone in prev and prev[bone].dot(q) < 0.0:
                    q.negate()
                prev[bone] = q
                pb = arm.pose.bones[bone]
                pb.location = loc
                pb.rotation_quaternion = q
                pb.keyframe_insert('location', frame=f + 1, group=bone)
                pb.keyframe_insert('rotation_quaternion', frame=f + 1, group=bone)
                stats['scale_err'] = max(stats.get('scale_err', 0.0), max(abs(c - 1.0) for c in scale))
        report.append({'name': name, 'frames': frames, 'seconds': frames / FPS,
                       **{k: round(v, 4) for k, v in stats.items()}})
    return report


def scale_everything(arm, meshes, factor):
    """Uniformly scale meshes, rest bones and every location key (exact,
    since a uniform scale commutes with the bone rotations)."""
    for obj in meshes:
        obj.data.transform(Matrix.Scale(factor, 4))
    bpy.context.view_layer.objects.active = arm
    bpy.ops.object.mode_set(mode='EDIT')
    for eb in arm.data.edit_bones:
        eb.head, eb.tail = eb.head * factor, eb.tail * factor
    bpy.ops.object.mode_set(mode='OBJECT')
    for action in bpy.data.actions:
        for layer in action.layers:
            for strip in layer.strips:
                for bag in strip.channelbags:
                    for fc in bag.fcurves:
                        if fc.data_path.endswith('.location'):
                            for kp in fc.keyframe_points:
                                kp.co.y *= factor
                                kp.handle_left.y *= factor
                                kp.handle_right.y *= factor


# ---------------------------------------------------------------------------

def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    if len(argv) != 1:
        raise SystemExit('usage: blender -b --python build_model.py -- OUTPUT_DIR')
    out = os.path.abspath(argv[0])
    os.makedirs(out, exist_ok=True)

    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.render.fps = FPS
    scene.frame_start, scene.frame_end = 1, 61
    mats = make_materials()

    bones, grips = rest_skeleton()
    arm = make_armature(bones)
    for name in BONE_ORDER:
        REST[name] = arm.data.bones[name].matrix_local.copy()
        REST_INV[name] = REST[name].inverted()
    for name in BONE_ORDER:
        if PARENT[name]:
            REL[name] = REST_INV[PARENT[name]] @ REST[name]

    b = Builder()
    build_head(b)
    build_hair(b)
    build_torso(b)
    build_arms(b, REST, grips)
    build_legs(b, REST)
    build_chainsaw(b)
    body = make_mesh_object('PresidentBody', b, mats)
    body.parent = arm
    mod = body.modifiers.new('Armature', 'ARMATURE')
    mod.object = arm

    board = make_mesh_object('OpenBonkSurfboard', build_board(), mats, groups=False)
    board.data.name = 'OpenBonkSurfboardMesh'

    clips = bake_actions(arm)
    scale_everything(arm, (body, board), FINAL_SCALE)
    arm.animation_data.action = bpy.data.actions['OpenBonk idle']
    scene.frame_set(1)

    tri_body = sum(len(p.vertices) - 2 for p in body.data.polygons)
    tri_board = sum(len(p.vertices) - 2 for p in board.data.polygons)
    zs = [v.co.z for v in body.data.vertices]
    xs = [v.co.x for v in body.data.vertices]
    ys = [v.co.y for v in body.data.vertices]
    report = {'triangles_body': tri_body, 'triangles_board': tri_board, 'triangles_total': tri_body + tri_board,
              'rest_bounds': [[round(min(xs), 3), round(min(ys), 3), round(min(zs), 3)],
                              [round(max(xs), 3), round(max(ys), 3), round(max(zs), 3)]],
              'height': round(max(zs) - min(zs), 3),
              'chin_to_top_fraction': round((max(zs) - (HC.z - SKULL[2]) * FINAL_SCALE) / (max(zs) - min(zs)), 3),
              'head_bone': [round(c, 3) for c in arm.data.bones['Head'].head_local],
              'bones': BONE_ORDER, 'clips': clips,
              'materials': [m.name for m in body.data.materials]}
    print('PRESIDENT_REPORT ' + json.dumps(report))

    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(out, 'president.blend'))
    for o in bpy.context.selected_objects:
        o.select_set(False)
    for o in scene.objects:
        if o.type in {'MESH', 'ARMATURE', 'EMPTY'}:
            o.select_set(True)
    bpy.ops.export_scene.fbx(filepath=os.path.join(out, 'president.fbx'), use_selection=True,
                             object_types={'ARMATURE', 'EMPTY', 'MESH'}, bake_anim=True,
                             bake_anim_use_all_actions=True, bake_anim_use_nla_strips=False,
                             add_leaf_bones=False, path_mode='AUTO')


main()
