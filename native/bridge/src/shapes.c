#include "internal.h"

void free_shapes(Body* b) {
    while (b->shapes) {
        Shape* s = b->shapes;
        b->shapes = s->next;
        if (s->mesh) {
            b3DestroyMesh(s->mesh);
        }
        free(s);
        b->world->stats.shapes--;
    }
}

static b3ShapeId geometry(Shape* s, const B3uShapeDesc* d, b3Transform t, const b3ShapeDef* def) {
    b3BodyId body = s->body->id;
    b3Vec3 position = b3Body_GetPosition(body);
    if (d->type == B3U_BOX) {
        B3uVec3 e = d->half_extents;
        if (!valid_radius(e.x) || !valid_radius(e.y) || !valid_radius(e.z)) {
            return b3_nullShapeId;
        }
        s->reach = b3Length(t.p) + b3Length(polar(e));
        if (!fits_world(position, s->reach)) {
            return b3_nullShapeId;
        }
        b3BoxHull box = b3MakeTransformedBoxHull(e.x, e.y, e.z, t);
        return b3CreateHullShape(body, def, &box.base);
    }
    if (d->type == B3U_HULL || d->type == B3U_MESH) {
        int n = d->vertex_count;
        bool mesh = d->type == B3U_MESH;
        if (!d->vertices || n < (mesh ? 3 : 4) || n > (mesh ? 1048576 : 65536)) {
            return b3_nullShapeId;
        }
        if (mesh) {
            if (s->body->type != B3U_STATIC || !d->indices || d->index_count < 3 || d->index_count > 6291456 ||
                d->index_count % 3) {
                return b3_nullShapeId;
            }
            for (int i = 0; i < d->index_count; i++) {
                if (d->indices[i] < 0 || d->indices[i] >= n) {
                    return b3_nullShapeId;
                }
            }
        }
        b3Vec3* points = malloc((size_t)n * sizeof(*points));
        if (!points) {
            return b3_nullShapeId;
        }
        for (int i = 0; i < n; i++) {
            if (!valid_vector(d->vertices[i])) {
                free(points);
                return b3_nullShapeId;
            }
            points[i] = b3TransformPoint(t, polar(d->vertices[i]));
            s->reach = b3MaxFloat(s->reach, b3Length(points[i]));
            if (!fits_world(position, s->reach)) {
                free(points);
                return b3_nullShapeId;
            }
        }
        b3ShapeId id = b3_nullShapeId;
        if (mesh) {
            // Reflection reverses triangle orientation. The builder clones both arrays,
            // but the resulting mesh data must outlive the attached shape.
            b3MeshDef m = {0};
            m.vertices = points;
            m.vertexCount = n;
            m.indices = (int32_t*)d->indices;
            m.triangleCount = d->index_count / 3;
            m.clockWiseWinding = true;
            m.identifyEdges = true;
            s->mesh = b3CreateMesh(&m, NULL, 0);
            if (s->mesh) {
                id = b3CreateMeshShape(body, def, s->mesh, b3Vec3_one);
            }
        } else {
            b3HullData* hull = b3CreateHull(points, n, B3_MAX_HULL_VERTICES);
            if (hull) {
                id = b3CreateHullShape(body, def, hull);
                b3DestroyHull(hull);
            }
        }
        free(points);
        return id;
    }
    float r = d->radius, h = d->half_height;
    if (!valid_radius(r)) {
        return b3_nullShapeId;
    }
    s->reach = b3Length(t.p) + r;
    if (d->type == B3U_SPHERE) {
        if (!fits_world(position, s->reach)) {
            return b3_nullShapeId;
        }
        b3Sphere sphere = {t.p, r};
        return b3CreateSphereShape(body, def, &sphere);
    }
    // A cylinder's radius is its apothem. Allow for the polygon corners.
    s->reach += h + (d->type == B3U_CYLINDER ? .04f * r : 0);
    if (!isfinite(h) || h < 0 || !fits_world(position, s->reach)) {
        return b3_nullShapeId;
    }
    if (d->type == B3U_CAPSULE) {
        b3Vec3 axis = b3RotateVector(t.q, (b3Vec3){0, h, 0});
        b3Capsule capsule = {b3Sub(t.p, axis), b3Add(t.p, axis), r};
        return b3CreateCapsuleShape(body, def, &capsule);
    }
    if (d->type == B3U_CYLINDER && valid_radius(h)) {
        // Compute the hull at unit scale so the bevel/merge tolerance doesn't eat thin faces.
        b3HullData* unit = b3CreateCylinder(2, 1, -1, 12);
        if (!unit) {
            return b3_nullShapeId;
        }
        b3ShapeId id = b3CreateTransformedHullShape(body, def, unit, t, (b3Vec3){r, h, r});
        b3DestroyHull(unit);
        return id;
    }
    return b3_nullShapeId;
}

