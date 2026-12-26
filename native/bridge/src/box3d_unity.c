#include "internal.h"

_Static_assert(sizeof(B3uBodyState) == 64 && sizeof(B3uContactEvent) == 72 && sizeof(B3uHit) == 40,
               "ABI v1 layout");
_Static_assert(sizeof(B3uWorldDesc) == 36 && sizeof(B3uWorldStats) == 72 && sizeof(B3uBodyDesc) == 36,
               "ABI v1 world and body layout");
_Static_assert(sizeof(B3uShapeDesc) == 112 && sizeof(B3uJointDesc) == 104 && sizeof(B3uJointLoad) == 24,
               "ABI v1 desktop layout");
_Static_assert(sizeof(B3uMassData) == 40 && sizeof(B3uRevoluteSettings) == 44 && sizeof(B3uOverlap) == 16,
               "v0.2 body, joint and overlap layout");
_Static_assert(sizeof(B3uMover) == 40 && sizeof(B3uMoverPlane) == 72 && sizeof(B3uPlaneResult) == 16,
               "v0.2 mover layout");
_Static_assert(B3_MAX_WORLDS <= 256, "world slot must fit in one byte");

// Never pass a caller-supplied index to Box3D. The generation survives world destruction
// and is shared by body and joint slots, so even a wrong-kind handle is harmless.
static World worlds[B3_MAX_WORLDS];
static uint32_t world_generations[B3_MAX_WORLDS];
static uint64_t object_generations[B3_MAX_WORLDS];

World* find_world(uint32_t h) {
    unsigned slot = h & 255;
    return h && slot < B3_MAX_WORLDS && worlds[slot].handle == h ? worlds + slot : NULL;
}

World* owner(uint64_t h) {
    unsigned slot = (h >> 16) & 255;
    return h && slot < B3_MAX_WORLDS && worlds[slot].handle ? worlds + slot : NULL;
}

uint64_t next_handle(World* w, int slot) {
    unsigned index = w->handle & 255;
    if (object_generations[index] == (UINT64_MAX >> 24)) {
        return 0; // Never wrap a generation back onto a previously issued handle.
    }
    return (++object_generations[index] << 24) | ((uint64_t)index << 16) | (uint16_t)slot;
}

Body* find_body(uint64_t h) {
    World* w = owner(h);
    int i = (uint16_t)h;
    return w && i < w->body_end && w->bodies[i].handle == h ? w->bodies + i : NULL;
}

uint32_t b3u_abi_version(void) {
    return BOX3D_UNITY_ABI_VERSION;
}

int64_t b3u_engine_bytes(void) {
    return b3GetByteCount();
}

static void dispose(World* w) {
    if (B3_IS_NON_NULL(w->id)) {
        b3DestroyWorld(w->id);
    }
    for (int i = 0; i < w->body_end; i++) {
        free_shapes(w->bodies + i);
    }
    free(w->bodies);
    free(w->joints);
    free(w->events);
    free(w->broken);
    free(w->contacts);
    free(w->visitors);
    free(w->current.pairs);
    free(w->previous.pairs);
    free(w->current.buckets);
    free(w->previous.buckets);
    *w = (World){0};
}

