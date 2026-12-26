#include "fixture.hpp"
#include <array>
#include <cstring>
#include <inttypes.h>

struct Bridge {
    uint64_t planks[4], welds[4];
};

// Four 1 m planks on a cantilever. Join the adjacent end faces.
static Bridge bridge(uint32_t w, float threshold) {
    Bridge b{};
    auto previous = box(w, {-1, 3, 0}, {.5f, .1f, .5f}, B3U_STATIC);
    for (int i = 0; i < 4; i++) {
        auto plank = body(w, {float(i), 3, 0});
        auto wood = shape();
        wood.half_extents = {.5f, .1f, .5f};
        wood.density = 25;
        CHECK(b3u_body_add_shape(plank, &wood));
        B3uJointDesc d{};
        d.type = B3U_WELD;
        d.body_a = previous;
        d.body_b = plank;
        d.frame_a.position.x = .5f;
        d.frame_b.position.x = -.5f;
        d.max_force = i == 2 ? threshold : 0;
        b.welds[i] = b3u_joint_create(w, &d);
        CHECK(b.welds[i]);
        previous = b.planks[i] = plank;
    }
    return b;
}

static void determinism() {
    auto a = world(), b = world();
    for (auto w : {a, b}) {
        floor_box(w);
        bridge(w, 0);
        for (int i = 0; i < 100; i++) {
            float x = 1.01f * (i % 5) - 2 + .013f * (i % 7);
            float z = 1.01f * ((i / 5) % 4) - 1.5f;
            box(w, {x, 4.1f + 1.02f * (i / 20), z}, {.5f, .5f, .5f});
        }
    }
    std::array<B3uBodyState, 104> x{}, y{};
    for (int i = 0; i < 600; i++) {
        if (i == 90 || i == 260 || i == 450) {
            for (auto w : {a, b}) {
                CHECK(b3u_world_explode(w, {1, 1, 0}, 5, 5));
            }
        }
        CHECK(b3u_world_step_and_read_states(a, dt, 4, x.data(), 104) == 104);
        step(b);
        CHECK(b3u_world_read_states(b, y.data(), 104) == 104);
        for (size_t k = 0; k < x.size(); k++) {
            validate(x[k]);
            CHECK(x[k].handle != y[k].handle);
            CHECK(std::memcmp(&x[k].pose, &y[k].pose, sizeof(B3uPose)) == 0);
            CHECK(std::memcmp(&x[k].linear_velocity, &y[k].linear_velocity, sizeof(B3uVec3)) == 0);
            CHECK(std::memcmp(&x[k].angular_velocity, &y[k].angular_velocity, sizeof(B3uVec3)) == 0);
        }
    }
    uint64_t hash = 14695981039346656037ULL;
    for (const auto& s : x) {
        const auto* p = reinterpret_cast<const unsigned char*>(&s);
        for (int i = 8; i < 60; i++) {
            hash = (hash ^ p[i]) * 1099511628211ULL;
        }
    }
    CHECK(!stats(a).sanitized_bodies && !stats(b).sanitized_bodies && stats(a).events_written > 100);
    CHECK(b3u_world_destroy(a) && b3u_world_destroy(b));
    std::printf("T1 600 x 104 identical pose/velocity records, final FNV-1a %016" PRIx64 "\n", hash);
    CHECK(hash == UINT64_C(0x80e4316b5470c9a6)); // v0.1.0 desktop replay
}

