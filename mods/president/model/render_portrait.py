"""Render the head-and-shoulders source image for the President portrait.

  blender --factory-startup -b --python-exit-code 1 \
      --python mods/president/model/render_portrait.py -- MODEL.blend OUTPUT.png

A three-quarter front, orthographic Cycles render of the idle pose on a
transparent background. make_portrait.py turns it into the pixel-art portrait.
"""
import math
import os
import sys

import bpy
from mathutils import Vector


def main():
    argv = sys.argv[sys.argv.index('--') + 1:]
    blend, out = os.path.abspath(argv[0]), os.path.abspath(argv[1])
    bpy.ops.wm.open_mainfile(filepath=blend)
    scene = bpy.context.scene
    arm = bpy.data.objects['Armature']
    arm.animation_data.action = bpy.data.actions['OpenBonk idle']
    scene.frame_set(1)
    bpy.data.objects['OpenBonkSurfboard'].hide_render = True

    world = bpy.data.worlds.new('Portrait sky')
    scene.world = world
    bg = world.node_tree.nodes['Background']
    bg.inputs['Color'].default_value = (0.42, 0.46, 0.52, 1.0)
    bg.inputs['Strength'].default_value = 1.0
    key = bpy.data.objects.new('Key', bpy.data.lights.new('Key', 'SUN'))
    key.data.energy, key.data.angle = 3.0, math.radians(6.0)
    key.rotation_euler = (math.radians(50.0), 0.0, math.radians(-20.0))
    rim = bpy.data.objects.new('Rim', bpy.data.lights.new('Rim', 'SUN'))
    rim.data.energy = 1.4
    rim.rotation_euler = (math.radians(-55.0), 0.0, math.radians(40.0))
    cam = bpy.data.objects.new('Camera', bpy.data.cameras.new('Camera'))
    for obj in (key, rim, cam):
        scene.collection.objects.link(obj)
    scene.camera = cam
    cam.data.type = 'ORTHO'
    # Framing for the 2.4-unit model (build_model.FINAL_SCALE 1.025 applied);
    # make_portrait.py's pixel fixes assume exactly this view.
    cam.data.ortho_scale = 1.16 * 1.025
    # Three-quarter front from the character's left, slightly above.
    centre = Vector((0.03, 0.0, 1.79)) * 1.025
    azimuth = math.radians(26.0)
    cam.location = centre + Vector((math.sin(azimuth), -math.cos(azimuth), 0.16)) * 10.0
    cam.rotation_euler = (centre - cam.location).to_track_quat('-Z', 'Y').to_euler()

    scene.render.engine = 'CYCLES'
    scene.cycles.samples = 64
    scene.cycles.use_denoising = True
    scene.render.resolution_x = scene.render.resolution_y = 256
    scene.render.resolution_percentage = 100
    scene.render.film_transparent = True
    scene.view_settings.view_transform = 'Standard'
    scene.render.image_settings.file_format = 'PNG'
    scene.render.image_settings.color_mode = 'RGBA'
    scene.render.filepath = out
    bpy.ops.render.render(write_still=True)


main()
