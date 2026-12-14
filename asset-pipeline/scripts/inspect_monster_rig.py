"""Print armature bones, weighted groups and animated channels for a GLB/FBX."""

import sys
from pathlib import Path

import bpy


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    if len(argv) != 1:
        raise SystemExit("usage: blender --background --python inspect_monster_rig.py -- model.glb")
    path = Path(argv[0]).resolve()
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=str(path))
    bpy.context.view_layer.update()
    weighted = {}
    for obj in bpy.context.scene.objects:
        if obj.type != "MESH":
            continue
        for vertex in obj.data.vertices:
            for group in vertex.groups:
                name = obj.vertex_groups[group.group].name
                if group.weight > 1e-5:
                    weighted[name] = weighted.get(name, 0) + 1
    animated = set()
    for action in bpy.data.actions:
        curves = []
        if action.is_action_legacy:
            curves = list(action.fcurves)
        else:
            for layer in action.layers:
                for strip in layer.strips:
                    for channelbag in strip.channelbags:
                        curves.extend(channelbag.fcurves)
        for curve in curves:
            if 'pose.bones["' in curve.data_path:
                name = curve.data_path.split('pose.bones["', 1)[1].split('"]', 1)[0]
                animated.add(name)
    for armature in (obj for obj in bpy.context.scene.objects if obj.type == "ARMATURE"):
        print(f"ARMATURE {armature.name} bones={len(armature.data.bones)}")
        for bone in armature.data.bones:
            print(f"BONE {bone.name} parent={bone.parent.name if bone.parent else '-'} "
                  f"weighted={weighted.get(bone.name, 0)} animated={bone.name in animated}")
    print(f"WEIGHTED_GROUPS {len(weighted)} ANIMATED_BONES {len(animated)}")


if __name__ == "__main__":
    main()
