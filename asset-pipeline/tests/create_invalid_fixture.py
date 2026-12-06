"""Create original fixtures that exceed the bone or texture budget."""
import sys
import bpy

output, kind = sys.argv[sys.argv.index("--") + 1:]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.mesh.primitive_cube_add()
mesh = bpy.context.object
if kind == "bones":
    bpy.ops.object.armature_add()
    rig = bpy.context.object
    bpy.ops.object.mode_set(mode="EDIT")
    for index in range(70):
        bone = rig.data.edit_bones.new("Bone_%02d" % index)
        bone.head = (0, 0, index * .02)
        bone.tail = (0, 0, index * .02 + .01)
    bpy.ops.object.mode_set(mode="OBJECT")
    modifier = mesh.modifiers.new("Skin", "ARMATURE")
    modifier.object = rig
    mesh.parent = rig
    group = mesh.vertex_groups.new(name=rig.data.bones[0].name)
    group.add(list(range(len(mesh.data.vertices))), 1, "REPLACE")
elif kind == "texture":
    image = bpy.data.images.new("oversized", width=2048, height=16)
    material = bpy.data.materials.new("oversized_material")
    material.use_nodes = True
    image_node = material.node_tree.nodes.new("ShaderNodeTexImage")
    image_node.image = image
    shader = material.node_tree.nodes.get("Principled BSDF")
    material.node_tree.links.new(image_node.outputs["Color"], shader.inputs["Base Color"])
    mesh.data.materials.append(material)
else:
    raise ValueError(kind)
bpy.ops.export_scene.gltf(filepath=output, export_format="GLB")
