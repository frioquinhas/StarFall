import bpy, sys, math
from mathutils import Vector
blend, out, view = sys.argv[1], sys.argv[2], sys.argv[3]
bpy.ops.wm.open_mainfile(filepath=blend)
sc = bpy.context.scene
ob = [o for o in sc.objects if o.type == 'MESH'][0]
cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam")); sc.collection.objects.link(cam); sc.camera = cam
cam.data.lens = 40
# Blender coords: bow at +Y, stern at -Y, up Z
pos = {"q": Vector((13, 9, 6)), "stern": Vector((7, -14, 4)), "side": Vector((18, 0, 1.5)), "deck": Vector((4, 6, 7))}[view]
target = Vector((0, 0, 0.5))
cam.location = pos
cam.rotation_euler = (target - pos).to_track_quat('-Z', 'Y').to_euler()
sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", 'SUN')); sc.collection.objects.link(sun)
sun.data.energy = 4; sun.data.color = (1, .85, .65); sun.rotation_euler = (math.radians(50), 0, math.radians(140))
fill = bpy.data.objects.new("fill", bpy.data.lights.new("fill", 'SUN')); sc.collection.objects.link(fill)
fill.data.energy = 1.2; fill.data.color = (.6, .4, 1); fill.rotation_euler = (math.radians(-60), 0, math.radians(-40))
w = bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True
w.node_tree.nodes["Background"].inputs[0].default_value = (.12, .07, .18, 1)
sc.render.engine = 'CYCLES'; sc.cycles.samples = 24; sc.cycles.device = 'CPU'
sc.render.resolution_x, sc.render.resolution_y = 1000, 600
sc.render.filepath = out
bpy.ops.render.render(write_still=True)
