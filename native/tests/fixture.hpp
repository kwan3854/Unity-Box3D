#pragma once
#include "box3d_unity.h"
#include <cmath>
#include <cstdio>
#include <cstdlib>
#include <cstdint>

#define CHECK(expr)                                                                                               \
    do {                                                                                                          \
        if (!(expr)) {                                                                                            \
            std::fprintf(stderr, "%s:%d failed: %s\n", __FILE__, __LINE__, #expr);                                \
            std::abort();                                                                                         \
        }                                                                                                         \
    } while (false)

constexpr float dt = 1.f / 60;
constexpr B3uVec3 gravity = {0, -9.81f, 0};

inline uint32_t world(B3uVec3 g = gravity, int workers = 1, int ring = 0, bool sleep = false) {
    B3uWorldDesc d{};
    d.gravity = g;
    d.worker_count = workers;
    d.disable_sleep = !sleep;
    d.event_capacity = ring;
    auto w = b3u_world_create(&d);
    CHECK(w);
    return w;
}

inline B3uWorldStats stats(uint32_t w) {
    B3uWorldStats s{};
    CHECK(b3u_world_get_stats(w, &s));
    return s;
}

inline uint64_t body(uint32_t w, B3uVec3 position, int type = B3U_DYNAMIC, bool bullet = false) {
    B3uBodyDesc d{};
    d.type = type;
    d.pose.position = position;
    d.bullet = bullet;
    auto h = b3u_body_create(w, &d);
    CHECK(h);
    return h;
}

inline B3uShapeDesc shape(int type = B3U_BOX) {
    B3uShapeDesc s{};
    s.type = type;
    s.half_extents = {.5f, .5f, .5f};
    s.radius = s.half_height = .5f;
    s.layer_bits = 1;
    s.mask_bits = UINT64_MAX;
    s.density = 1;
    s.friction = .5f;
    return s;
}

inline uint64_t box(uint32_t w, B3uVec3 p, B3uVec3 ext, int type = B3U_DYNAMIC) {
    auto h = body(w, p, type);
    auto s = shape();
    s.half_extents = ext;
    CHECK(b3u_body_add_shape(h, &s));
    return h;
}

inline uint64_t floor_box(uint32_t w) {
    return box(w, {0, -.5f, 0}, {50, .5f, 50}, B3U_STATIC);
}

inline void step(uint32_t w, int count = 1) {
    for (int i = 0; i < count; i++) {
        CHECK(b3u_world_step(w, dt, 4));
    }
}

inline bool finite_vector(B3uVec3 v) {
    return std::isfinite(v.x) && std::isfinite(v.y) && std::isfinite(v.z);
}

inline void validate(const B3uBodyState& s) {
    CHECK(finite_vector(s.pose.position) && finite_vector(s.linear_velocity) && finite_vector(s.angular_velocity));
    auto q = s.pose.rotation;
    CHECK(std::abs(q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w - 1) < .001f);
}

inline B3uBodyState state(uint64_t h) {
    B3uBodyState s{};
    CHECK(b3u_body_get_state(h, &s));
    validate(s);
    return s;
}