static void abuse() {
    auto w = world({}, 4);
    auto anchor = body(w, {}, B3U_STATIC);
    auto h = box(w, {}, {.25f, .25f, .25f});
    auto capsule = shape(B3U_CAPSULE);
    capsule.local_pose.position = {.25f, 0, 0};
    CHECK(b3u_body_add_shape(h, &capsule));
    B3uJointDesc joint{};
    joint.body_a = anchor;
    joint.body_b = h;
    joint.type = B3U_SPHERICAL;
    joint.limit_twist = 1;
    joint.twist_min = -3.15f;
    joint.twist_max = 3.15f;
    auto j = b3u_joint_create(w, &joint);
    CHECK(j);
    CHECK(!b3u_body_is_alive(j) && !b3u_joint_is_alive(h));
    for (int i = 0; i < 300; i++) {
        // Exact singular swing, pure 180-degree twist, then recovery.
        B3uQuat q = i % 3 == 0 ? B3uQuat{1, 0, 0, 0} : i % 3 == 1 ? B3uQuat{0, 0, 1, 0} : B3uQuat{0, 0, 0, 1};
        CHECK(b3u_body_place(h, {{}, q}));
        CHECK(b3u_body_set_velocity(h, {}, {1, 0, 30}));
        step(w);
        state(h);
        B3uJointLoad l{};
        CHECK(b3u_joint_get_load(j, &l) && finite_vector(l.force) && finite_vector(l.torque));
    }
    CHECK(stats(w).guarded_twists == 100);
    CHECK(b3u_body_destroy(h) && !b3u_joint_is_alive(j) && !b3u_joint_destroy(j));
    CHECK(!b3u_body_place(h, {}) && !b3u_body_destroy(h) && !b3u_body_is_alive(UINT64_MAX));
    auto projectile = body(w, {0, 3, 0}, B3U_DYNAMIC, true);
    auto sphere = shape(B3U_SPHERE);
    sphere.radius = .125f;
    CHECK(b3u_body_add_shape(projectile, &sphere) && b3u_body_add_shape(projectile, &capsule));
    floor_box(w);
    for (int i = 0; i < 100; i++) {
        CHECK(b3u_body_place(projectile, {{0, 3, 0}, {}}));
        CHECK(b3u_body_set_velocity(projectile, {0, -300, 0}, {3, 10, 1}));
        step(w, 3);
        CHECK(state(projectile).pose.position.y > -.5f);
    }
    for (int i = 0; i < 2000; i++) {
        auto tmp = box(w, {1, 1, 2}, {.1f, .1f, .1f});
        CHECK(!b3u_body_is_alive(h));
        CHECK(!b3u_body_add_impulse(h, {1, 2, 3}));
        joint.body_b = tmp;
        joint.type = i % 6;
        joint.length = 2;
        auto current = b3u_joint_create(w, &joint);
        CHECK(current && !b3u_joint_is_alive(j));
        if (i < 6 || i % 20 == 0) {
            step(w);
            state(tmp);
        }
        if (i % 2) {
            CHECK(b3u_joint_destroy(current));
        }
        CHECK(b3u_body_destroy(tmp) && !b3u_joint_is_alive(current));
        h = tmp;
        j = current;
    }
    CHECK(!b3u_body_set_velocity(projectile, {NAN, 0, 0}, {}) && !b3u_world_step(w, INFINITY, 1));
    CHECK(stats(w).sanitized_bodies == 0 && stats(w).worker_count == 4);
    CHECK(b3u_world_destroy(w));
    auto fresh = world(gravity, 1, 0, true);
    auto sleeper = box(fresh, {0, .5f, 0}, {.5f, .5f, .5f});
    floor_box(fresh);
    CHECK(!b3u_world_destroy(w) && !b3u_body_is_alive(anchor) && !b3u_body_is_alive(projectile));
    step(fresh, 150);
    CHECK(!state(sleeper).awake);
    for (int i = 0; i < 30; i++) {
        CHECK(b3u_body_set_kinematic(sleeper, 1));
        CHECK(b3u_body_move_to(sleeper, {{0, 1, 0}, {}}, dt));
        step(fresh);
        CHECK(std::abs(state(sleeper).pose.position.y - 1) < .001f);
        CHECK(b3u_body_set_kinematic(sleeper, 0));
        CHECK(b3u_body_add_impulse(sleeper, {0, 1, 0}));
        step(fresh);
        CHECK(state(sleeper).linear_velocity.y > 0);
    }
    CHECK(!stats(fresh).sanitized_bodies && b3u_world_destroy(fresh));
    std::puts("T2 100 singular swings, twists, impacts, 2000 stale handles, sleeping type transitions");
}