// Reserve for every potential visitor, including excluded and duplicate pairs.
// Retain capacity through churn. No contact or sensor allocation during a step.
static bool reserve_scratch(World* w, int needed) {
    if (needed <= w->scratch_cap) {
        return true;
    }
    int cap = w->scratch_cap * 2;
    b3ShapeId* visitors = realloc(w->visitors, (size_t)cap * sizeof(*visitors));
    if (!visitors) {
        return false;
    }
    w->visitors = visitors;
    b3ContactData* contacts = realloc(w->contacts, (size_t)cap * sizeof(*contacts));
    if (!contacts) {
        return false;
    }
    w->contacts = contacts;
    w->scratch_cap = cap;
    return true;
}

// Mirror the solver's two passes in newest-first order before it attempts to
// invert the compound tensor. Kinematic bodies can later become dynamic.
static bool valid_compound(Body* b, Shape* head) {
    b3MassData sum = {0};
    for (Shape* s = head; s; s = s->next) {
        if (b3Shape_GetDensity(s->id) == 0) {
            continue;
        }
        b3MassData m = b3Shape_ComputeMassData(s->id);
        if (!(m.mass > 0) || !isfinite(m.mass)) {
            return false;
        }
        sum.mass += m.mass;
        sum.center = b3MulAdd(sum.center, m.mass, m.center);
    }
    if (sum.mass == 0) {
        return true; // Zero-density shapes supply no mass.
    }
    sum.center = b3MulSV(1.0f / sum.mass, sum.center);
    for (Shape* s = head; s; s = s->next) {
        if (b3Shape_GetDensity(s->id) == 0) {
            continue;
        }
        b3MassData m = b3Shape_ComputeMassData(s->id);
        b3Matrix3 offset = b3Steiner(m.mass, b3Sub(sum.center, m.center));
        sum.inertia = b3AddMM(sum.inertia, b3AddMM(m.inertia, offset));
    }
    return valid_mass(b, sum);
}

int32_t b3u_body_add_shape(uint64_t handle, const B3uShapeDesc* d) {
    Body* b = find_body(handle);
    b3Transform t;
    if (!b || !d || !transform(d->local_pose, &t) || !valid_material(d->friction, d->restitution) ||
        !(d->density >= 0 && d->density <= 1e6f) || b->world->stats.shapes >= B3_MAX_SHAPES ||
        !reserve_scratch(b->world, b->world->stats.shapes + 1)) {
        return 0;
    }
    Shape* s = calloc(1, sizeof(*s));
    if (!s) {
        return 0;
    }
    s->body = b;
    s->sensor = d->sensor != 0;
    s->tag = d->material_tag;
    b3ShapeDef def = b3DefaultShapeDef();
    def.userData = s;
    def.baseMaterial.userMaterialId = s->tag;
    def.baseMaterial.friction = d->friction;
    def.baseMaterial.restitution = d->restitution;
    def.density = d->density;
    def.filter.categoryBits = d->layer_bits;
    def.filter.maskBits = d->mask_bits;
    def.isSensor = s->sensor;
    def.enableSensorEvents = true;
    def.updateBodyMass = b->type == B3U_STATIC;
    s->id = geometry(s, d, t, &def);
    if (B3_IS_NULL(s->id)) {
        if (s->mesh) {
            b3DestroyMesh(s->mesh);
        }
        free(s);
        return 0;
    }
    s->next = b->shapes;
    if (!def.updateBodyMass) {
        if (!valid_compound(b, s)) {
            b3DestroyShape(s->id, false);
            // Clear dirty mass without discarding an existing manual override.
            b3Body_SetMassData(b->id, b3Body_GetMassData(b->id));
            free(s);
            return 0;
        }
        b3Body_ApplyMassFromShapes(b->id);
    }
    s->index = b->shapes ? b->shapes->index + 1 : 0;
    b->reach = b3MaxFloat(b->reach, s->reach);
    b->shapes = s;
    b->world->stats.shapes++;
    return 1;
}