uint32_t b3u_world_create(const B3uWorldDesc* d) {
    if (!d || !valid_vector(d->gravity) || d->worker_count < 0 || d->worker_count > B3_MAX_WORKERS ||
        d->body_capacity < 0 || d->body_capacity > 65536 || d->joint_capacity < 0 || d->joint_capacity > 65536 ||
        d->pair_capacity < 0 || d->pair_capacity > 1048576 || d->event_capacity < 0 ||
        d->event_capacity > 4194304) {
        return 0;
    }
    int index = 0;
    while (index < B3_MAX_WORLDS && (worlds[index].handle || world_generations[index] == 0xffffff ||
                                     object_generations[index] == (UINT64_MAX >> 24))) {
        index++;
    }
    if (index == B3_MAX_WORLDS) {
        return 0;
    }
    World* w = worlds + index;
    w->body_cap = d->body_capacity ? d->body_capacity : 1024;
    w->joint_cap = d->joint_capacity ? d->joint_capacity : 256;
    w->event_cap = d->event_capacity ? d->event_capacity : 8192;
    w->pair_cap = d->pair_capacity ? d->pair_capacity : 4096;
    w->bodies = calloc(w->body_cap, sizeof(Body));
    w->joints = calloc(w->joint_cap, sizeof(Joint));
    w->broken = calloc(w->joint_cap, sizeof(uint64_t));
    w->events = calloc(w->event_cap, sizeof(B3uContactEvent));
    w->scratch_cap = w->pair_cap;
    w->contacts = calloc(w->scratch_cap, sizeof(b3ContactData));
    w->visitors = calloc(w->scratch_cap, sizeof(b3ShapeId));
    w->current.pairs = calloc(w->pair_cap, sizeof(Pair));
    w->previous.pairs = calloc(w->pair_cap, sizeof(Pair));
    w->current.buckets = calloc(w->pair_cap, sizeof(int));
    w->previous.buckets = calloc(w->pair_cap, sizeof(int));
    if (!w->bodies || !w->joints || !w->broken || !w->events || !w->contacts || !w->visitors ||
        !w->current.pairs || !w->previous.pairs || !w->current.buckets || !w->previous.buckets) {
        dispose(w);
        return 0;
    }
    b3WorldDef def = b3DefaultWorldDef();
    def.gravity = polar(d->gravity);
    def.workerCount = d->worker_count > 1 ? (uint32_t)d->worker_count : 1;
    def.enableSleep = !d->disable_sleep;
    def.capacity.dynamicBodyCount = w->body_cap;
    def.capacity.dynamicShapeCount = w->body_cap;
    def.capacity.contactCount = w->pair_cap;
    w->id = b3CreateWorld(&def);
    if (B3_IS_NULL(w->id)) {
        dispose(w);
        return 0;
    }
    w->handle = (++world_generations[index] << 8) | (unsigned)index;
    w->stats.worker_count = b3World_GetWorkerCount(w->id);
    // Start the lazy upstream scheduler before the application enters its step loop.
    if (w->stats.worker_count > 1) {
        b3World_Step(w->id, 0, 1);
    }
    return w->handle;
}

int32_t b3u_world_destroy(uint32_t h) {
    World* w = find_world(h);
    if (!w) {
        return 0;
    }
    dispose(w);
    return 1;
}

int32_t b3u_world_set_gravity(uint32_t h, B3uVec3 gravity) {
    World* w = find_world(h);
    if (!w || !valid_vector(gravity)) {
        return 0;
    }
    b3World_SetGravity(w->id, polar(gravity));
    return 1;
}

int32_t b3u_world_get_stats(uint32_t h, B3uWorldStats* stats) {
    World* w = find_world(h);
    if (!w || !stats) {
        return 0;
    }
    *stats = w->stats;
    stats->awake_bodies = b3World_GetAwakeBodyCount(w->id);
    return 1;
}

// The gyro solver uses a 3x3 Jacobian J and Cramer's rule before it clamps speeds.
// For a positive tensor its trace bounds its norm. Bound both det(J) and the
// numerator (two columns of J and the angular residual) at the longest step.
static bool safe_spin(b3Matrix3 inertia, b3Vec3 angular) {
    double speed2 = b3LengthSquared(angular);
    if (!(speed2 <= 1e18)) {
        return false;
    }
    double norm = (double)inertia.cx.x + inertia.cy.y + inertia.cz.z;
    double jacobian = norm * (1.0 + 2.0 * sqrt(speed2));
    double residual = norm * speed2;
    return jacobian * jacobian * fmax(jacobian, residual) < 0.5 * FLT_MAX;
}

