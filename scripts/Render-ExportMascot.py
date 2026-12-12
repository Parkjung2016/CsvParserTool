"""Run in Blender 4.2: blender -b -t 4 -P scripts/Render-ExportMascot.py -- walk <output-directory>."""

import math
import sys
from pathlib import Path

import bpy
from mathutils import Vector


ACTION, OUTPUT, *OPTIONS = sys.argv[sys.argv.index("--") + 1:]
POSTER = "--poster" in OPTIONS
WEB_WAVE = "--web-wave" in OPTIONS
FRAMES = 144
TAU = math.tau


def ease(value):
    value = min(1.0, max(0.0, value))
    return value * value * (3 - 2 * value)


def move(t, start, end):
    return ease((t - start) / (end - start))


def ball(name, center, size, color, parent=None):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=24, ring_count=16)
    obj = bpy.context.object
    obj.name, obj.parent, obj.location, obj.scale = name, parent, center, size
    obj.color = (*color, 1)
    for polygon in obj.data.polygons:
        polygon.use_smooth = True
    return obj


def block(name, center, size, color, bevel=0.08, parent=None):
    bpy.ops.mesh.primitive_cube_add(size=2)
    obj = bpy.context.object
    obj.name, obj.parent, obj.location, obj.scale = name, parent, center, size
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    modifier = obj.modifiers.new("Rounded shell", "BEVEL")
    modifier.width, modifier.segments = bevel, 4
    obj.color = (*color, 1)
    return obj


def pivot(name, parent=None, location=(0, 0, 0)):
    obj = bpy.data.objects.new(name, None)
    bpy.context.collection.objects.link(obj)
    obj.parent, obj.location = parent, location
    return obj


def joint_between(start, end, upper, lower, bend):
    """Solve a two-segment limb in the bend direction."""
    direction = end - start
    distance = min(direction.length, upper + lower - 0.001)
    axis = direction.normalized()
    forward = (bend - axis * axis.dot(bend)).normalized()
    along = (upper * upper - lower * lower + distance * distance) / (2 * distance)
    return start + axis * along + forward * math.sqrt(max(0, upper * upper - along * along))


def segment(obj, start, end):
    delta = end - start
    obj.location = (start + end) / 2
    obj.rotation_mode = "QUATERNION"
    obj.rotation_quaternion = delta.to_track_quat("Z", "Y")
    obj.scale.z = delta.length * 0.58


def limb(name, parent, radius, shell, joint):
    return (
        ball(name + " upper", (0, 0, 0), (radius, radius, 1), shell, parent),
        ball(name + " lower", (0, 0, 0), (radius * .88, radius * .88, 1), shell, parent),
        ball(name + " joint", (0, 0, 0), (radius * .73,) * 3, joint, parent),
    )


def pose_limb(parts, start, end, upper, lower, bend):
    middle = joint_between(start, end, upper, lower, bend)
    segment(parts[0], start, middle)
    segment(parts[1], middle, end)
    parts[2].location = middle


bpy.ops.object.select_all(action="SELECT")
bpy.ops.object.delete(use_global=False)

cream = (.88, .86, .72)
teal = (.14, .62, .55)
midnight = (.035, .16, .19)
eye = (.47, 1, .90)
accent = {"walk": (.31, .78, .57), "carry": (.39, .67, .99), "dance": (.99, .58, .35)}[ACTION]

root = pivot("Character root")
chest = pivot("Chest", root)
neck = pivot("Head", chest, (0, 0, .66))
ball("Torso", (0, 0, 0), (.47, .34, .52), cream, chest)
block("Spreadsheet panel", (0, -.286, -.06), (.245, .078, .176), midnight, .06, chest)
for row in range(3):
    for col in range(4):
        block("Spreadsheet cell", ((col - 1.5) * .088, -.365, .035 - row * .075),
              (.036, .015, .027), accent if (row + col) % 3 == 0 else teal, .012, chest)

ball("Helmet", (0, 0, .24), (.56, .42, .47), cream, neck)
ball("Visor", (0, -.339, .235), (.429, .16, .306), midnight, neck)
eyes = [ball("Eye", (side * .146, -.483, .256), (.055, .025, .102), eye, neck) for side in (-1, 1)]
for side in (-1, 1):
    ball("Ear", (side * .52, 0, .20), (.105, .16, .17), teal, neck)
ball("Antenna stem", (0, 0, .712), (.034, .034, .14), midnight, neck)
ball("Antenna lamp", (0, 0, .86), (.076,) * 3, accent, neck)

