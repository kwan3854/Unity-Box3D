#include "internal.h"
#include <float.h>

static b3QueryFilter query_filter(uint64_t mask) {
    b3QueryFilter f = b3DefaultQueryFilter();
    f.categoryBits = UINT64_MAX;
    f.maskBits = mask;
    return f;
}

static B3uOverlap describe(const Shape* s) {
    return (B3uOverlap){s->body->handle, s->index, s->tag, s->sensor};
}

typedef struct {
    B3uOverlap* hits;
    int count, capacity;
    uint64_t ignore;
} Overlaps;

static bool on_overlap(b3ShapeId id, void* context) {
    Overlaps* r = context;
    const Shape* s = b3Shape_GetUserData(id);
    // Box3D can start another tree even after a callback returned false.
    if (r->count < r->capacity && s->body->handle != r->ignore) {
        r->hits[r->count++] = describe(s);
    }
    return r->count < r->capacity;
}

int32_t b3u_world_overlap_aabb(uint32_t h, B3uVec3 min, B3uVec3 max, uint64_t mask, uint64_t ignore,
                               B3uOverlap* hits, int32_t cap) {
    World* w = find_world(h);
    if (!w || !hits || cap < 1 || !mask || !valid_vector(min) || !valid_vector(max) || min.x > max.x ||
        min.y > max.y || min.z > max.z) {
        return 0;
    }
    b3AABB bounds = {{min.x, min.y, -max.z}, {max.x, max.y, -min.z}};
    Overlaps r = {hits, 0, cap, ignore};
    b3World_OverlapAABB(w->id, bounds, query_filter(mask), on_overlap, &r);
    return r.count;
}

static int overlap(uint32_t h, b3Vec3 origin, b3ShapeProxy proxy, uint64_t mask, uint64_t ignore, B3uOverlap* hits,
                   int cap) {
    World* w = find_world(h);
    if (!w || !hits || cap < 1 || !mask) {
        return 0;
    }
    Overlaps r = {hits, 0, cap, ignore};
    b3World_OverlapShape(w->id, origin, &proxy, query_filter(mask), on_overlap, &r);
    return r.count;
}

int32_t b3u_world_overlap_capsule(uint32_t h, B3uVec3 a, B3uVec3 b, float radius, uint64_t mask, uint64_t ignore,
                                  B3uOverlap* hits, int32_t cap) {
    if (!valid_vector(a) || !valid_vector(b) || !valid_radius(radius)) {
        return 0;
    }
    b3Vec3 points[] = {b3Vec3_zero, b3Sub(polar(b), polar(a))};
    float length2 = b3LengthSquared(points[1]);
    if (!isfinite(length2)) {
        return 0;
    }
    b3ShapeProxy proxy = {points, length2 > 0 ? 2 : 1, radius};
    return overlap(h, polar(a), proxy, mask, ignore, hits, cap);
}

int32_t b3u_world_overlap_sphere(uint32_t h, B3uVec3 center, float radius, uint64_t mask, uint64_t ignore,
                                 B3uOverlap* hits, int32_t cap) {
    return b3u_world_overlap_capsule(h, center, center, radius, mask, ignore, hits, cap);
}

int32_t b3u_world_overlap_box(uint32_t h, B3uPose pose, B3uVec3 e, uint64_t mask, uint64_t ignore,
                              B3uOverlap* hits, int32_t cap) {
    b3Transform t;
    if (!transform(pose, &t) || !valid_vector(e) || e.x <= 0 || e.y <= 0 || e.z <= 0) {
        return 0;
    }
    b3Vec3 points[8];
    for (int i = 0; i < 8; i++) {
        b3Vec3 v = {i & 1 ? e.x : -e.x, i & 2 ? e.y : -e.y, i & 4 ? e.z : -e.z};
        points[i] = b3RotateVector(t.q, v);
    }
    b3ShapeProxy proxy = {points, 8, 0};
    return overlap(h, t.p, proxy, mask, ignore, hits, cap);
}

static bool capsule(const B3uMover* m, b3Capsule* out) {
    if (!m || !valid_vector(m->origin) || !valid_vector(m->a) || !valid_vector(m->b) || !valid_radius(m->radius) ||
        !finite_norm(b3Sub(polar(m->a), polar(m->b)))) {
        return false;
    }
    *out = (b3Capsule){polar(m->a), polar(m->b), m->radius};
    return true;
}

static bool mover_filter(b3ShapeId id, void* context) {
    const Shape* s = b3Shape_GetUserData(id);
    return !s->sensor && s->body->handle != *(const uint64_t*)context;
}

