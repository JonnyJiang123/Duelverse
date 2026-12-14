"""Normalize and validate a local CC0/original monster asset using Blender.

Example:
  blender --background --python-exit-code 2 --python process_monster.py -- \
    --input model.fbx --output model.glb --tier 2 --report validation_report.json
"""
import argparse
import json
import math
import os
import sys
import tempfile
from pathlib import Path

import bpy
from mathutils import Matrix, Vector

SOCKETS = {
    "Socket_Root": (0.0, 0.0, 0.0),
    "Socket_Chest": (0.0, 0.0, 0.55),
    "Socket_Mouth": (0.0, -0.35, 0.80),
    "Socket_Weapon": (0.5, -0.3, 0.50),
    "Socket_Hit": (0.0, 0.0, 0.50),
}


def arguments():
    parser = argparse.ArgumentParser(description="Normalize a monster model and verify the M1 budget")
    parser.add_argument("--input", required=True)
    parser.add_argument("--output", required=True)
    parser.add_argument("--report", required=True)
    parser.add_argument("--target-height", type=float, default=2.6)
    parser.add_argument("--tier", type=int, choices=(1, 2), default=1)
    parser.add_argument("--max-tris", type=int)
    parser.add_argument("--max-bones", type=int)
    parser.add_argument("--mobile", action="store_true", help="Apply Android LOD/triangle/bone/texture budgets")
    parser.add_argument("--lod-output", help="Optional Tier 1 mobile LOD1 output (.glb)")
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    args = parser.parse_args(argv)
    limit = (12000 if args.tier == 1 else 6000) if args.mobile else (25000 if args.tier == 1 else 12000)
    args.max_tris = limit if args.max_tris is None else args.max_tris
    bone_limit = 48 if args.mobile else 70
    args.max_bones = bone_limit if args.max_bones is None else args.max_bones
    if not math.isfinite(args.target_height) or args.target_height <= 0:
        parser.error("--target-height must be a positive finite number")
    if not 1 <= args.max_tris <= limit or not 1 <= args.max_bones <= bone_limit:
        parser.error("triangle/bone limits must not exceed the tier or mobile bone budget")
    paths = [Path(args.input).resolve(), Path(args.output).resolve(), Path(args.report).resolve()]
    if len(set(paths)) != 3:
        parser.error("input, output and report must be distinct paths")
    if paths[1].suffix.lower() != ".glb":
        parser.error("output must be a .glb file")
    if args.tier == 1 and args.mobile:
        args.lod_output = Path(args.lod_output).resolve() if args.lod_output else paths[1].with_name(
            paths[1].stem + "_lod1.glb")
        if args.lod_output == paths[0] or args.lod_output == paths[1]:
            parser.error("LOD output must be distinct from input and output")
    return args


def load_model(path):
    suffix = Path(path).suffix.lower()
    if suffix in (".glb", ".gltf"):
        bpy.ops.import_scene.gltf(filepath=path)
    elif suffix == ".fbx":
        bpy.ops.import_scene.fbx(filepath=path)
    elif suffix == ".obj":
        bpy.ops.wm.obj_import(filepath=path)
    else:
        raise ValueError("Supported input formats: GLB, glTF, FBX, OBJ")


def inspect_geometry(meshes):
    depsgraph = bpy.context.evaluated_depsgraph_get()
    minimum = Vector((float("inf"),) * 3)
    maximum = Vector((float("-inf"),) * 3)
    triangles = 0
    vertices = 0
    for obj in meshes:
        evaluated = obj.evaluated_get(depsgraph)
        mesh = evaluated.to_mesh()
        try:
            mesh.calc_loop_triangles()
            triangles += len(mesh.loop_triangles)
            # Decimate can leave loose vertices that glTF drops. Only exported
            # triangle vertices define the visible model's bounds.
            used_vertices = {index for triangle in mesh.loop_triangles for index in triangle.vertices}
            for index in used_vertices:
                point = evaluated.matrix_world @ mesh.vertices[index].co
                if not all(math.isfinite(v) for v in point):
                    raise ValueError("Model contains non-finite vertex coordinates")
                for axis in range(3):
                    minimum[axis] = min(minimum[axis], point[axis])
                    maximum[axis] = max(maximum[axis], point[axis])
                vertices += 1
        finally:
            evaluated.to_mesh_clear()
    if vertices == 0 or maximum.z - minimum.z < 1e-7:
        raise ValueError("Model has no usable mesh height")
    return triangles, minimum, maximum


