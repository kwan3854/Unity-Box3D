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
    if (d->type == B3U_BOX) {
        B3uVec3 e = d->half_extents;
        if (!valid_vector(e) || e.x <= 0 || e.y <= 0 || e.z <= 0) {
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
    if (!isfinite(r) || r <= 0) {
        return b3_nullShapeId;
    }
    if (d->type == B3U_SPHERE) {
        b3Sphere sphere = {t.p, r};
        return b3CreateSphereShape(body, def, &sphere);
    }
    if (!isfinite(h) || h < 0) {
        return b3_nullShapeId;
    }
    if (d->type == B3U_CAPSULE) {
        b3Vec3 axis = b3RotateVector(t.q, (b3Vec3){0, h, 0});
        b3Capsule capsule = {b3Sub(t.p, axis), b3Add(t.p, axis), r};
        return b3CreateCapsuleShape(body, def, &capsule);
    }
    if (d->type == B3U_CYLINDER && h > 0) {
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

int32_t b3u_body_add_shape(uint64_t handle, const B3uShapeDesc* d) {
    Body* b = find_body(handle);
    b3Transform t;
    if (!b || !d || !transform(d->local_pose, &t) || !isfinite(d->friction) || d->friction < 0 ||
        !isfinite(d->density) || d->density < 0 || !isfinite(d->restitution) || d->restitution < 0 ||
        b->world->stats.shapes >= B3_MAX_SHAPES) {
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
    s->id = geometry(s, d, t, &def);
    if (B3_IS_NULL(s->id)) {
        if (s->mesh) {
            b3DestroyMesh(s->mesh);
        }
        free(s);
        return 0;
    }
    s->index = b->shapes ? b->shapes->index + 1 : 0;
    s->next = b->shapes;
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
    if (!valid_vector(b) || !isfinite(radius) || radius <= 0) {
        return 0;
    }
    b3Vec3 points[] = {b3Vec3_zero, b3Sub(polar(b), polar(a))};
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
    if (!s || !isfinite(friction) || friction < 0 || !isfinite(restitution) || restitution < 0) {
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