int32_t b3u_world_explode(uint32_t h, B3uVec3 position, float radius, float impulse) {
    World* w = find_world(h);
    if (!w || !valid_vector(position) || !valid_radius(radius) || !(fabsf(impulse) <= B3_HUGE)) {
        return 0;
    }
    b3ExplosionDef def = b3DefaultExplosionDef();
    def.position = polar(position);
    def.radius = radius;
    def.impulsePerArea = impulse;
    // The solver applies an impulse per projected shape area, bypassing its speed limiter.
    // Keep pre-blast velocities for rollback if a manual mass makes a response unsafe.
    for (int i = 0; i < w->body_end; ++i) {
        Body* b = w->bodies + i;
        if (b->type == B3U_DYNAMIC) {
            b->linear = b3Body_GetLinearVelocity(b->id);
            b->angular = b3Body_GetAngularVelocity(b->id);
        }
    }
    b3World_Explode(w->id, &def);
    for (int i = 0; i < w->body_end; ++i) {
        Body* b = w->bodies + i;
        if (b->type == B3U_DYNAMIC &&
            (!(b3LengthSquared(b3Body_GetLinearVelocity(b->id)) <= 1e18f) ||
             !safe_spin(b3Body_GetLocalRotationalInertia(b->id), b3Body_GetAngularVelocity(b->id)))) {
            for (int k = 0; k < w->body_end; ++k) {
                Body* other = w->bodies + k;
                if (other->type == B3U_DYNAMIC) {
                    b3Body_SetLinearVelocity(other->id, other->linear);
                    b3Body_SetAngularVelocity(other->id, other->angular);
                }
            }
            return 0;
        }
    }
    return 1;
}

uint64_t b3u_body_create(uint32_t h, const B3uBodyDesc* d) {
    World* w = find_world(h);
    b3Transform t;
    if (!w || !d || d->type < B3U_STATIC || d->type > B3U_DYNAMIC || !transform(d->pose, &t)) {
        return 0;
    }
    int i = 0;
    while (i < w->body_cap && w->bodies[i].handle) {
        i++;
    }
    if (i == w->body_cap) {
        return 0;
    }
    uint64_t handle = next_handle(w, i);
    if (!handle) {
        return 0;
    }
    Body* b = w->bodies + i;
    b3BodyDef def = b3DefaultBodyDef();
    def.position = t.p;
    def.rotation = t.q;
    def.type = (b3BodyType)d->type;
    def.isBullet = d->bullet != 0 && d->type == B3U_DYNAMIC;
    def.userData = b;
    b->id = b3CreateBody(w->id, &def);
    if (B3_IS_NULL(b->id)) {
        return 0;
    }
    b->world = w;
    b->type = d->type;
    b->handle = handle;
    if (i >= w->body_end) {
        w->body_end = i + 1;
    }
    w->stats.bodies++;
    return b->handle;
}

int32_t b3u_body_destroy(uint64_t h) {
    Body* b = find_body(h);
    if (!b) {
        return 0;
    }
    World* w = b->world;
    // Box3D destroys attached joints with the body.
    for (int i = 0; i < w->joint_end; i++) {
        Joint* j = w->joints + i;
        if (j->handle && (j->a == b || j->b == b)) {
            forget_joint(j);
        }
    }
    b3DestroyBody(b->id);
    free_shapes(b);
    *b = (Body){0};
    w->stats.bodies--;
    while (w->body_end && !w->bodies[w->body_end - 1].handle) {
        --w->body_end;
    }
    return 1;
}

int32_t b3u_body_is_alive(uint64_t h) {
    return find_body(h) != NULL;
}

int32_t b3u_body_wake_up(uint64_t h) {
    Body* b = find_body(h);
    if (!b || b->type == B3U_STATIC) {
        return 0;
    }
    b3Body_SetAwake(b->id, true);
    return 1;
}

int32_t b3u_body_place(uint64_t h, B3uPose pose) {
    Body* b = find_body(h);
    b3Transform t;
    if (!b || !transform(pose, &t) || (b->shapes && !fits_world(t.p, b->reach))) {
        return 0;
    }
    if (b->type != B3U_STATIC) {
        b3Body_SetAwake(b->id, true);
    }
    b3Body_SetTransform(b->id, t.p, t.q);
    return 1;
}