def model_meshes():
    # Blender's glTF importer creates a separate mesh as a bone display shape.
    # It is editor-only and is explicitly excluded from glTF export.
    helpers = {bone.custom_shape for obj in bpy.context.scene.objects if obj.type == "ARMATURE"
               for bone in obj.pose.bones if bone.custom_shape is not None}
    return [obj for obj in bpy.context.scene.objects
            if obj.type == "MESH" and obj not in helpers and
            (len(obj.vertex_groups) > 0 or any(modifier.type == "ARMATURE" for modifier in obj.modifiers))]


def cleanup_scene(meshes):
    keep = set(meshes)
    keep.update(obj for obj in bpy.context.scene.objects if obj.type in {"ARMATURE", "EMPTY"})
    for obj in list(bpy.data.objects):
        if obj in keep or obj.type not in {"MESH", "CAMERA", "LIGHT"}:
            continue
        bpy.data.objects.remove(obj, do_unlink=True)
    bpy.context.view_layer.update()


def action_curve_collections(action):
    if action.is_action_legacy:
        yield action.fcurves
        return
    for layer in action.layers:
        for strip in layer.strips:
            for channelbag in strip.channelbags:
                yield channelbag.fcurves


def weighted_bones(meshes):
    weighted = set()
    for obj in meshes:
        for vertex in obj.data.vertices:
            for group in vertex.groups:
                if group.weight > 1e-5:
                    weighted.add(obj.vertex_groups[group.group].name)
    return weighted


def prune_unweighted_leaves(meshes, armatures):
    weighted = weighted_bones(meshes)
    removed = []
    for armature in armatures:
        while True:
            leaves = [bone.name for bone in armature.data.bones
                      if not bone.children and bone.name not in weighted]
            if not leaves:
                break
            bpy.ops.object.select_all(action="DESELECT")
            armature.select_set(True)
            bpy.context.view_layer.objects.active = armature
            bpy.ops.object.mode_set(mode="EDIT")
            for name in leaves:
                bone = armature.data.edit_bones.get(name)
                if bone is not None:
                    armature.data.edit_bones.remove(bone)
            bpy.ops.object.mode_set(mode="OBJECT")
            removed.extend(leaves)
    if removed:
        patterns = ['pose.bones["' + name + '"]' for name in removed]
        for action in bpy.data.actions:
            for curves in action_curve_collections(action):
                for curve in list(curves):
                    if any(pattern in curve.data_path for pattern in patterns):
                        curves.remove(curve)
    return removed


def reduce_meshes(meshes, max_tris, current):
    if current <= max_tris:
        return
    # Apply Decimate before an armature modifier to retain vertex weights and rigging.
    ratio = min(1.0, max(0.0001, max_tris * 0.94 / current))
    for obj in meshes:
        if obj.data.shape_keys:
            raise ValueError("Cannot safely decimate a mesh with shape keys: " + obj.name)
        modifier = obj.modifiers.new("DuelverseDecimate", "DECIMATE")
        modifier.ratio = ratio
        while obj.modifiers.find(modifier.name) > 0:
            bpy.context.view_layer.objects.active = obj
            bpy.ops.object.modifier_move_up(modifier=modifier.name)
        bpy.ops.object.select_all(action="DESELECT")
        obj.select_set(True)
        bpy.context.view_layer.objects.active = obj
        bpy.ops.object.modifier_apply(modifier=modifier.name)
    bpy.context.view_layer.update()


