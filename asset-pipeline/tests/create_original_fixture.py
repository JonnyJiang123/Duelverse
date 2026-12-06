"""Generate an original, deliberately oversized dense test mesh; no third-party asset."""
import sys
import bpy

output = sys.argv[sys.argv.index("--") + 1]
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.mesh.primitive_uv_sphere_add(segments=192, ring_count=96, location=(7.0, -4.0, 12.0))
obj = bpy.context.object
obj.name = "OriginalDenseFixture"
obj.scale = (3.5, 1.8, 5.0)
bpy.ops.export_scene.gltf(filepath=output, export_format="GLB")