int32_t b3u_body_move_to(uint64_t h, B3uPose pose, float dt) {
    Body* b = find_body(h);
    b3Transform t;
    if (!b || b->type != B3U_KINEMATIC || !transform(pose, &t) || !isfinite(dt) || dt < 1e-6f ||
        (b->shapes && !fits_world(t.p, b->reach)) ||
        !valid_vector(unity(b3MulSV(1.0f / dt, b3Sub(t.p, b3Body_GetPosition(b->id)))))) {
        return 0;
    }
    b3Body_SetTargetTransform(b->id, t, dt, true);
    return 1;
}

int32_t b3u_body_set_kinematic(uint64_t h, int32_t kinematic) {
    Body* b = find_body(h);
    if (!b || b->type == B3U_STATIC) {
        return 0;
    }
    int type = kinematic ? B3U_KINEMATIC : B3U_DYNAMIC;
    if (type == b->type) {
        return 1;
    }
    // Stay on SetType's disabled-body path. Avoid transferring between identical awake sets.
    b3Body_SetAwake(b->id, true);
    b3Body_Disable(b->id);
    b3Body_SetType(b->id, (b3BodyType)type);
    b3Body_Enable(b->id);
    b3Body_SetAwake(b->id, true);
    b->type = type;
    return 1;
}

int32_t b3u_body_set_velocity(uint64_t h, B3uVec3 v, B3uVec3 omega) {
    Body* b = find_body(h);
    if (!b || b->type == B3U_STATIC || !valid_vector(v) || !valid_vector(omega) ||
        (b->type == B3U_DYNAMIC && !safe_spin(b3Body_GetLocalRotationalInertia(b->id), axial(omega)))) {
        return 0;
    }
    b3Body_SetLinearVelocity(b->id, polar(v));
    b3Body_SetAngularVelocity(b->id, axial(omega));
    return 1;
}

// Check the same derived velocities Box3D will form, including the point moment.
// For forces, use the largest allowed step (1 s) and include pending loads.
static bool valid_load(const Body* b, b3Vec3 force, b3Vec3 torque) {
    float mass = b3Body_GetMass(b->id);
    if (!(mass > 0) || !finite_norm(force) || !finite_norm(torque)) {
        return false;
    }
    b3Vec3 linear = b3MulAdd(b3Body_GetLinearVelocity(b->id), 1.0f / mass, force);
    b3Vec3 angular =
        b3Add(b3Body_GetAngularVelocity(b->id), b3MulMV(b3Body_GetWorldInverseRotationalInertia(b->id), torque));
    return b3LengthSquared(linear) <= 1e18f && safe_spin(b3Body_GetLocalRotationalInertia(b->id), angular);
}

static bool accumulate(Body* b, b3Vec3 force, b3Vec3 torque) {
    force = b3Add(b->force, force);
    torque = b3Add(b->torque, torque);
    if (!valid_load(b, force, torque)) {
        return false;
    }
    b->force = force;
    b->torque = torque;
    return true;
}

int32_t b3u_body_add_force(uint64_t h, B3uVec3 v) {
    Body* b = find_body(h);
    if (!b || b->type != B3U_DYNAMIC || !valid_vector(v) || !accumulate(b, polar(v), b3Vec3_zero)) {
        return 0;
    }
    b3Body_ApplyForceToCenter(b->id, polar(v), true);
    return 1;
}

int32_t b3u_body_add_torque(uint64_t h, B3uVec3 v) {
    Body* b = find_body(h);
    if (!b || b->type != B3U_DYNAMIC || !valid_vector(v) || !accumulate(b, b3Vec3_zero, axial(v))) {
        return 0;
    }
    b3Body_ApplyTorque(b->id, axial(v), true);
    return 1;
}

int32_t b3u_body_add_impulse(uint64_t h, B3uVec3 v) {
    Body* b = find_body(h);
    if (!b || b->type != B3U_DYNAMIC || !valid_vector(v) || !valid_load(b, polar(v), b3Vec3_zero)) {
        return 0;
    }
    b3Body_ApplyLinearImpulseToCenter(b->id, polar(v), true);
    return 1;
}

