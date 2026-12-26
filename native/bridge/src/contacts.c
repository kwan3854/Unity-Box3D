#include "internal.h"

static void publish(World* w, B3uContactEvent event) {
    event.step = w->stats.steps;
    w->events[w->stats.events_written++ % w->event_cap] = event;
}

// Store value snapshots only. An Ended event is still safe after either body is destroyed.
static void track(World* w, const Shape* a, const Shape* b, B3uContactEvent event) {
    if (w->current.count == w->pair_cap) {
        w->stats.dropped_pairs++;
        return;
    }
    uint64_t x = b3StoreShapeId(a->id), y = b3StoreShapeId(b->id);
    uint64_t hash = x * 0x9e3779b97f4a7c15ULL + y * 0x85ebca77c2b2ae63ULL;
    int bucket = (int)((hash >> 32) % w->pair_cap);
    event.body_a = a->body->handle;
    event.body_b = b->body->handle;
    event.material_tag_a = a->tag;
    event.material_tag_b = b->tag;
    event.phase = B3U_BEGAN;
    for (int k = w->previous.buckets[bucket]; k;) {
        Pair* p = &w->previous.pairs[k - 1];
        if (p->a == x && p->b == y && p->event.body_a == event.body_a && p->event.body_b == event.body_b) {
            event.phase = B3U_STAYS;
            p->seen = true;
            break;
        }
        k = p->next;
    }
    w->current.pairs[w->current.count++] = (Pair){x, y, event, w->current.buckets[bucket], false};
    w->current.buckets[bucket] = w->current.count;
    publish(w, event);
}

static b3Vec3 velocity(const Body* b, b3Vec3 offset) {
    return b3Add(b->linear, b3Cross(b->angular, offset));
}

static void physical_contact(World* w, const Body* source, const b3ContactData* data) {
    Shape* a = b3Shape_GetUserData(data->shapeIdA);
    Shape* b = b3Shape_GetUserData(data->shapeIdB);
    // Both bodies list the same contact. Visit it once from the first non-static side.
    if (source != (a->body->type == B3U_STATIC ? b->body : a->body)) {
        return;
    }
    B3uContactEvent event = {0};
    float strongest = -1;
    for (int m = 0; m < data->manifoldCount; m++) {
        const b3Manifold* manifold = data->manifolds + m;
        b3Vec3 normal = manifold->normal;
        for (int i = 0; i < manifold->pointCount; i++) {
            const b3ManifoldPoint* p = manifold->points + i;
            if (!isfinite(p->totalNormalImpulse) || !b3IsValidVec3(normal) || !finite_norm(p->anchorA) ||
                !finite_norm(p->anchorB)) {
                continue;
            }
            event.impulse += p->totalNormalImpulse;
            if (!isfinite(event.impulse)) {
                return;
            }
            if (p->totalNormalImpulse <= strongest) {
                continue;
            }
            strongest = p->totalNormalImpulse;
            // Manifold offsets refer to the centres at the beginning of the step.
            b3Vec3 relative = b3Sub(velocity(b->body, p->anchorB), velocity(a->body, p->anchorA));
            float vn = b3Dot(relative, normal);
            if (!finite_norm(relative) || !isfinite(vn)) {
                return;
            }
            event.normal = unity(normal);
            event.point = unity(b3Add(a->body->center, p->anchorA));
            event.normal_speed = b3MaxFloat(0, -vn);
            event.slip_speed = b3Length(b3MulSub(relative, vn, normal));
        }
    }
    // Sleeping contacts retain their last solver impulse. Do not emit it every frame.
    if (!a->body->was_awake && !b->body->was_awake && !b3Body_IsAwake(a->body->id) &&
        !b3Body_IsAwake(b->body->id)) {
        event.impulse = 0;
    }
    if (strongest >= 0 && finite_norm(polar(event.point)) && isfinite(event.slip_speed)) {
        track(w, a, b, event);
    }
}

void record_contacts(World* w) {
    w->current.count = 0;
    memset(w->current.buckets, 0, (size_t)w->pair_cap * sizeof(int));
    for (int i = 0; i < w->body_end; i++) {
        Body* b = w->bodies + i;
        if (!b->handle) {
            continue;
        }
        if (b->type != B3U_STATIC) {
            int n = b3Body_GetContactData(b->id, w->contacts, w->scratch_cap);
            if (n < w->scratch_cap) {
                for (int k = 0; k < n; k++) {
                    physical_contact(w, b, w->contacts + k);
                }
            } else {
                // A compound may touch more pairs than there are shapes. Each individual
                // shape can touch at most one pair per other shape.
                for (Shape* s = b->shapes; s; s = s->next) {
                    n = b3Shape_GetContactData(s->id, w->contacts, w->scratch_cap);
                    for (int k = 0; k < n; k++) {
                        physical_contact(w, b, w->contacts + k);
                    }
                }
            }
        }
        for (Shape* s = b->shapes; s; s = s->next) {
            if (!s->sensor) {
                continue;
            }
            int n = b3Shape_GetSensorData(s->id, w->visitors, w->scratch_cap);
            for (int k = 0; k < n; k++) {
                b3ShapeId id = w->visitors[k];
                if (!b3Shape_IsValid(id)) {
                    continue;
                }
                Shape* visitor = b3Shape_GetUserData(id);
                // Mesh shapes cannot be visitors. Only two convex sensors report both directions.
                bool bidirectional = visitor->sensor && !s->mesh && !visitor->mesh;
                if ((bidirectional && b3StoreShapeId(s->id) > b3StoreShapeId(id)) ||
                    pair_ignored(b, visitor->body)) {
                    continue;
                }
                B3uContactEvent event = {0};
                event.sensor = 1;
                track(w, s, visitor, event);
            }
        }
    }
    for (int i = 0; i < w->previous.count; i++) {
        Pair* p = w->previous.pairs + i;
        if (!p->seen) {
            p->event.phase = B3U_ENDED;
            p->event.normal_speed = p->event.slip_speed = p->event.impulse = 0;
            publish(w, p->event);
        }
    }
    w->stats.touching_pairs = w->current.count;
    PairSet temp = w->previous;
    w->previous = w->current;
    w->current = temp;
}

static int32_t read_events(uint32_t h, uint64_t* cursor, B3uContactEvent* out, int32_t cap, bool sensors_only) {
    World* w = find_world(h);
    if (!w || !cursor || !out || cap <= 0) {
        return 0;
    }
    uint64_t end = w->stats.events_written, size = (uint64_t)w->event_cap;
    uint64_t start = end > size ? end - size : 0;
    if (*cursor < start) {
        *cursor = start;
    }
    int n = 0;
    while (n < cap && *cursor < end) {
        const B3uContactEvent* event = &w->events[(*cursor)++ % size];
        if (!sensors_only || event->sensor) {
            out[n++] = *event;
        }
    }
    return n;
}

int32_t b3u_world_read_contacts(uint32_t h, uint64_t* cursor, B3uContactEvent* out, int32_t cap) {
    return read_events(h, cursor, out, cap, false);
}

int32_t b3u_world_read_sensors(uint32_t h, uint64_t* cursor, B3uContactEvent* out, int32_t cap) {
    return read_events(h, cursor, out, cap, true);
}