static void breakable() {
    auto w = world();
    Bridge b = bridge(w, 340);
    uint64_t broken[4]{};
    // Equivalent weight of a 10 kg puppet at the free end.
    for (int i = 0; i < 180; i++) {
        CHECK(b3u_body_add_force(b.planks[3], {0, -98.1f * (i < 60 ? (i + 1) / 60.f : 1), 0}));
        step(w);
        CHECK(b3u_world_read_broken_joints(w, broken, 4) == 0);
    }
    B3uJointLoad load{};
    CHECK(b3u_joint_get_load(b.welds[2], &load));
    CHECK(std::abs(load.force.y) > 175 && std::abs(load.force.y) < 215);
    CHECK(state(b.planks[3]).pose.position.y > 2.5f);
    for (int i = 0; i < 60 && b3u_joint_is_alive(b.welds[2]); i++) {
        CHECK(b3u_body_add_force(b.planks[3], {0, -392.4f, 0}));
        step(w);
    }
    CHECK(b3u_world_read_broken_joints(w, broken, 4) == 1 && broken[0] == b.welds[2]);
    CHECK(!b3u_world_read_broken_joints(w, broken, 4) && !b3u_joint_is_alive(b.welds[2]));
    CHECK(stats(w).joints == 3 && b3u_world_destroy(w));
    std::printf("T3 1x reaction %.3f N, 4x broke only weld 3\n", std::abs(load.force.y));

    // Isolate torque failure and verify FIFO overrun/reuse with one joint slot.
    B3uWorldDesc desc{};
    desc.body_capacity = 2;
    desc.joint_capacity = 1;
    w = b3u_world_create(&desc);
    auto anchor = body(w, {}, B3U_STATIC);
    auto shaft = box(w, {}, {.5f, .5f, .5f});
    B3uBodyDesc invalid{};
    CHECK(!b3u_body_create(w, &invalid));
    B3uJointDesc d{};
    d.body_a = anchor;
    d.body_b = shaft;
    d.type = B3U_WELD;
    d.max_torque = 1;
    uint64_t last = 0;
    for (int i = 0; i < 2; i++) {
        auto j = b3u_joint_create(w, &d);
        CHECK(j && j != last && !b3u_joint_create(w, &d));
        CHECK(b3u_body_add_torque(shaft, {0, 0, 100}));
        step(w);
        CHECK(!b3u_joint_is_alive(j));
        last = j;
    }
    CHECK(stats(w).dropped_breaks == 1);
    CHECK(b3u_world_read_broken_joints(w, broken, 1) == 1 && broken[0] == last);
    CHECK(b3u_world_destroy(w));
}

static void coordinates() {
    auto w = world({});
    auto h = box(w, {}, {.5f, .5f, .5f});
    CHECK(b3u_body_add_torque(h, {1, 2, -3}));
    step(w);
    auto s = state(h);
    CHECK(s.angular_velocity.x > 0 && s.angular_velocity.y > 0 && s.angular_velocity.z < 0);
    CHECK(s.pose.rotation.x > 0 && s.pose.rotation.y > 0 && s.pose.rotation.z < 0);
    CHECK(b3u_body_place(h, {}));
    CHECK(b3u_body_set_velocity(h, {0, 0, 2}, {0, 1.5707963f, 0}));
    step(w, 60);
    s = state(h);
    CHECK(std::abs(s.pose.position.z - 2) < .001f && std::abs(s.pose.rotation.y - .707107f) < .001f);
    // +90 degrees about Unity Y rotates local forward (+Z) to world +X.
    auto offset = shape(B3U_SPHERE);
    offset.local_pose.position.z = 2;
    offset.layer_bits = 16;
    CHECK(b3u_body_add_shape(h, &offset));
    B3uHit hit{};
    CHECK(b3u_world_raycast(w, {4, 0, 2}, {-4, 0, 0}, 16, &hit) && std::abs(hit.point.x - 2.5f) < .01f);
    CHECK(b3u_world_destroy(w));
}

static void geometry() {
    coordinates();
    auto w = world();
    floor_box(w);
    auto c = body(w, {0, .51f, 0});
    auto cylinder = shape(B3U_CYLINDER);
    cylinder.local_pose.rotation = {0, 0, .70710678f, .70710678f};
    CHECK(b3u_body_add_shape(c, &cylinder));
    CHECK(b3u_body_set_velocity(c, {0, 0, 4}, {8, 0, 0}));
    for (int i = 0; i < 120; i++) {
        step(w);
        auto s = state(c);
        CHECK(s.pose.position.y > .45f && s.pose.position.y < .57f);
    }
    CHECK(state(c).pose.position.z > 4);
    auto a = body(w, {0, 3, 4}, B3U_STATIC), b = body(w, {0, 3, 7}, B3U_STATIC);
    auto d = shape();
    d.layer_bits = 2;
    d.material_tag = 54321;
    CHECK(b3u_body_add_shape(a, &d));
    d.layer_bits = 4;
    CHECK(b3u_body_add_shape(b, &d));
    B3uVec3 origin{0, 3, 0}, translation{0, 0, 10};
    B3uHit hits[4]{};
    CHECK(b3u_world_raycast(w, origin, translation, 6, hits) && hits[0].body == a);
    CHECK(hits[0].normal.z < -.99f && std::abs(hits[0].point.z - 3.5f) < .001f);
    CHECK(b3u_world_raycast_all(w, origin, translation, 6, hits, 4) == 2);
    CHECK(hits[0].body == a && hits[1].body == b && hits[0].material_tag == 54321);
    CHECK(b3u_world_raycast_all(w, origin, translation, 4, hits, 4) == 1 && hits[0].body == b);
    CHECK(b3u_world_sweep_all(w, origin, origin, .25f, translation, 6, hits, 4) == 2);
    CHECK(hits[0].normal.z < -.99f && std::abs(hits[0].fraction - .325f) < .002f);
    CHECK(b3u_world_sweep_all(w, origin, {0, 4, 0}, .25f, translation, 4, hits, 4) == 1);
    CHECK(hits[0].body == b && hits[0].normal.z < -.99f);
    B3uVec3 verts[] = {{-1, 0, -1}, {0, 0, 1}, {1, 0, -1}, {0, 1, 0}};
    int32_t indices[] = {0, 1, 2};
    auto mesh = shape(B3U_MESH);
    mesh.layer_bits = 8;
    mesh.vertices = verts;
    mesh.vertex_count = 3;
    mesh.indices = indices;
    mesh.index_count = 3;
    CHECK(!b3u_body_add_shape(c, &mesh));
    auto m = body(w, {0, 1, 0}, B3U_STATIC);
    CHECK(b3u_body_add_shape(m, &mesh));
    CHECK(b3u_world_raycast(w, {0, 3, 0}, {0, -4, 0}, 8, hits) && hits[0].normal.y > .99f);
    mesh.type = B3U_HULL;
    mesh.vertex_count = 4;
    CHECK(b3u_body_add_shape(a, &mesh));
    CHECK(b3u_body_destroy(m) && b3u_world_destroy(w));
    std::puts("T4 Unity rotations, torque, cylinder roll, filtered rays/sweeps, mesh winding and hull");
}