static void read_body(const Body* b, B3uBodyState* state) {
    b3Transform t = b3Body_GetTransform(b->id);
    *state = (B3uBodyState){b->handle,
                            {unity(t.p), {-t.q.v.x, -t.q.v.y, t.q.v.z, t.q.s}},
                            unity(b3Body_GetLinearVelocity(b->id)),
                            unity_axial(b3Body_GetAngularVelocity(b->id)),
                            b3Body_IsAwake(b->id)};
}

int32_t b3u_body_get_state(uint64_t h, B3uBodyState* state) {
    Body* b = find_body(h);
    if (!b || !state) {
        return 0;
    }
    read_body(b, state);
    return 1;
}

int32_t b3u_world_read_states(uint32_t h, B3uBodyState* out, int32_t cap) {
    World* w = find_world(h);
    if (!w || !out) {
        return 0;
    }
    int n = 0;
    for (int i = 0; i < w->body_end && n < cap; i++) {
        Body* b = w->bodies + i;
        if (b->handle && b->type != B3U_STATIC) {
            read_body(b, out + n++);
        }
    }
    return n;
}

int32_t b3u_world_step(uint32_t h, float dt, int32_t substeps) {
    World* w = find_world(h);
    if (!w || !isfinite(dt) || dt < 1e-6f || dt > 1 || substeps < 1 || substeps > 128) {
        return 0;
    }
    for (int i = 0; i < w->body_end; i++) {
        Body* b = w->bodies + i;
        if (!b->handle) {
            continue;
        }
        b->force = b->torque = b3Vec3_zero;
        b->before = b3Body_GetTransform(b->id);
        b->was_awake = b3Body_IsAwake(b->id);
        b->center = b3Body_GetWorldCenter(b->id);
        b->linear = b3Body_GetLinearVelocity(b->id);
        b->angular = b3Body_GetAngularVelocity(b->id);
    }
    guard_twists(w);
    b3World_Step(w->id, dt, substeps);
    w->stats.steps++;
    for (int i = 0; i < w->body_end; i++) {
        Body* b = w->bodies + i;
        if (!b->handle || b->type == B3U_STATIC) {
            continue;
        }
        if (!b3IsValidTransform(b3Body_GetTransform(b->id)) || !finite_norm(b3Body_GetLinearVelocity(b->id)) ||
            !finite_norm(b3Body_GetAngularVelocity(b->id))) {
            b3Body_SetTransform(b->id, b->before.p, b->before.q);
            b3Body_SetLinearVelocity(b->id, b3Vec3_zero);
            b3Body_SetAngularVelocity(b->id, b3Vec3_zero);
            w->stats.sanitized_bodies++;
        }
    }
    record_contacts(w);
    break_joints(w);
    return 1;
}

int32_t b3u_world_step_and_read_states(uint32_t h, float dt, int32_t substeps, B3uBodyState* out, int32_t cap) {
    if (!out || cap < 1 || !b3u_world_step(h, dt, substeps)) {
        return 0;
    }
    return b3u_world_read_states(h, out, cap);
}

int32_t b3u_body_apply_force_at_point(uint64_t h, B3uVec3 force, B3uVec3 point) {
    Body* b = find_body(h);
    if (!b || b->type != B3U_DYNAMIC || !valid_vector(force) || !valid_vector(point)) {
        return 0;
    }
    b3Vec3 arm = b3Sub(polar(point), b3Body_GetWorldCenter(b->id));
    if (!accumulate(b, polar(force), b3Cross(arm, polar(force)))) {
        return 0;
    }
    b3Body_ApplyForce(b->id, polar(force), polar(point), true);
    return 1;
}

int32_t b3u_body_apply_impulse_at_point(uint64_t h, B3uVec3 impulse, B3uVec3 point) {
    Body* b = find_body(h);
    if (!b || b->type != B3U_DYNAMIC || !valid_vector(impulse) || !valid_vector(point)) {
        return 0;
    }
    b3Vec3 arm = b3Sub(polar(point), b3Body_GetWorldCenter(b->id));
    if (!valid_load(b, polar(impulse), b3Cross(arm, polar(impulse)))) {
        return 0;
    }
    b3Body_ApplyLinearImpulse(b->id, polar(impulse), polar(point), true);
    return 1;
}