float b3u_world_cast_mover(uint32_t h, const B3uMover* m, B3uVec3 delta, uint64_t mask, uint64_t ignore) {
    World* w = find_world(h);
    b3Capsule c;
    if (!w || !capsule(m, &c) || !valid_vector(delta)) {
        return -1;
    }
    if (!mask || b3LengthSquared(polar(delta)) == 0) {
        return 1;
    }
    float fraction =
        b3World_CastMover(w->id, polar(m->origin), &c, polar(delta), query_filter(mask), mover_filter, &ignore);
    return fraction >= 0 && fraction <= 1 ? fraction : -1;
}

typedef struct {
    B3uMoverPlane* planes;
    int count, capacity;
    uint64_t ignore;
} Planes;

static bool on_planes(b3ShapeId id, const b3PlaneResult* results, int n, void* context) {
    Planes* r = context;
    const Shape* s = b3Shape_GetUserData(id);
    if (s->sensor || s->body->handle == r->ignore) {
        return true;
    }
    for (int i = 0; i < n && r->count < r->capacity; i++) {
        const b3PlaneResult* p = results + i;
        if (!b3IsValidPlane(p->plane) || !finite_norm(p->point) || !(fabsf(p->plane.offset) <= B3_HUGE)) {
            continue;
        }
        r->planes[r->count++] =
            (B3uMoverPlane){describe(s), unity(p->plane.normal), unity(p->point), p->plane.offset, FLT_MAX, 0,
                            1,           p->triangleIndex,       p->childIndex,   p->materialIndex};
    }
    return r->count < r->capacity;
}

int32_t b3u_world_collide_mover(uint32_t h, const B3uMover* m, uint64_t mask, uint64_t ignore,
                                B3uMoverPlane* planes, int32_t cap) {
    World* w = find_world(h);
    b3Capsule c;
    if (!w || !planes || cap < 1 || !mask || !capsule(m, &c)) {
        return 0;
    }
    Planes r = {planes, 0, cap, ignore};
    b3World_CollideMover(w->id, polar(m->origin), &c, query_filter(mask), on_planes, &r);
    return r.count;
}

// Keep the upstream bool and plane layout out of the ABI. A bounded stack buffer avoids
// aliasing caller memory and allows the pure solver to run without a live world.
static bool unpack_planes(const B3uMoverPlane* in, int n, b3CollisionPlane* out, bool clip) {
    if (n < 0 || n > B3U_MAX_MOVER_PLANES || (n && !in)) {
        return false;
    }
    for (int i = 0; i < n; i++) {
        const B3uMoverPlane* p = in + i;
        b3Plane plane = {polar(p->normal), p->offset};
        if (!b3IsValidPlane(plane) || !(fabsf(p->offset) <= B3_HUGE) || !isfinite(p->push_limit) ||
            p->push_limit < 0 || (clip && (!isfinite(p->push) || p->push < 0))) {
            return false;
        }
        out[i] = (b3CollisionPlane){plane, p->push_limit, clip ? p->push : 0, p->clip_velocity != 0};
    }
    return true;
}

int32_t b3u_solve_planes(B3uVec3 target, B3uMoverPlane* planes, int32_t count, B3uPlaneResult* result) {
    b3CollisionPlane scratch[B3U_MAX_MOVER_PLANES];
    if (!result || !valid_vector(target) || !unpack_planes(planes, count, scratch, false)) {
        return 0;
    }
    b3PlaneSolverResult r = b3SolvePlanes(polar(target), scratch, count);
    if (!finite_norm(r.delta)) {
        return 0;
    }
    for (int i = 0; i < count; i++) {
        if (!isfinite(scratch[i].push) || scratch[i].push < 0) {
            return 0;
        }
    }
    for (int i = 0; i < count; i++) {
        planes[i].push = scratch[i].push;
    }
    *result = (B3uPlaneResult){unity(r.delta), r.iterationCount};
    return 1;
}

int32_t b3u_clip_vector(B3uVec3 v, const B3uMoverPlane* planes, int32_t count, B3uVec3* result) {
    b3CollisionPlane scratch[B3U_MAX_MOVER_PLANES];
    if (!result || !valid_vector(v) || !unpack_planes(planes, count, scratch, true)) {
        return 0;
    }
    b3Vec3 clipped = b3ClipVector(polar(v), scratch, count);
    if (!finite_norm(clipped)) {
        return 0;
    }
    *result = unity(clipped);
    return 1;
}
