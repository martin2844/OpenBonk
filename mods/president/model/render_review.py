"""Render review images of the President model with Cycles.

  blender --factory-startup -b --python-exit-code 1 \
      --python mods/president/model/render_review.py -- MODEL.blend OUTPUT_DIR

Renders turnaround views of the idle pose, a face close-up, a behind-and-above
game-camera view and frames from every clip into OUTPUT_DIR as PNGs.
make_review_sheet.py lays them out into one contact sheet.
"""
import math
import os
import sys

import bpy
from mathutils import Vector

SIZE = 400


def look(cam, location, target):
    cam.location = location
    cam.rotation_euler = (Vector(target) - Vector(location)).to_track_quat('-Z', 'Y').to_euler()


def setup(scene):
    scene.render.engine = 'CYCLES'
    scene.cycles.samples = 32
    scene.cycles.use_denoising = True
    scene.render.resolution_x = scene.render.resolution_y = SIZE
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = 'PNG'
    scene.view_settings.view_transform = 'Standard'
    world = bpy.data.worlds.new('Review sky')
    scene.world = world
    bg = world.node_tree.nodes['Background']
    bg.inputs['Color'].default_value = (0.36, 0.42, 0.50, 1.0)
    bg.inputs['Strength'].default_value = 0.9
    key = bpy.data.objects.new('Key', bpy.data.lights.new('Key', 'SUN'))
    key.data.energy, key.data.angle = 3.2, math.radians(4.0)
    key.rotation_euler = (math.radians(48.0), 0.0, math.radians(-35.0))
    rim = bpy.data.objects.new('Rim', bpy.data.lights.new('Rim', 'SUN'))
    rim.data.energy = 1.2
    rim.rotation_euler = (math.radians(-60.0), 0.0, math.radians(30.0))
    mesh = bpy.data.meshes.new('Ground')
    mesh.from_pydata([(-8, -8, 0), (8, -8, 0), (8, 8, 0), (-8, 8, 0)], [], [(0, 1, 2, 3)])
    ground = bpy.data.objects.new('Ground', mesh)
    mat = bpy.data.materials.new('Ground')
    mat.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = (0.30, 0.36, 0.26, 1.0)
    mat.node_tree.nodes['Principled BSDF'].inputs['Roughness'].default_value = 1.0
    mesh.materials.append(mat)
    for obj in (key, rim, ground):
        scene.collection.objects.link(obj)
    cam = bpy.data.objects.new('Camera', bpy.data.cameras.new('Camera'))
    scene.collection.objects.link(cam)
    scene.camera = cam
    return cam


def render(scene, path):
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)


def main():
    argv = sys.argv[sys.argv.index('--') + 1:]
    blend, out = os.path.abspath(argv[0]), os.path.abspath(argv[1])
    os.makedirs(out, exist_ok=True)
    bpy.ops.wm.open_mainfile(filepath=blend)
    scene = bpy.context.scene
    cam = setup(scene)
    arm = bpy.data.objects['Armature']
    board = bpy.data.objects['OpenBonkSurfboard']

    def pose(action, frame):
        arm.animation_data.action = bpy.data.actions[action]
        scene.frame_set(frame)
        board.hide_render = action != 'OpenBonk surf'

    def ortho(scale):
        cam.data.type = 'ORTHO'
        cam.data.ortho_scale = scale

    def persp(lens):
        cam.data.type = 'PERSP'
        cam.data.lens = lens

    pose('OpenBonk idle', 1)
    centre = Vector((0.0, -0.35, 1.2))
    for name, azimuth in (('front', 0.0), ('three-quarter', 40.0), ('side', 90.0), ('back', 180.0)):
        a = math.radians(azimuth)
        ortho(3.0)
        look(cam, centre + Vector((math.sin(a) * 8.0, -math.cos(a) * 8.0, 0.6)), centre)
        render(scene, os.path.join(out, f'view-{name}.png'))
    # The game orbits the camera around the head; straight behind and from an angle.
    persp(35.0)
    look(cam, (0.0, 5.0, 3.5), (0.0, -0.4, 1.1))
    render(scene, os.path.join(out, 'view-game.png'))
    look(cam, (-2.6, 4.4, 3.4), (0.0, -0.4, 1.1))
    render(scene, os.path.join(out, 'view-game-angle.png'))
    ortho(1.25)
    look(cam, (2.2, -7.6, 2.3), (0.0, 0.0, 1.86))
    render(scene, os.path.join(out, 'view-face.png'))

    frames = {'OpenBonk idle': (1, 16, 31), 'OpenBonk walk': (1, 8, 16, 23), 'OpenBonk run': (1, 5, 10, 14),
              'OpenBonk jump': (1, 13), 'OpenBonk surf': (1, 16)}
    for action, picks in frames.items():
        short = action.split()[-1]
        for frame in picks:
            pose(action, frame)
            ortho(3.2)
            look(cam, (5.2, -6.2, 1.9), (0.0, -0.35, 1.15))
            render(scene, os.path.join(out, f'clip-{short}-{frame:02d}-front.png'))
        pose(action, picks[len(picks) // 2])
        persp(35.0)
        look(cam, (0.0, 5.0, 3.5), (0.0, -0.4, 1.1))
        render(scene, os.path.join(out, f'clip-{short}-{picks[len(picks) // 2]:02d}-game.png'))


main()
