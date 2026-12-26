#include "internal.h"

static Joint* find_joint(uint64_t h) {
    World* w = owner(h);
    int i = (uint16_t)h;
    return w && i < w->joint_end && w->joints[i].handle == h ? w->joints + i : NULL;
}

uint64_t b3u_joint_create(uint32_t h, const B3uJointDesc* d) {
    World* w = find_world(h);
    if (!w || !d || !isfinite(d->max_force) || !isfinite(d->max_torque) || d->max_force < 0 || d->max_torque < 0) {
        return 0;
    }
    Body *a = find_body(d->body_a), *b = find_body(d->body_b);
    if (!a || !b || a == b || a->world != w || b->world != w ||
        (a->type != B3U_DYNAMIC && b->type != B3U_DYNAMIC)) {
        return 0;
    }
    int i = 0;
    while (i < w->joint_cap && w->joints[i].handle) {
        i++;
    }
    if (i == w->joint_cap) {
        return 0;
    }
    b3WeldJointDef weld = b3DefaultWeldJointDef();
    b3JointDef base = weld.base;
    base.bodyIdA = a->id;
    base.bodyIdB = b->id;
    base.collideConnected = d->collide_connected != 0;
    if (!transform(d->frame_a, &base.localFrameA) || !transform(d->frame_b, &base.localFrameB)) {
        return 0;
    }
    uint64_t handle = next_handle(w, i);
    if (!handle) {
        return 0;
    }
    b3JointId id;
    switch (d->type) {
        case B3U_WELD:
            weld.base = base;
            id = b3CreateWeldJoint(w->id, &weld);
            break;
        case B3U_DISTANCE: {
            if (!isfinite(d->length) || d->length <= 0) {
                return 0;
            }
            b3DistanceJointDef def = b3DefaultDistanceJointDef();
            def.base = base;
            def.length = d->length;
            id = b3CreateDistanceJoint(w->id, &def);
            break;
        }
        case B3U_REVOLUTE: {
            b3RevoluteJointDef def = b3DefaultRevoluteJointDef();
            def.base = base;
            id = b3CreateRevoluteJoint(w->id, &def);
            break;
        }
        case B3U_PRISMATIC: {
            b3PrismaticJointDef def = b3DefaultPrismaticJointDef();
            def.base = base;
            id = b3CreatePrismaticJoint(w->id, &def);
            break;
        }
        case B3U_SPHERICAL: {
            b3SphericalJointDef def = b3DefaultSphericalJointDef();
            def.base = base;
            if (d->limit_twist) {
                if (!isfinite(d->twist_min) || !isfinite(d->twist_max) || d->twist_min > d->twist_max) {
                    return 0;
                }
                float limit = 0.99f * B3_PI;
                def.enableTwistLimit = true;
                def.lowerTwistAngle = b3ClampFloat(d->twist_min, -limit, limit);
                def.upperTwistAngle = b3ClampFloat(d->twist_max, -limit, limit);
            }
            id = b3CreateSphericalJoint(w->id, &def);
            break;
        }
        case B3U_WHEEL: {
            b3WheelJointDef def = b3DefaultWheelJointDef();
            def.base = base;
            id = b3CreateWheelJoint(w->id, &def);
            break;
        }
        default:
            return 0;
    }
    if (B3_IS_NULL(id)) {
        return 0;
    }
    Joint* j = w->joints + i;
    *j = (Joint){handle,
                 id,
                 a,
                 b,
                 d->max_force,
                 d->max_torque,
                 d->type == B3U_SPHERICAL && d->limit_twist,
                 base.localFrameA.q,
                 base.localFrameB.q};
    w->stats.joints++;
    if (i >= w->joint_end) {
        w->joint_end = i + 1;
    }
    return j->handle;
}

int32_t b3u_joint_destroy(uint64_t h) {
    Joint* j = find_joint(h);
    if (!j) {
        return 0;
    }
    b3DestroyJoint(j->id, true);
    j->a->world->stats.joints--;
    j->handle = 0;
    return 1;
}

int32_t b3u_joint_is_alive(uint64_t h) {
    return find_joint(h) != NULL;
}

int32_t b3u_joint_get_load(uint64_t h, B3uJointLoad* out) {
    Joint* j = find_joint(h);
    if (!j || !out) {
        return 0;
    }
    out->force = unity(b3Joint_GetConstraintForce(j->id));
    out->torque = unity_axial(b3Joint_GetConstraintTorque(j->id));
    return 1;
}

void guard_twists(World* w) {
    for (int i = 0; i < w->joint_end; i++) {
        Joint* j = w->joints + i;
        if (!j->handle || !j->guard_twist) {
            continue;
        }
        // The pinned spherical solver divides by z^2+w^2 at preparation. At a 180°
        // swing the twist is undefined. Suspend just that row until the axes recover.
        b3Quat qa = b3MulQuat(j->a->before.q, j->qa);
        b3Quat qb = b3MulQuat(j->b->before.q, j->qb);
        b3Quat q = b3InvMulQuat(qa, qb);
        bool safe = q.v.z * q.v.z + q.s * q.s > 1e-6f;
        if (!safe) {
            w->stats.guarded_twists++;
        }
        if (b3SphericalJoint_IsTwistLimitEnabled(j->id) != safe) {
            b3SphericalJoint_EnableTwistLimit(j->id, safe);
        }
    }
}

void break_joints(World* w) {
    for (int i = 0; i < w->joint_end; i++) {
        Joint* j = w->joints + i;
        if (!j->handle) {
            continue;
        }
        if ((j->max_force > 0 && b3Length(b3Joint_GetConstraintForce(j->id)) > j->max_force) ||
            (j->max_torque > 0 && b3Length(b3Joint_GetConstraintTorque(j->id)) > j->max_torque)) {
            if (w->pending == w->joint_cap) {
                w->head = (w->head + 1) % w->joint_cap;
                w->pending--;
                w->stats.dropped_breaks++;
            }
            w->broken[(w->head + w->pending) % w->joint_cap] = j->handle;
            w->pending++;
            b3u_joint_destroy(j->handle);
        }
    }
}

int32_t b3u_world_read_broken_joints(uint32_t h, uint64_t* out, int32_t cap) {
    World* w = find_world(h);
    if (!w || !out || cap < 1) {
        return 0;
    }
    int n = cap < w->pending ? cap : w->pending;
    for (int i = 0; i < n; i++) {
        out[i] = w->broken[(w->head + i) % w->joint_cap];
    }
    w->head = (w->head + n) % w->joint_cap;
    w->pending -= n;
    return n;
}
