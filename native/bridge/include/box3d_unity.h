#pragma once
#include <stdint.h>

#define BOX3D_UNITY_ABI_VERSION 1
#if defined(_WIN32)
#ifdef B3U_BUILD
#define B3U_API __declspec(dllexport)
#else
#define B3U_API __declspec(dllimport)
#endif
#else
#define B3U_API __attribute__((visibility("default")))
#endif

#ifdef __cplusplus
extern "C" {
#endif

// Unity space, metres, seconds, radians. Natural alignment, cdecl. Zero handle = invalid.
// Serialize API calls on the owning thread. Box3D owns any simulation worker threads.
// Mutations return 1 on success, 0 on invalid input. Batch reads return the count written.
typedef struct {
    float x, y, z;
} B3uVec3;

typedef struct {
    float x, y, z, w;
} B3uQuat; // xyzw. Zero-initialized input means identity.

typedef struct {
    B3uVec3 position;
    B3uQuat rotation;
} B3uPose;

enum { B3U_STATIC, B3U_KINEMATIC, B3U_DYNAMIC };

enum { B3U_BOX, B3U_SPHERE, B3U_CAPSULE, B3U_HULL, B3U_CYLINDER, B3U_MESH };

enum { B3U_WELD, B3U_DISTANCE, B3U_REVOLUTE, B3U_PRISMATIC, B3U_SPHERICAL, B3U_WHEEL };

enum { B3U_BEGAN, B3U_STAYS, B3U_ENDED };

typedef struct {
    B3uVec3 gravity;
    int32_t worker_count;                  // 0 or 1 = serial, up to 32
    int32_t body_capacity, joint_capacity; // default 1024, 256
    int32_t pair_capacity, event_capacity; // default 4096 concurrent shape pairs, 8192 events
    int32_t disable_sleep;
} B3uWorldDesc;

typedef struct {
    uint64_t steps, sanitized_bodies, guarded_twists, dropped_pairs, dropped_breaks, events_written;
    int32_t bodies, awake_bodies, shapes, joints, touching_pairs, worker_count;
} B3uWorldStats;

typedef struct {
    B3uPose pose;
    int32_t type;
    int32_t bullet;
} B3uBodyDesc;

typedef struct {
    uint64_t handle;
    B3uPose pose;
    B3uVec3 linear_velocity, angular_velocity;
    int32_t awake;
} B3uBodyState;

typedef struct {
    uint64_t layer_bits, mask_bits; // explicit, zero matches nothing
    B3uPose local_pose;
    B3uVec3 half_extents;      // box
    float radius, half_height; // capsule endpoint offset or cylinder half height along local Y
    float friction, restitution, density;
    int32_t type;
    uint16_t material_tag, sensor;
    int32_t vertex_count, index_count;
    const B3uVec3* vertices; // hull or static mesh, copied during creation
    const int32_t* indices;  // mesh triangles, Unity winding
} B3uShapeDesc;

typedef struct {
    uint64_t body_a, body_b;
    B3uPose frame_a, frame_b;    // body-local frames. Slide on X, spin/twist about Z.
    float max_force, max_torque; // zero disables the respective break threshold
    float length;                // distance joint rest length
    float twist_min, twist_max;  // spherical only, radians, clamped to +/-0.99 pi
    int32_t type, limit_twist, collide_connected;
} B3uJointDesc;

typedef struct {
    B3uVec3 force, torque;
} B3uJointLoad;

typedef struct {
    uint64_t body_a, body_b, step;
    B3uVec3 point, normal;                   // A to B. Sensor overlaps have no manifold.
    float normal_speed, slip_speed, impulse; // positive approach, tangent magnitude, total N*s
    uint16_t material_tag_a, material_tag_b;
    int32_t phase, sensor;
} B3uContactEvent;

typedef struct {
    uint64_t body;
    B3uVec3 point, normal;
    float fraction;
    uint16_t material_tag, sensor;
} B3uHit;

B3U_API uint32_t b3u_abi_version(void);
B3U_API int64_t b3u_engine_bytes(void); // process-wide Box3D allocation counter
B3U_API uint32_t b3u_world_create(const B3uWorldDesc* desc);
B3U_API int32_t b3u_world_destroy(uint32_t world_id);
B3U_API int32_t b3u_world_set_gravity(uint32_t world_id, B3uVec3 gravity);
B3U_API int32_t b3u_world_get_stats(uint32_t world_id, B3uWorldStats* stats);
B3U_API int32_t b3u_world_explode(uint32_t world_id, B3uVec3 position, float radius, float impulse_per_area);
B3U_API int32_t b3u_world_step(uint32_t world_id, float dt, int32_t substeps);
// Includes sleeping non-static bodies, stable slot order. No pointers retained.
B3U_API int32_t b3u_world_read_states(uint32_t world_id, B3uBodyState* out_states, int32_t capacity);
B3U_API int32_t b3u_world_step_and_read_states(uint32_t world_id, float dt, int32_t substeps,
                                               B3uBodyState* out_states, int32_t capacity);
// Each reader starts with cursor=0. Overrun advances to the oldest retained event.
B3U_API int32_t b3u_world_read_contacts(uint32_t world_id, uint64_t* cursor, B3uContactEvent* out_contacts,
                                        int32_t capacity);
// Destructive FIFO, capacity = joint_capacity. Overflow drops oldest.
B3U_API int32_t b3u_world_read_broken_joints(uint32_t world_id, uint64_t* out_handles, int32_t capacity);

B3U_API uint64_t b3u_body_create(uint32_t world_id, const B3uBodyDesc* desc);
B3U_API int32_t b3u_body_destroy(uint64_t body);
B3U_API int32_t b3u_body_is_alive(uint64_t body);
B3U_API int32_t b3u_body_add_shape(uint64_t body, const B3uShapeDesc* desc); // repeat for compounds
B3U_API int32_t b3u_body_place(uint64_t body, B3uPose pose);
B3U_API int32_t b3u_body_move_to(uint64_t body, B3uPose pose, float dt);
B3U_API int32_t b3u_body_set_kinematic(uint64_t body, int32_t kinematic);
B3U_API int32_t b3u_body_set_velocity(uint64_t body, B3uVec3 linear, B3uVec3 angular);
B3U_API int32_t b3u_body_add_force(uint64_t body, B3uVec3 force);
B3U_API int32_t b3u_body_add_torque(uint64_t body, B3uVec3 torque);
B3U_API int32_t b3u_body_add_impulse(uint64_t body, B3uVec3 impulse);
B3U_API int32_t b3u_body_wake_up(uint64_t body);
B3U_API int32_t b3u_body_get_state(uint64_t body, B3uBodyState* state);

B3U_API uint64_t b3u_joint_create(uint32_t world_id, const B3uJointDesc* desc);
B3U_API int32_t b3u_joint_destroy(uint64_t joint);
B3U_API int32_t b3u_joint_is_alive(uint64_t joint);
B3U_API int32_t b3u_joint_get_load(uint64_t joint, B3uJointLoad* load);

// Segment translation = direction * distance. Results nearest first, truncated to capacity.
B3U_API int32_t b3u_world_raycast(uint32_t world_id, B3uVec3 origin, B3uVec3 translation, uint64_t mask,
                                  B3uHit* hit);
B3U_API int32_t b3u_world_raycast_all(uint32_t world_id, B3uVec3 origin, B3uVec3 translation, uint64_t mask,
                                      B3uHit* hits, int32_t capacity);
// Capsule centres in world space. Equal endpoints sweep a sphere.
B3U_API int32_t b3u_world_sweep_all(uint32_t world_id, B3uVec3 a, B3uVec3 b, float radius, B3uVec3 translation,
                                    uint64_t mask, B3uHit* hits, int32_t capacity);

#ifdef __cplusplus
}
#endif
