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
    parser.add_argument("--max-bones", type=int, default=70)
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    args = parser.parse_args(argv)
    limit = 25000 if args.tier == 1 else 12000
    args.max_tris = limit if args.max_tris is None else args.max_tris
    if not math.isfinite(args.target_height) or args.target_height <= 0:
        parser.error("--target-height must be a positive finite number")
    if not 1 <= args.max_tris <= limit or not 1 <= args.max_bones <= 70:
        parser.error("triangle/bone limits must not exceed the tier or 70-bone budget")
    paths = [Path(args.input).resolve(), Path(args.output).resolve(), Path(args.report).resolve()]
    if len(set(paths)) != 3:
        parser.error("input, output and report must be distinct paths")
    if paths[1].suffix.lower() != ".glb":
        parser.error("output must be a .glb file")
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
    return [obj for obj in bpy.context.scene.objects if obj.type == "MESH" and obj not in helpers]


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
    report = {"schemaVersion": 1, "input": str(Path(args.input).resolve()),
              "output": str(Path(args.output).resolve()), "tier": args.tier,
              "targetHeight": args.target_height, "limits": {"triangles": args.max_tris, "bones": args.max_bones, "textureSize": 1024},
              "passed": False, "errors": []}
    temporary = None
    try:
        bpy.ops.wm.read_factory_settings(use_empty=True)
        load_model(str(Path(args.input).resolve()))
        bpy.context.view_layer.update()
        meshes = model_meshes()
        bones = sum(len(o.data.bones) for o in bpy.context.scene.objects if o.type == "ARMATURE")
        before, _, _ = inspect_geometry(meshes)
        source_animations = len(bpy.data.actions)
        report.update({"trisBefore": before, "bones": bones, "sourceAnimations": source_animations})
        if bones > args.max_bones:
            raise ValueError("Bone budget exceeded: %d > %d" % (bones, args.max_bones))
        images = [image for image in bpy.data.images if image.source in {"FILE", "GENERATED"}]
        missing = [image.name for image in images if not image.size[0] or not image.size[1]]
        if missing:
            raise ValueError("Missing or unreadable textures: " + ", ".join(missing))
        textures = [{"name": image.name, "width": image.size[0], "height": image.size[1]} for image in images]
        report["textures"] = textures
        if any(t["width"] > 1024 or t["height"] > 1024 for t in textures):
            raise ValueError("Texture exceeds 1024 × 1024")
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
