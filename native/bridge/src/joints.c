#include "internal.h"

static Joint* find_joint(uint64_t h) {
    World* w = owner(h);
    int i = (uint16_t)h;
    return w && i < w->joint_end && w->joints[i].handle == h ? w->joints + i : NULL;
}

// Reserved for the pair-ignore API, never accepted as a public joint descriptor type.
enum { FILTER_ONLY = -1 };

static uint64_t create_joint(uint32_t h, const B3uJointDesc* d) {
    World* w = find_world(h);
    if (!w || !d || !isfinite(d->max_force) || !isfinite(d->max_torque) || d->max_force < 0 || d->max_torque < 0) {
        return 0;
    }
    Body *a = find_body(d->body_a), *b = find_body(d->body_b);
    if (!a || !b || a == b || a->world != w || b->world != w ||
        (d->type != FILTER_ONLY && a->type != B3U_DYNAMIC && b->type != B3U_DYNAMIC)) {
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
        case FILTER_ONLY: {
            b3FilterJointDef def = b3DefaultFilterJointDef();
            def.base = base;
            id = b3CreateFilterJoint(w->id, &def);
            break;
        }
        case B3U_WELD:
            weld.base = base;
            id = b3CreateWeldJoint(w->id, &weld);
            break;
        case B3U_DISTANCE: {
            if (!isfinite(d->length) || d->length < B3_LINEAR_SLOP || d->length > B3_HUGE) {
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
                 d->type == FILTER_ONLY,
                 base.localFrameA.q,
                 base.localFrameB.q,
                 NULL};
    w->stats.joints++;
    if (i >= w->joint_end) {
        w->joint_end = i + 1;
    }
    return j->handle;
}

uint64_t b3u_joint_create(uint32_t h, const B3uJointDesc* d) {
    return d && d->type != FILTER_ONLY ? create_joint(h, d) : 0;
}

int32_t b3u_joint_destroy(uint64_t h) {
    Joint* j = find_joint(h);
    if (!j) {
        return 0;
    }
    // Re-query stationary proxies even for ordinary joints and automatic breaks.
    b3Joint_SetCollideConnected(j->id, true);
    b3DestroyJoint(j->id, true);
    forget_joint(j);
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
    b3Vec3 force = b3Joint_GetConstraintForce(j->id);
    b3Vec3 torque = b3Joint_GetConstraintTorque(j->id);
    if (!finite_norm(force) || !finite_norm(torque)) {
        return 0;
    }
    *out = (B3uJointLoad){unity(force), unity_axial(torque)};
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
        if (j->max_force == 0 && j->max_torque == 0) {
            continue;
        }
        B3uJointLoad load;
        if (!b3u_joint_get_load(j->handle, &load)) {
            // An invalid load is never evidence of an overload. GetJointLoad reports failure.
            continue;
        }
        if ((j->max_force > 0 && b3Length(polar(load.force)) > j->max_force) ||
            (j->max_torque > 0 && b3Length(axial(load.torque)) > j->max_torque)) {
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

// Keep each filter on the newer body's list. Sensor collection then visits only
// exclusions for this body instead of scanning every joint for every overlap.
static Joint** ignore_link(Body* newer, Body* older) {
    Joint** link = &newer->ignores;
    while (*link && (*link)->b != older) {
        link = &(*link)->next_ignore;
    }
    return link;
}

bool pair_ignored(Body* a, Body* b) {
    return (a->handle > b->handle ? *ignore_link(a, b) : *ignore_link(b, a)) != NULL;
}

void forget_joint(Joint* j) {
    if (j->filter) {
        *ignore_link(j->a, j->b) = j->next_ignore;
    }
    World* w = j->a->world;
    w->stats.joints--;
    j->handle = 0;
    while (w->joint_end && !w->joints[w->joint_end - 1].handle) {
        --w->joint_end;
    }
}

int32_t b3u_world_set_pair_ignore(uint32_t h, uint64_t ha, uint64_t hb, int32_t ignore) {
    World* w = find_world(h);
    Body *a = find_body(ha), *b = find_body(hb);
    if (!w || !a || !b || a == b || a->world != w || b->world != w) {
        return 0;
    }
    if (a->handle < b->handle) {
        Body* temp = a;
        a = b;
        b = temp;
    }
    Joint* current = *ignore_link(a, b);
    if (current) {
        return ignore ? 1 : b3u_joint_destroy(current->handle);
    }
    if (!ignore) {
        return 1;
    }
    B3uJointDesc d = {0};
    d.body_a = a->handle;
    d.body_b = b->handle;
    d.type = FILTER_ONLY;
    Joint* j = find_joint(create_joint(h, &d));
    if (!j) {
        return 0;
    }
    j->next_ignore = a->ignores;
    a->ignores = j;
    return 1;
}

static void wake_joint(Joint* j) {
    if (j->a->type != B3U_STATIC) {
        b3Body_SetAwake(j->a->id, true);
    }
    if (j->b->type != B3U_STATIC) {
        b3Body_SetAwake(j->b->id, true);
    }
}

int32_t b3u_joint_set_revolute(uint64_t h, const B3uRevoluteSettings* s) {
    Joint* j = find_joint(h);
    if (!j || b3Joint_GetType(j->id) != b3_revoluteJoint || !s || !isfinite(s->lower_angle) ||
        !isfinite(s->upper_angle) || s->lower_angle > s->upper_angle || !isfinite(s->target_angle) ||
        fabsf(s->target_angle) > B3_PI || !isfinite(s->hertz) || s->hertz < 0 || !isfinite(s->damping_ratio) ||
        s->damping_ratio < 0 || !isfinite(s->max_spring_torque) || s->max_spring_torque < 0 ||
        !isfinite(s->motor_speed) || !isfinite(s->max_motor_torque) || s->max_motor_torque < 0) {
        return 0;
    }
    // Bound the softness denominator over every supported substep (1 us/128 .. 1 s).
    double omega = 2.0 * B3_PI * s->hertz;
    double damping = 2.0 * s->damping_ratio;
    if (fabsf(s->lower_angle) > B3_PI || fabsf(s->upper_angle) > B3_PI || fabsf(s->motor_speed) > B3_HUGE ||
        s->max_motor_torque > 1e12f || s->max_spring_torque > 1e12f ||
        omega * (damping + omega) >= 0.99 * FLT_MAX || damping + omega > FLT_MAX ||
        (s->hertz > 0 && damping + omega * (1e-6 / 128.0) < FLT_MIN)) {
        return 0;
    }
    b3RevoluteJoint_SetLimits(j->id, s->lower_angle, s->upper_angle);
    b3RevoluteJoint_EnableLimit(j->id, s->enable_limit != 0);
    b3RevoluteJoint_SetTargetAngle(j->id, s->target_angle);
    b3RevoluteJoint_SetSpringHertz(j->id, s->hertz);
    b3RevoluteJoint_SetSpringDampingRatio(j->id, s->damping_ratio);
    b3RevoluteJoint_SetMaxSpringTorque(j->id, s->max_spring_torque);
    b3RevoluteJoint_EnableSpring(j->id, s->enable_spring != 0);
    b3RevoluteJoint_SetMotorSpeed(j->id, s->motor_speed);
    b3RevoluteJoint_SetMaxMotorTorque(j->id, s->max_motor_torque);
    b3RevoluteJoint_EnableMotor(j->id, s->enable_motor != 0);
    wake_joint(j);
    return 1;
}

int32_t b3u_joint_set_distance_range(uint64_t h, float min_length, float max_length) {
    Joint* j = find_joint(h);
    if (!j || b3Joint_GetType(j->id) != b3_distanceJoint || !isfinite(min_length) || !isfinite(max_length) ||
        min_length < 0 || min_length > max_length || max_length < B3_LINEAR_SLOP || max_length > B3_HUGE) {
        return 0;
    }
    // The pinned solver uses the rigid length when spring mode is off or limits coincide.
    // Zero hertz skips the spring impulse but keeps the unilateral limit rows active.
    b3DistanceJoint_SetLength(j->id, max_length);
    b3DistanceJoint_SetLengthRange(j->id, min_length, max_length);
    b3DistanceJoint_SetSpringHertz(j->id, 0);
    b3DistanceJoint_EnableSpring(j->id, true);
    b3DistanceJoint_EnableLimit(j->id, true);
    wake_joint(j);
    return 1;
}