def normalize(meshes, target):
    _, minimum, maximum = inspect_geometry(meshes)
    factor = target / (maximum.z - minimum.z)
    offset = Vector(((minimum.x + maximum.x) / 2, (minimum.y + maximum.y) / 2, minimum.z))
    existing = bpy.data.objects.get("Duelverse_Normalization")
    if existing is not None:
        name = "Duelverse_Normalization_Source"
        index = 1
        while name in bpy.data.objects:
            index += 1
            name = "Duelverse_Normalization_Source." + str(index)
        existing.name = name
    root = bpy.data.objects.new("Duelverse_Normalization", None)
    bpy.context.scene.collection.objects.link(root)
    # Parent existing roots without baking geometry, skinning or animation channels.
    helpers = {bone.custom_shape for obj in bpy.context.scene.objects if obj.type == "ARMATURE"
               for bone in obj.pose.bones if bone.custom_shape is not None}
    roots = [obj for obj in bpy.context.scene.objects if obj.parent is None and obj != root and obj not in helpers]
    for obj in roots:
        world = obj.matrix_world.copy()
        obj.parent = root
        obj.matrix_world = world
    root.matrix_world = Matrix.Scale(factor, 4) @ Matrix.Translation(-offset)
    bpy.context.view_layer.update()
    return factor


def sockets(target):
    created = []
    for name, (x, y, z) in SOCKETS.items():
        if name in bpy.data.objects:
            continue
        obj = bpy.data.objects.new(name, None)
        obj.empty_display_type = "PLAIN_AXES"
        obj.location = (x * target / 2.6, y * target / 2.6, z * target)
        bpy.context.scene.collection.objects.link(obj)
        created.append(name)
    return created


def write_json(path, value):
    destination = Path(path)
    destination.parent.mkdir(parents=True, exist_ok=True)
    with destination.open("w", encoding="utf-8", newline="\n") as stream:
        json.dump(value, stream, ensure_ascii=False, indent=2)
        stream.write("\n")