int32_t b3u_body_get_mass_data(uint64_t h, B3uMassData* out) {
    Body* b = find_body(h);
    if (!b || b->type != B3U_DYNAMIC || !out) {
        return 0;
    }
    b3MassData m = b3Body_GetMassData(b->id);
    b3Matrix3 i = m.inertia;
    if (!(m.mass > 0) || !isfinite(m.mass) || !finite_norm(m.center) || !b3IsValidMatrix3(i)) {
        return 0;
    }
    *out = (B3uMassData){m.mass, unity(m.center), {i.cx.x, i.cy.y, i.cz.z}, {i.cx.y, -i.cx.z, -i.cy.z}};
    return 1;
}

bool valid_mass(const Body* b, b3MassData m) {
    if (!(m.mass >= 1e-9f && m.mass <= 1e12f) || !valid_vector(unity(m.center)) || !b3IsValidMatrix3(m.inertia)) {
        return false;
    }
    b3Matrix3 i = m.inertia;
    // Check definiteness in double as well. Rounded float minors can hide cancellation.
    double x = i.cx.x, y = i.cy.y, z = i.cz.z, xy = i.cx.y, xz = i.cx.z, yz = i.cy.z;
    double det64 = x * (y * z - yz * yz) - xy * (xy * z - yz * xz) + xz * (xy * yz - y * xz);
    if (x > 1e12 || y > 1e12 || z > 1e12 || x * y <= xy * xy || det64 <= 0) {
        return false;
    }
    float det = b3Det(i);
    // Positive leading minors alone do not guarantee the float inverse exists.
    // b3InvertT returns a finite zero matrix below this threshold.
    if (i.cx.x <= 0 || i.cy.y <= 0 || i.cz.z <= 0 || i.cx.x * i.cy.y <= i.cx.y * i.cx.y || !isfinite(det) ||
        det <= 1000.0f * FLT_MIN) {
        return false;
    }
    b3Matrix3 inv = b3InvertT(i);
    if (!b3IsValidMatrix3(inv) || inv.cx.x <= 0 || inv.cy.y <= 0 || inv.cz.z <= 0 || inv.cx.x > 1e12f ||
        inv.cy.y > 1e12f || inv.cz.z > 1e12f) {
        return false;
    }
    b3Vec3 shift = b3Sub(b3Body_GetWorldPoint(b->id, m.center), b3Body_GetWorldCenter(b->id));
    b3Vec3 linear = b3Add(b3Body_GetLinearVelocity(b->id), b3Cross(b3Body_GetAngularVelocity(b->id), shift));
    b3Vec3 localTorque = b3Body_GetLocalVector(b->id, b->torque);
    b3Vec3 angular = b3Body_GetLocalVector(b->id, b3Body_GetAngularVelocity(b->id));
    return b3LengthSquared(linear) <= 1e18f &&
           b3LengthSquared(b3MulAdd(linear, 1.0f / m.mass, b->force)) <= 1e18f && safe_spin(i, angular) &&
           safe_spin(i, b3Add(angular, b3MulMV(inv, localTorque)));
}

int32_t b3u_body_set_mass_data(uint64_t h, const B3uMassData* data) {
    Body* b = find_body(h);
    if (!b || b->type != B3U_DYNAMIC || !data) {
        return 0;
    }
    // S I S reflects just the xz and yz terms.
    B3uVec3 d = data->diagonal, o = data->off_diagonal;
    b3Matrix3 inertia = {{d.x, o.x, -o.y}, {o.x, d.y, -o.z}, {-o.y, -o.z, d.z}};
    b3MassData mass = {data->mass, polar(data->center), inertia};
    if (!valid_mass(b, mass)) {
        return 0;
    }
    b3Body_SetAwake(b->id, true);
    b3Body_SetMassData(b->id, mass);
    return 1;
}
