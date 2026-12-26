#pragma once
#include "box3d_unity.h"
#include <box3d/box3d.h>
#include <box3d/collision.h>
#include <math.h>
#include <stdlib.h>
#include <string.h>

// Reflection S=diag(1,1,-1). Axial vectors transform by det(S)*S.
static inline b3Vec3 polar(B3uVec3 v) {
    return (b3Vec3){v.x, v.y, -v.z};
}

static inline B3uVec3 unity(b3Vec3 v) {
    return (B3uVec3){v.x, v.y, -v.z};
}

static inline b3Vec3 axial(B3uVec3 v) {
    return (b3Vec3){-v.x, -v.y, v.z};
}

static inline B3uVec3 unity_axial(b3Vec3 v) {
    return (B3uVec3){-v.x, -v.y, v.z};
}

static inline bool valid_vector(B3uVec3 v) {
    return isfinite(b3LengthSquared(polar(v)));
}

static inline bool transform(B3uPose pose, b3Transform* out) {
    B3uQuat r = pose.rotation;
    b3Quat q = {{-r.x, -r.y, r.z}, r.w};
    if (!valid_vector(pose.position) || !isfinite(b3DotQuat(q, q))) {
        return false;
    }
    *out = (b3Transform){polar(pose.position), b3NormalizeQuat(q)};
    return true;
}

typedef struct Body Body;
typedef struct Joint Joint;
typedef struct World World;

typedef struct Shape {
    struct Shape* next;
    Body* body;
    b3ShapeId id;
    b3MeshData* mesh;
    int index;
    uint16_t tag;
    bool sensor;
} Shape;

struct Body {
    uint64_t handle;
    World* world;
    b3BodyId id;
    int type;
    bool was_awake;
    Shape* shapes;
    Joint* ignores;
    b3Transform before;
    b3Vec3 center, linear, angular;
};

struct Joint {
    uint64_t handle;
    b3JointId id;
    Body *a, *b;
    float max_force, max_torque;
    bool guard_twist;
    bool filter;
    b3Quat qa, qb;
    Joint* next_ignore;
};

typedef struct {
    uint64_t a, b;
    B3uContactEvent event;
    int next;
    bool seen;
} Pair;

typedef struct {
    Pair* pairs;
    int* buckets;
    int count;
} PairSet;

struct World {
    uint32_t handle;
    b3WorldId id;
    B3uWorldStats stats;
    Body* bodies;
    Joint* joints;
    int body_cap, joint_cap, body_end, joint_end;
    uint64_t* broken;
    int head, pending;
    B3uContactEvent* events;
    int event_cap, pair_cap;
    PairSet previous, current;
    b3ContactData* contacts;
    b3ShapeId* visitors;
};

World* find_world(uint32_t handle);
World* owner(uint64_t handle);
uint64_t next_handle(World* w, int slot);
Body* find_body(uint64_t handle);
void free_shapes(Body* b);
bool pair_ignored(Body* a, Body* b);
void forget_joint(Joint* j);
void guard_twists(World* w);
void break_joints(World* w);
void record_contacts(World* w);