typedef struct {
    B3uHit* hits;
    int count, capacity;
} Results;

// Tree traversal order is unspecified. Insertion keeps the nearest capacity hits.
static float on_hit(b3ShapeId id, b3Pos point, b3Vec3 normal, float fraction, uint64_t tag, int triangle,
                    int child, void* context) {
    (void)triangle;
    (void)child;
    (void)tag;
    Shape* s = b3Shape_GetUserData(id);
    if (!finite_norm(point) || !finite_norm(normal) || !(fraction >= 0 && fraction <= 1)) {
        return 1;
    }
    Results* r = context;
    int i = r->count;
    while (i > 0 && r->hits[i - 1].fraction > fraction) {
        if (i < r->capacity) {
            r->hits[i] = r->hits[i - 1];
        }
        i--;
    }
    if (i < r->capacity) {
        r->hits[i] = (B3uHit){s->body->handle, unity(point), unity(normal), fraction, s->tag, s->sensor};
        if (r->count < r->capacity) {
            r->count++;
        }
    }
    return r->count == r->capacity ? r->hits[r->count - 1].fraction : 1.0f;
}

static int cast(uint32_t h, B3uVec3 origin, B3uVec3 translation, uint64_t mask, const b3ShapeProxy* proxy,
                B3uHit* hits, int cap) {
    World* w = find_world(h);
    if (!w || !hits || cap < 1 || !mask || !valid_vector(origin) || !valid_vector(translation) ||
        b3LengthSquared(polar(translation)) == 0) {
        return 0;
    }
    Results results = {hits, 0, cap};
    b3QueryFilter f = b3DefaultQueryFilter();
    f.categoryBits = UINT64_MAX;
    f.maskBits = mask;
    if (proxy) {
        b3World_CastShape(w->id, polar(origin), proxy, polar(translation), f, on_hit, &results);
    } else {
        b3World_CastRay(w->id, polar(origin), polar(translation), f, on_hit, &results);
    }
    return results.count;
}

int32_t b3u_world_raycast_all(uint32_t h, B3uVec3 origin, B3uVec3 translation, uint64_t mask, B3uHit* hits,
                              int32_t cap) {
    return cast(h, origin, translation, mask, NULL, hits, cap);
}

int32_t b3u_world_raycast(uint32_t h, B3uVec3 origin, B3uVec3 translation, uint64_t mask, B3uHit* hit) {
    return cast(h, origin, translation, mask, NULL, hit, 1);
}

int32_t b3u_world_sweep_all(uint32_t h, B3uVec3 a, B3uVec3 b, float radius, B3uVec3 translation, uint64_t mask,
                            B3uHit* hits, int32_t cap) {
    if (!valid_vector(a) || !valid_vector(b) || !valid_radius(radius)) {
        return 0;
    }
    b3Vec3 points[] = {b3Vec3_zero, b3Sub(polar(b), polar(a))};
    if (!finite_norm(points[1])) {
        return 0;
    }
    b3ShapeProxy proxy = {points, b3LengthSquared(points[1]) > 0 ? 2 : 1, radius};
    return cast(h, a, translation, mask, &proxy, hits, cap);
}

static Shape* find_shape(uint64_t handle, int index) {
    Body* b = find_body(handle);
    Shape* s = b && index >= 0 ? b->shapes : NULL;
    while (s && s->index > index) {
        s = s->next;
    }
    return s && s->index == index ? s : NULL;
}

int32_t b3u_shape_set_material(uint64_t handle, int32_t index, float friction, float restitution, uint16_t tag) {
    Shape* s = find_shape(handle, index);
    if (!s || !valid_material(friction, restitution)) {
        return 0;
    }
    b3SurfaceMaterial m = b3Shape_GetSurfaceMaterial(s->id);
    m.friction = friction;
    m.restitution = restitution;
    m.userMaterialId = tag;
    b3Shape_SetSurfaceMaterial(s->id, m);
    s->tag = tag;
    return 1;
}

int32_t b3u_shape_set_filter(uint64_t handle, int32_t index, uint64_t layer, uint64_t mask) {
    Shape* s = find_shape(handle, index);
    if (!s) {
        return 0;
    }
    b3Filter filter = b3Shape_GetFilter(s->id);
    filter.categoryBits = layer;
    filter.maskBits = mask;
    b3Shape_SetFilter(s->id, filter, true);
    return 1;
}
