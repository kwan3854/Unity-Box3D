// ABI v1 desktop field order and natural alignment, including the ShapeDesc pointer gap.
#pragma once
#include "box3d_unity.h"
#include <stddef.h>

_Static_assert(sizeof(void*) == 8, "64-bit desktop ABI required");
#define RECORD(type, size, alignment) _Static_assert(sizeof(type) == size && _Alignof(type) == alignment, #type)
#define FIELD(type, field, offset) _Static_assert(offsetof(type, field) == offset, #type "." #field)

RECORD(B3uVec3, 12, 4);
FIELD(B3uVec3, x, 0);
FIELD(B3uVec3, y, 4);
FIELD(B3uVec3, z, 8);

RECORD(B3uQuat, 16, 4);
FIELD(B3uQuat, x, 0);
FIELD(B3uQuat, y, 4);
FIELD(B3uQuat, z, 8);
FIELD(B3uQuat, w, 12);

RECORD(B3uPose, 28, 4);
FIELD(B3uPose, position, 0);
FIELD(B3uPose, rotation, 12);

RECORD(B3uWorldDesc, 36, 4);
FIELD(B3uWorldDesc, gravity, 0);
FIELD(B3uWorldDesc, worker_count, 12);
FIELD(B3uWorldDesc, body_capacity, 16);
FIELD(B3uWorldDesc, joint_capacity, 20);
FIELD(B3uWorldDesc, pair_capacity, 24);
FIELD(B3uWorldDesc, event_capacity, 28);
FIELD(B3uWorldDesc, disable_sleep, 32);

RECORD(B3uWorldStats, 72, 8);
FIELD(B3uWorldStats, steps, 0);
FIELD(B3uWorldStats, sanitized_bodies, 8);
FIELD(B3uWorldStats, guarded_twists, 16);
FIELD(B3uWorldStats, dropped_pairs, 24);
FIELD(B3uWorldStats, dropped_breaks, 32);
FIELD(B3uWorldStats, events_written, 40);
FIELD(B3uWorldStats, bodies, 48);
FIELD(B3uWorldStats, awake_bodies, 52);
FIELD(B3uWorldStats, shapes, 56);
FIELD(B3uWorldStats, joints, 60);
FIELD(B3uWorldStats, touching_pairs, 64);
FIELD(B3uWorldStats, worker_count, 68);

RECORD(B3uBodyDesc, 36, 4);
FIELD(B3uBodyDesc, pose, 0);
FIELD(B3uBodyDesc, type, 28);
FIELD(B3uBodyDesc, bullet, 32);

RECORD(B3uBodyState, 64, 8);
FIELD(B3uBodyState, handle, 0);
FIELD(B3uBodyState, pose, 8);
FIELD(B3uBodyState, linear_velocity, 36);
FIELD(B3uBodyState, angular_velocity, 48);
FIELD(B3uBodyState, awake, 60);

RECORD(B3uShapeDesc, 112, 8);
FIELD(B3uShapeDesc, layer_bits, 0);
FIELD(B3uShapeDesc, mask_bits, 8);
FIELD(B3uShapeDesc, local_pose, 16);
FIELD(B3uShapeDesc, half_extents, 44);
FIELD(B3uShapeDesc, radius, 56);
FIELD(B3uShapeDesc, half_height, 60);
FIELD(B3uShapeDesc, friction, 64);
FIELD(B3uShapeDesc, restitution, 68);
FIELD(B3uShapeDesc, density, 72);
FIELD(B3uShapeDesc, type, 76);
FIELD(B3uShapeDesc, material_tag, 80);
FIELD(B3uShapeDesc, sensor, 82);
FIELD(B3uShapeDesc, vertex_count, 84);
FIELD(B3uShapeDesc, index_count, 88);
FIELD(B3uShapeDesc, vertices, 96);
FIELD(B3uShapeDesc, indices, 104);