static void contacts() {
    auto w = world();
    auto ground = body(w, {0, -.5f, 0}, B3U_STATIC), slider = body(w, {0, .5f, 0});
    auto d = shape();
    d.half_extents = {12, .5f, 12};
    d.material_tag = 51;
    CHECK(b3u_body_add_shape(ground, &d));
    d.half_extents = {.5f, .5f, .5f};
    d.material_tag = 60000;
    CHECK(b3u_body_add_shape(slider, &d));
    CHECK(b3u_body_set_velocity(slider, {4, -6, 0}, {}));
    step(w, 40);
    CHECK(b3u_body_destroy(slider));
    step(w);
    B3uContactEvent page[2]{};
    uint64_t cursor = 0;
    int began = 0, stays = 0, ended = 0;
    while (int n = b3u_world_read_contacts(w, &cursor, page, 2)) {
        for (int i = 0; i < n; i++) {
            auto e = page[i];
            bool g = e.body_a == ground;
            CHECK((g ? e.body_b : e.body_a) == slider);
            CHECK((g ? e.material_tag_a : e.material_tag_b) == 51 &&
                  (g ? e.material_tag_b : e.material_tag_a) == 60000);
            CHECK((g ? e.normal.y : -e.normal.y) > .99f && !e.sensor);
            if (e.phase == B3U_BEGAN) {
                CHECK(began == ended);
                began++;
                if (began > 1) {
                    continue;
                }
                CHECK(e.normal_speed >= 6 && e.normal_speed < 8 && std::abs(e.slip_speed - 4) < .01f);
                CHECK(e.impulse > 5 && e.impulse < 9 && std::abs(e.point.y) < .06f);
            } else if (e.phase == B3U_STAYS) {
                stays++;
            } else if (e.phase == B3U_ENDED) {
                ended++;
            }
        }
    }
    CHECK(began >= 1 && stays > 10 && ended == began && cursor == stats(w).events_written);
    uint64_t second = 0;
    CHECK(b3u_world_read_contacts(w, &second, page, 1) == 1 && page[0].phase == B3U_BEGAN);
    CHECK(b3u_world_destroy(w));
    w = world({}, 1, 3);
    auto sensor = body(w, {}, B3U_STATIC);
    d.sensor = 1;
    CHECK(b3u_body_add_shape(sensor, &d));
    auto visitor = box(w, {}, {.2f, .2f, .2f});
    step(w, 5);
    cursor = 0;
    CHECK(b3u_world_read_contacts(w, &cursor, page, 2) == 2 && cursor == 4);
    CHECK(page[0].sensor && page[0].phase == B3U_STAYS && page[0].impulse == 0);
    CHECK(b3u_body_destroy(visitor));
    step(w);
    CHECK(b3u_world_read_contacts(w, &cursor, page, 2) == 2 && page[1].phase == B3U_ENDED);
    CHECK(b3u_world_destroy(w));
    std::puts("T5 impact, slip, impulse, tags, cursor pagination, wraparound and sensor lifecycle");
}

int main() {
    std::setbuf(stdout, nullptr);
    CHECK(b3u_abi_version() == 1);
    for (auto test : {determinism, abuse, breakable, geometry, contacts}) {
        test();
        CHECK(b3u_engine_bytes() == 0);
    }
    std::puts("PASS, zero residual engine bytes after every suite");
}