arms = [limb("Arm", chest, .122, cream, midnight) for _ in range(2)]
legs = [limb("Leg", root, .136, cream, midnight) for _ in range(2)]
hands = [block("Mitten", (0, 0, 0), (.112, .105, .132), teal, .074, chest) for _ in range(2)]
boots = [block("Boot", (0, 0, 0), (.152, .248, .115), cream, .091, root) for _ in range(2)]

if not (POSTER or WEB_WAVE):
    block("Platform", (0, 0, -.145), (3.7, 2.75, .14), (.10, .20, .25), .12)
    for index in range(-6, 7):
        block("Floor grid", (index * .48, 0, -.002), (.006, 2.65, .004), (.18, .32, .34), .002)
    for index in range(-5, 6):
        block("Floor grid", (0, index * .46, -.002), (3.6, .006, .004), (.18, .32, .34), .002)
    for side in (-1, 1):
        for index in range(4):
            block("Backdrop block", (side * (1.72 + index * .36), 2.05, .13 + index * .09),
                  (.15, .31, .13 + index * .09), teal if index == 2 else midnight, .06)

crate = None
if ACTION == "carry":
    crate = pivot("Carry crate")
    block("Crate", (0, 0, 0), (.34, .25, .25), accent, .067, crate)
    block("Crate strap", (0, -.255, 0), (.074, .017, .204), midnight, .01, crate)
    for side in (-1, 1):
        block("Crate side rail", (side * .24, -.255, 0), (.035, .017, .165), cream, .01, crate)

scene = bpy.context.scene
bpy.ops.object.camera_add()
camera = bpy.context.object
scene.camera = camera
camera.data.type = "ORTHO"
camera.data.ortho_scale = 7.15 if ACTION == "dance" else 6.65
scene.render.engine = "BLENDER_WORKBENCH"
shading = scene.display.shading
shading.light = "STUDIO"
shading.studio_light = "paint.sl"
shading.color_type = "OBJECT"
shading.background_type = "WORLD"
scene.world.color = (.065, .085, .115)
shading.show_shadows = True
shading.show_cavity = True
shading.cavity_type = "BOTH"
shading.cavity_ridge_factor = .95
shading.cavity_valley_factor = 1.25
shading.show_specular_highlight = True
scene.display.render_aa = "8"
scene.view_settings.view_transform = "Standard"
scene.render.resolution_x, scene.render.resolution_y = 576, 324
scene.render.resolution_percentage = 100
scene.render.image_settings.file_format = "PNG"
scene.render.fps = 24
scene.frame_start, scene.frame_end = 1, FRAMES