RECORD(B3uJointDesc, 104, 8);
FIELD(B3uJointDesc, body_a, 0);
FIELD(B3uJointDesc, body_b, 8);
FIELD(B3uJointDesc, frame_a, 16);
FIELD(B3uJointDesc, frame_b, 44);
FIELD(B3uJointDesc, max_force, 72);
FIELD(B3uJointDesc, max_torque, 76);
FIELD(B3uJointDesc, length, 80);
FIELD(B3uJointDesc, twist_min, 84);
FIELD(B3uJointDesc, twist_max, 88);
FIELD(B3uJointDesc, type, 92);
FIELD(B3uJointDesc, limit_twist, 96);
FIELD(B3uJointDesc, collide_connected, 100);

RECORD(B3uJointLoad, 24, 4);
FIELD(B3uJointLoad, force, 0);
FIELD(B3uJointLoad, torque, 12);

RECORD(B3uContactEvent, 72, 8);
FIELD(B3uContactEvent, body_a, 0);
FIELD(B3uContactEvent, body_b, 8);
FIELD(B3uContactEvent, step, 16);
FIELD(B3uContactEvent, point, 24);
FIELD(B3uContactEvent, normal, 36);
FIELD(B3uContactEvent, normal_speed, 48);
FIELD(B3uContactEvent, slip_speed, 52);
FIELD(B3uContactEvent, impulse, 56);
FIELD(B3uContactEvent, material_tag_a, 60);
FIELD(B3uContactEvent, material_tag_b, 62);
FIELD(B3uContactEvent, phase, 64);
FIELD(B3uContactEvent, sensor, 68);

RECORD(B3uHit, 40, 8);
FIELD(B3uHit, body, 0);
FIELD(B3uHit, point, 8);
FIELD(B3uHit, normal, 20);
FIELD(B3uHit, fraction, 32);
FIELD(B3uHit, material_tag, 36);
FIELD(B3uHit, sensor, 38);

RECORD(B3uMassData, 40, 4);
FIELD(B3uMassData, mass, 0);
FIELD(B3uMassData, center, 4);
FIELD(B3uMassData, diagonal, 16);
FIELD(B3uMassData, off_diagonal, 28);

RECORD(B3uRevoluteSettings, 44, 4);
FIELD(B3uRevoluteSettings, lower_angle, 0);
FIELD(B3uRevoluteSettings, upper_angle, 4);
FIELD(B3uRevoluteSettings, target_angle, 8);
FIELD(B3uRevoluteSettings, hertz, 12);
FIELD(B3uRevoluteSettings, damping_ratio, 16);
FIELD(B3uRevoluteSettings, max_spring_torque, 20);
FIELD(B3uRevoluteSettings, motor_speed, 24);
FIELD(B3uRevoluteSettings, max_motor_torque, 28);
FIELD(B3uRevoluteSettings, enable_limit, 32);
FIELD(B3uRevoluteSettings, enable_spring, 36);
FIELD(B3uRevoluteSettings, enable_motor, 40);

RECORD(B3uOverlap, 16, 8);
FIELD(B3uOverlap, body, 0);
FIELD(B3uOverlap, shape_index, 8);
FIELD(B3uOverlap, material_tag, 12);
FIELD(B3uOverlap, sensor, 14);

RECORD(B3uMover, 40, 4);
FIELD(B3uMover, origin, 0);
FIELD(B3uMover, a, 12);
FIELD(B3uMover, b, 24);
FIELD(B3uMover, radius, 36);

RECORD(B3uMoverPlane, 72, 8);
FIELD(B3uMoverPlane, shape, 0);
FIELD(B3uMoverPlane, normal, 16);
FIELD(B3uMoverPlane, point, 28);
FIELD(B3uMoverPlane, offset, 40);
FIELD(B3uMoverPlane, push_limit, 44);
FIELD(B3uMoverPlane, push, 48);
FIELD(B3uMoverPlane, clip_velocity, 52);
FIELD(B3uMoverPlane, triangle_index, 56);
FIELD(B3uMoverPlane, child_index, 60);
FIELD(B3uMoverPlane, material_index, 64);

RECORD(B3uPlaneResult, 16, 4);
FIELD(B3uPlaneResult, delta, 0);
FIELD(B3uPlaneResult, iterations, 12);

#undef FIELD
#undef RECORD