def main():
    args = arguments()
    texture_limit = 512 if args.mobile and args.tier == 2 else 1024
    report = {"schemaVersion": 1, "input": str(Path(args.input).resolve()),
              "output": str(Path(args.output).resolve()), "tier": args.tier,
              "mobile": args.mobile, "targetHeight": args.target_height,
              "limits": {"triangles": args.max_tris, "bones": args.max_bones, "textureSize": texture_limit},
              "passed": False, "errors": []}
    temporary = None
    try:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        load_model(str(Path(args.input).resolve()))
        bpy.context.view_layer.update()
        meshes = model_meshes()
        cleanup_scene(meshes)
        armatures = [o for o in bpy.context.scene.objects if o.type == "ARMATURE"]
        bones = sum(len(o.data.bones) for o in armatures)
        pruned_bones = []
        if args.mobile and bones > args.max_bones:
            pruned_bones = prune_unweighted_leaves(meshes, armatures)
            bones = sum(len(o.data.bones) for o in armatures)
        before, _, _ = inspect_geometry(meshes)
        source_animations = len(bpy.data.actions)
        report.update({"trisBefore": before, "bones": bones, "sourceAnimations": source_animations,
                       "prunedBones": pruned_bones})
        if bones > args.max_bones:
            raise ValueError("Bone budget exceeded: %d > %d" % (bones, args.max_bones))
        images = [image for image in bpy.data.images if image.source in {"FILE", "GENERATED"}]
        missing = [image.name for image in images if not image.size[0] or not image.size[1]]
        if missing:
            raise ValueError("Missing or unreadable textures: " + ", ".join(missing))
        textures = [{"name": image.name, "width": image.size[0], "height": image.size[1]} for image in images]
        report["textures"] = textures
        if any(t["width"] > texture_limit or t["height"] > texture_limit for t in textures):
            raise ValueError("Texture exceeds %d × %d" % (texture_limit, texture_limit))
        reduce_meshes(meshes, args.max_tris, before)
        report["scaleFactor"] = normalize(meshes, args.target_height)
        triangles, minimum, maximum = inspect_geometry(meshes)
        report.update({"trisAfter": triangles, "height": maximum.z - minimum.z,
                       "minZ": minimum.z, "centerXY": [(minimum.x + maximum.x) / 2, (minimum.y + maximum.y) / 2],
                       "autoCreatedSockets": sockets(args.target_height), "sockets": list(SOCKETS)})
        if triangles > args.max_tris:
            raise ValueError("Decimation did not meet the triangle budget: %d > %d" % (triangles, args.max_tris))
        if abs(report["height"] - args.target_height) > .002 or abs(report["minZ"]) > .002:
            raise ValueError("Normalized geometry failed height/origin validation")
        destination = Path(args.output)
        destination.parent.mkdir(parents=True, exist_ok=True)
        fd, temporary = tempfile.mkstemp(prefix=".duelverse-", suffix=".glb", dir=str(destination.parent))
        os.close(fd)
        bpy.ops.export_scene.gltf(filepath=temporary, export_format="GLB", export_apply=False, export_all_influences=True)
        # Re-import the actual deliverable: a successful export alone does not prove
        # that its transforms, rig and socket nodes survived serialization.
        bpy.ops.wm.read_factory_settings(use_empty=True)
        bpy.ops.import_scene.gltf(filepath=temporary)
        bpy.context.view_layer.update()
        exported_meshes = model_meshes()
        exported_tris, exported_min, exported_max = inspect_geometry(exported_meshes)
        exported_bones = sum(len(o.data.bones) for o in bpy.context.scene.objects if o.type == "ARMATURE")
        exported_animations = len(bpy.data.actions)
        missing_sockets = [name for name in SOCKETS if name not in bpy.context.scene.objects]
        report["exportVerification"] = {"triangles": exported_tris, "bones": exported_bones,
                                        "height": exported_max.z - exported_min.z, "minZ": exported_min.z,
                                        "animations": exported_animations, "missingSockets": missing_sockets}
        if (exported_tris > args.max_tris or exported_bones != bones or missing_sockets or
                exported_animations < source_animations or
                abs((exported_max.z - exported_min.z) - args.target_height) > .002 or abs(exported_min.z) > .002):
            raise ValueError("Exported GLB failed geometry, rig or socket verification")
        os.replace(temporary, destination)
        temporary = None
        if args.tier == 1 and args.mobile:
            lod_limit = 6000
            lod_before, _, _ = inspect_geometry(exported_meshes)
            reduce_meshes(exported_meshes, lod_limit, lod_before)
            bpy.context.view_layer.update()
            lod_tris, lod_min, lod_max = inspect_geometry(exported_meshes)
            Path(args.lod_output).parent.mkdir(parents=True, exist_ok=True)
            fd, temporary = tempfile.mkstemp(prefix=".duelverse-lod-", suffix=".glb",
                                            dir=str(Path(args.lod_output).parent))
            os.close(fd)
            bpy.ops.export_scene.gltf(filepath=temporary, export_format="GLB", export_apply=False,
                                      export_all_influences=True)
            bpy.ops.wm.read_factory_settings(use_empty=True)
            bpy.ops.import_scene.gltf(filepath=temporary)
            bpy.context.view_layer.update()
            lod_meshes = model_meshes()
            lod_exported_tris, lod_exported_min, lod_exported_max = inspect_geometry(lod_meshes)
            lod_bones = sum(len(o.data.bones) for o in bpy.context.scene.objects if o.type == "ARMATURE")
            lod_missing_sockets = [name for name in SOCKETS if name not in bpy.context.scene.objects]
            report["lod"] = {"output": str(Path(args.lod_output).resolve()), "triangles": lod_exported_tris,
                             "bones": lod_bones, "missingSockets": lod_missing_sockets,
                             "height": lod_exported_max.z - lod_exported_min.z}
            if (lod_exported_tris > lod_limit or lod_bones > 48 or lod_missing_sockets or
                    abs((lod_exported_max.z - lod_exported_min.z) - args.target_height) > .05):
                raise ValueError("Exported LOD1 failed triangle/bone/socket verification")
            os.replace(temporary, args.lod_output)
            temporary = None
        report["passed"] = True
    except Exception as exc:
        report["errors"].append(str(exc))
    finally:
        if temporary and os.path.exists(temporary):
            os.unlink(temporary)
        write_json(args.report, report)
        print(json.dumps(report, ensure_ascii=False))
    if not report["passed"]:
        raise RuntimeError("Monster validation failed: " + "; ".join(report["errors"]))


if __name__ == "__main__":
    main()