def apply_frame(_, __=None):
    t = (scene.frame_current - 1) / 24
    wave = 0
    reach = 0
    jump = 0
    twist = 0
    if WEB_WAVE:
        x = 0
        stride = 0
        yaw = .18 - .24 * move(t, .15, 1.25) + .22 * move(t, 2.15, 3.0)
        wave = move(t, .05, .72) - move(t, 2.25, 3.05)
    elif ACTION == "walk":
        advance = move(t, .12, 2.35) - move(t, 4.05, 5.88)
        x = -1.18 + 2.15 * advance
        stride = (move(t, .08, .43) - move(t, 2.02, 2.4)) + (move(t, 4.02, 4.43) - move(t, 5.55, 5.92))
        yaw = .60 * (move(t, .06, .4) - move(t, 2, 2.42)) - .60 * (move(t, 4, 4.4) - move(t, 5.52, 5.92))
        wave = move(t, 2.18, 2.76) - move(t, 3.58, 4.07)
    elif ACTION == "carry":
        x = -.92 + 1.84 * move(t, 2.12, 3.88) - 1.84 * move(t, 4.72, 5.98)
        stride = (move(t, 2.08, 2.48) - move(t, 3.58, 3.94)) + (move(t, 4.7, 5.05) - move(t, 5.67, 5.99))
        yaw = .38 * (move(t, 2.09, 2.53) - move(t, 3.54, 3.95)) - .45 * (move(t, 4.63, 4.95) - move(t, 5.64, 5.97))
        reach = move(t, .48, 1.19) - move(t, 4.37, 4.73)
    else:
        x = .36 * math.sin(TAU*t/3)
        stride = .38
        yaw = .46 * math.sin(TAU*t/3)
        twist = math.sin(TAU*t/1.5)
        cycle = t % 1.5
        if .48 < cycle < 1.1:
            p = (cycle-.48)/.62
            jump = .53*4*p*(1-p)
        wave = .48 + .36 * math.sin(TAU*t/1.5)

    phase = TAU*t*1.75
    base = 1.37 + .035*math.cos(phase*2)*stride
    crouch = .30*(move(t,.52,1.13)-move(t,1.23,1.96) + move(t,3.86,4.25)-move(t,4.42,4.77)) if crate else 0
    if ACTION == "dance":
        cycle = t % 1.5
        crouch = .18*(move(cycle,.23,.45)-move(cycle,.45,.51) + move(cycle,1.03,1.14)-move(cycle,1.14,1.39))

    root.location = (x, .05, jump)
    root.rotation_euler.z = yaw
    chest.location.z = base-crouch
    chest.rotation_euler = (.16*crouch + .045*stride, .08*twist, .13*twist - .06*math.sin(phase)*stride)
    neck.rotation_euler = (-.08 + .16*crouch, .08*math.sin(TAU*t/3), -.19*yaw)
    if WEB_WAVE:
        neck.rotation_euler = (
            -.08 + .13 * math.sin(t * TAU / 1.85),
            .08 * math.sin(t * TAU / 2.5),
            -.41 * move(t, .12, .96) + .68 * move(t, 1.10, 2.72),
        )
    blink = 1 - .92*math.exp(-((t-2.02)/.065)**2) - .92*math.exp(-((t-4.7)/.065)**2)
    for pupil in eyes:
        pupil.scale.z = .102*blink

    if crate:
        carried = move(t, 1.1, 1.65) - move(t, 4.12, 4.46)
        crate.location = (
            -.92 if t < 1.1 else .92 if t > 4.46 else x,
            -.56,
            .26+(chest.location.z-.43)*carried,
        )
        crate.rotation_euler.z = yaw * carried
        bpy.context.view_layer.update()
        to_chest = chest.matrix_world.inverted()
        grip_positions = [
            to_chest @ crate.matrix_world @ Vector((side*.35, 0, .07))
            for side in (-1, 1)
        ]

    for i, side in enumerate((-1, 1)):
        swing = math.sin(phase+i*math.pi)
        foot = Vector((side*(.225+.045*stride), .26*swing*stride,
                       .155+.16*max(0,math.cos(phase+i*math.pi))*stride+.08*jump))
        hip = Vector((side*.22, 0, chest.location.z-.32))
        pose_limb(legs[i], hip, foot, .48, .46, Vector((0,-1,0)))
        boots[i].location = foot + Vector((0,-.077,-.028))
        boots[i].rotation_euler.x = .21*swing*stride

        rest = Vector((side*(.62+.13*twist*side), -.05-.21*swing*stride, -.49))
        if ACTION == "dance" or (ACTION == "walk" and side == -1):
            raised = Vector((side*(.84+.13*math.sin(t*TAU*3)), -.10, .46+.13*twist*side))
            if WEB_WAVE:
                sway = math.sin(t * TAU * 1.75)
                raised = Vector((side * (.83 + .18 * sway), -.23, .66 + .09 * sway))
            rest = rest.lerp(raised, wave)
        if crate:
            rest = rest.lerp(grip_positions[i],reach)
        pose_limb(arms[i], Vector((side*.40, 0, .22)), rest, .44, .39, Vector((side,-.2,.06)))
        hands[i].location = rest
        hands[i].rotation_euler.y = side*.14 + (side*.32*math.sin(t*TAU*3)*wave if wave else 0)

    angle = .22 + .13*math.cos(TAU*t/6)
    if WEB_WAVE:
        camera.location = (1.05, -8.4, 3.1)
        camera.rotation_euler = (Vector((0, 0, 1.48))-camera.location).to_track_quat("-Z", "Y").to_euler()
        return
    camera.location = (5*math.sin(angle), -8.4, 4.18)
    focus_height = 1.55 if ACTION == "dance" else 1.30
    camera.rotation_euler = (Vector((0, 0, focus_height))-camera.location).to_track_quat("-Z", "Y").to_euler()


bpy.app.handlers.frame_change_post.append(apply_frame)
apply_frame(scene)
output = Path(OUTPUT)
output.mkdir(parents=True, exist_ok=True)
if WEB_WAVE:
    camera.data.ortho_scale = 3.55
    scene.render.resolution_x, scene.render.resolution_y = 216, 270
    scene.render.film_transparent = True
    scene.render.image_settings.color_mode = "RGBA"
    scene.frame_end, scene.frame_step = 78, 2
    scene.render.filepath = str(output / "wave-")
    bpy.ops.render.render(animation=True)
elif POSTER:
    scene.frame_set(72)
    camera.location.x += root.location.x
    camera.rotation_euler = (Vector((root.location.x, 0, 1.48))-camera.location).to_track_quat("-Z", "Y").to_euler()
    camera.data.ortho_scale = 3.55
    scene.render.resolution_x, scene.render.resolution_y = 600, 600
    scene.render.film_transparent = True
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.filepath = str(output / "mascot-poster.png")
    bpy.ops.render.render(write_still=True)
else:
    scene.render.filepath = str(output / "frame-")
    bpy.ops.render.render(animation=True)
