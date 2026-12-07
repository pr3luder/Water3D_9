"""Generate a simple skinned alien and an in-place walking animation with Blender."""
import math
import os
import bpy
from mathutils import Vector

bpy.ops.object.select_all(action='SELECT')
bpy.ops.object.delete(use_global=False)


def material(name, color, roughness=0.6):
    mat = bpy.data.materials.new(name)
    mat.diffuse_color = (1, 1, 1, 1)
    mat.use_nodes = True
    shader = mat.node_tree.nodes.get('Principled BSDF')
    shader.inputs['Roughness'].default_value = roughness
    image = bpy.data.images.new(name, width=4, height=4, alpha=True)
    image.pixels[:] = list((*color, 1.0)) * 16
    image.filepath_raw = os.path.join(os.path.dirname(os.path.abspath(__file__)), name + '.png')
    image.file_format = 'PNG'
    image.save()
    texture = mat.node_tree.nodes.new('ShaderNodeTexImage')
    texture.image = image
    mat.node_tree.links.new(texture.outputs['Color'], shader.inputs['Base Color'])
    return mat


skin = material('AlienSkin', (0.25, 0.62, 0.28))
dark_skin = material('AlienDarkSkin', (0.12, 0.32, 0.16))
eyes = material('AlienEyes', (0.012, 0.018, 0.03), 0.22)
clothing = material('AlienSuit', (0.11, 0.18, 0.23))
accent = material('AlienAccent', (0.35, 0.62, 0.58))

bpy.ops.object.armature_add(enter_editmode=True, location=(0, 0, 0))
armature = bpy.context.object
armature.name = 'AlienRig'
edit_bones = armature.data.edit_bones
root = edit_bones[0]
root.name = 'Root'
root.head = (0, 0, 0.95)
root.tail = (0, 0, 1.25)


def bone(name, head, tail):
    result = edit_bones.new(name)
    result.head = head
    result.tail = tail
    result.parent = root
    return result


bone('Head', (0, 0, 1.36), (0, 0, 1.72))
bone('LeftArm', (-0.25, 0, 1.28), (-0.34, 0, 0.86))
bone('RightArm', (0.25, 0, 1.28), (0.34, 0, 0.86))
bone('LeftLeg', (-0.13, 0, 0.84), (-0.13, 0, 0.25))
bone('RightLeg', (0.13, 0, 0.84), (0.13, 0, 0.25))
bpy.ops.object.mode_set(mode='OBJECT')

parts = []


def ellipsoid(name, center, size, mat, bone_name, rotation=(0, 0, 0)):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=16, ring_count=8, location=center)
    obj = bpy.context.object
    obj.name = name
    obj.rotation_euler = rotation
    obj.scale = size
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    obj.data.materials.append(mat)
    for polygon in obj.data.polygons:
        polygon.use_smooth = True
    group = obj.vertex_groups.new(name=bone_name)
    group.add(list(range(len(obj.data.vertices))), 1.0, 'REPLACE')
    parts.append(obj)
    return obj


ellipsoid('Torso', (0, 0, 1.11), (0.28, 0.16, 0.34), clothing, 'Root')
ellipsoid('Collar', (0, 0, 1.34), (0.15, 0.12, 0.08), accent, 'Root')
ellipsoid('Pelvis', (0, 0, 0.83), (0.23, 0.14, 0.13), clothing, 'Root')
ellipsoid('Head', (0, 0, 1.64), (0.27, 0.19, 0.32), skin, 'Head')
ellipsoid('LeftEye', (-0.125, -0.164, 1.69), (0.09, 0.045, 0.13), eyes, 'Head', (0, -0.3, -0.18))
ellipsoid('RightEye', (0.125, -0.164, 1.69), (0.09, 0.045, 0.13), eyes, 'Head', (0, 0.3, 0.18))
ellipsoid('Mouth', (0, -0.18, 1.51), (0.075, 0.014, 0.012), dark_skin, 'Head')
for side, sign in [('Left', -1), ('Right', 1)]:
    ellipsoid(side + 'Arm', (sign * 0.32, 0, 1.05), (0.075, 0.08, 0.25), skin, side + 'Arm', (0, sign * 0.18, 0))
    ellipsoid(side + 'Hand', (sign * 0.36, -0.015, 0.80), (0.085, 0.07, 0.09), skin, side + 'Arm')
    ellipsoid(side + 'Leg', (sign * 0.13, 0, 0.54), (0.09, 0.10, 0.31), clothing, side + 'Leg')
    ellipsoid(side + 'Foot', (sign * 0.13, -0.06, 0.20), (0.10, 0.16, 0.08), dark_skin, side + 'Leg')

bpy.ops.object.select_all(action='DESELECT')
for obj in parts:
    obj.select_set(True)
bpy.context.view_layer.objects.active = parts[0]
bpy.ops.object.join()
mesh = bpy.context.object
mesh.name = 'Alien'
modifier = mesh.modifiers.new('Skin', 'ARMATURE')
modifier.object = armature
mesh.parent = armature

scene = bpy.context.scene
scene.name = 'Take 001'
scene.frame_start = 1
scene.frame_end = 25
scene.render.fps = 24
armature.animation_data_create()
action = bpy.data.actions.new('Take 001')
armature.animation_data.action = action
for frame, phase in [(1, 0), (7, math.pi / 2), (13, math.pi), (19, 3 * math.pi / 2), (25, 2 * math.pi)]:
    for name, direction in [('LeftLeg', 1), ('RightLeg', -1), ('LeftArm', -1), ('RightArm', 1)]:
        pose = armature.pose.bones[name]
        pose.rotation_mode = 'XYZ'
        pose.rotation_euler = (direction * 0.38 * math.sin(phase), 0, 0)
        pose.keyframe_insert(data_path='rotation_euler', frame=frame, group=name)
    head = armature.pose.bones['Head']
    head.rotation_mode = 'XYZ'
    head.rotation_euler = (0, 0.035 * math.sin(phase), 0)
    head.keyframe_insert(data_path='rotation_euler', frame=frame, group='Head')
    body = armature.pose.bones['Root']
    body.location = (0, 0.025 * (1 - math.cos(2 * phase)), 0)
    body.keyframe_insert(data_path='location', frame=frame, group='Root')

scene.frame_set(1)
bpy.ops.object.select_all(action='DESELECT')
armature.select_set(True)
mesh.select_set(True)
bpy.context.view_layer.objects.active = armature
output = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'Alien.fbx')
bpy.ops.export_scene.fbx(filepath=output, use_selection=True, object_types={'ARMATURE', 'MESH'},
                         add_leaf_bones=False, bake_anim=True, bake_anim_use_all_bones=True,
                         bake_anim_use_nla_strips=False, bake_anim_use_all_actions=False,
                         path_mode='RELATIVE', global_scale=0.42, axis_forward='-Z', axis_up='Y')
print('Created ' + output)
