#include "box3d_unity.h"
#include "layout.h"
#include <float.h>
#include <math.h>
#include <stdio.h>
#include <stdlib.h>

// Stable live bytes alone would miss an allocate/free pair in every tick. Count actual
// allocator calls as well when the Clang address sanitizer runtime is available.
#if defined(__clang__)
#if __has_feature(address_sanitizer) && __has_include(<sanitizer/allocator_interface.h>)
#define COUNT_ALLOCATIONS
#include <sanitizer/allocator_interface.h>
#include <stdatomic.h>
static atomic_uint allocations;

static void on_malloc(const volatile void* ptr, size_t size) {
    (void)ptr;
    (void)size;
    atomic_fetch_add_explicit(&allocations, 1, memory_order_relaxed);
}

static void on_free(const volatile void* ptr) {
    (void)ptr;
}
#endif
#endif

#define CHECK(...)                                                                                                \
    do {                                                                                                          \
        if (!(__VA_ARGS__)) {                                                                                     \
            fprintf(stderr, "%s:%d failed: %s\n", __FILE__, __LINE__, #__VA_ARGS__);                              \
            abort();                                                                                              \
        }                                                                                                         \
    } while (0)
#define V(x, y, z) ((B3uVec3){x, y, z})
#define ZERO V(0, 0, 0)
#define ALL UINT64_MAX

static uint32_t world(float gravity, int event_cap, int joint_cap) {
    B3uWorldDesc d = {0};
    d.gravity.y = gravity;
    d.body_capacity = 16;
    d.joint_capacity = joint_cap;
    d.pair_capacity = 32;
    d.event_capacity = event_cap;
    d.disable_sleep = 1;
    uint32_t w = b3u_world_create(&d);
    CHECK(w);
    return w;
}

static void close_world(uint32_t w) {
    CHECK(b3u_world_destroy(w));
    CHECK(b3u_engine_bytes() == 0);
}

static void step(uint32_t w, int count) {
    for (int i = 0; i < count; ++i) {
        CHECK(b3u_world_step(w, 1.0f / 60, 4));
    }
    B3uWorldStats s;
    CHECK(b3u_world_get_stats(w, &s) && s.sanitized_bodies == 0 && s.dropped_pairs == 0 && s.dropped_breaks == 0);
}

static B3uBodyState state(uint64_t body) {
    B3uBodyState s;
    CHECK(b3u_body_get_state(body, &s));
    return s;
}

static B3uShapeDesc cube(void) {
    B3uShapeDesc d = {0};
    d.half_extents = V(.5f, .5f, .5f);
    d.layer_bits = 1;
    d.mask_bits = ALL;
    d.density = 1;
    d.friction = 1;
    return d;
}

static uint64_t box(uint32_t w, int type, B3uVec3 p, B3uShapeDesc shape) {
    B3uBodyDesc d = {0};
    d.type = type;
    d.pose.position = p;
    uint64_t b = b3u_body_create(w, &d);
    CHECK(b && b3u_body_add_shape(b, &shape));
    return b;
}

static void body_dynamics(void) {
    uint32_t w = world(0, 8, 2);
    uint64_t b = box(w, B3U_DYNAMIC, V(0, 0, 5), cube());
    uint64_t a = box(w, B3U_STATIC, ZERO, cube());
    B3uMassData m;
    CHECK(b3u_body_get_mass_data(b, &m) && fabsf(m.mass - 1) < 1e-5f);
    CHECK(!b3u_body_get_mass_data(a, &m) && !b3u_body_get_mass_data(b, NULL));
    m = (B3uMassData){4, V(0, 0, .25f), V(2, 3, 4), V(.2f, .3f, -.4f)};
    CHECK(b3u_body_set_mass_data(b, &m));
    B3uMassData got;
    CHECK(b3u_body_get_mass_data(b, &got) && got.mass == 4 && got.center.z == .25f);
    CHECK(got.diagonal.y == 3 && got.off_diagonal.x == .2f && got.off_diagonal.y == .3f &&
          got.off_diagonal.z == -.4f);
    m.off_diagonal = ZERO;
    CHECK(b3u_body_set_mass_data(b, &m));
    m.off_diagonal.x = 8;
    CHECK(!b3u_body_set_mass_data(b, &m));
    m.mass = NAN;
    CHECK(!b3u_body_set_mass_data(b, &m) && !b3u_body_set_mass_data(a, &got) && !b3u_body_set_mass_data(b, NULL));
    CHECK(!b3u_body_apply_force_at_point(a, ZERO, ZERO) &&
          !b3u_body_apply_impulse_at_point(b, ZERO, V(NAN, 0, 0)));
    CHECK(!b3u_body_apply_force_at_point(b, V(0, INFINITY, 0), ZERO));
    CHECK(b3u_body_apply_impulse_at_point(b, V(0, 4, 0), V(0, 0, 6.25f)));
    CHECK(fabsf(state(b).linear_velocity.y - 1) < 1e-5f && fabsf(state(b).angular_velocity.x + 2) < 1e-5f);
    CHECK(b3u_body_set_velocity(b, ZERO, ZERO));
    CHECK(b3u_body_apply_force_at_point(b, V(0, 240, 0), V(1, 0, 5.25f)));
    step(w, 1);
    CHECK(fabsf(state(b).linear_velocity.y - 1) < .001f && fabsf(state(b).angular_velocity.z - 1) < .001f);
    CHECK(b3u_body_destroy(b));
    CHECK(!b3u_body_apply_impulse_at_point(b, ZERO, ZERO) && !b3u_body_set_mass_data(b, &got));
    close_world(w);
    puts("Point force and impulse moments, reflected inertia and shifted mass centre");
}

static void constraints(void) {
    uint32_t w = world(0, 8, 2);
    B3uJointDesc d = {0};
    d.body_a = box(w, B3U_STATIC, ZERO, cube());
    d.body_b = box(w, B3U_DYNAMIC, ZERO, cube());
    d.type = B3U_REVOLUTE;
    uint64_t j = b3u_joint_create(w, &d);
    B3uRevoluteSettings s = {0};
    s.enable_limit = s.enable_motor = 1;
    s.lower_angle = -.3f;
    s.upper_angle = .5f;
    s.motor_speed = 2;
    s.max_motor_torque = 20;
    CHECK(j && b3u_joint_set_revolute(j, &s));
    CHECK(!b3u_joint_set_revolute(j, NULL) && !b3u_joint_set_distance_range(j, 0, 2));
    step(w, 6);
    CHECK(state(d.body_b).angular_velocity.z > 1.9f);
    step(w, 60);
    CHECK(fabsf(state(d.body_b).pose.rotation.z - sinf(.25f)) < .01f);
    s.motor_speed = -2;
    CHECK(b3u_joint_set_revolute(j, &s));
    step(w, 60);
    CHECK(fabsf(state(d.body_b).pose.rotation.z - sinf(-.15f)) < .01f);
    s.enable_motor = 0;
    s.enable_spring = 1;
    s.hertz = 4;
    s.damping_ratio = 1;
    s.target_angle = .2f;
    s.max_spring_torque = 40;
    CHECK(b3u_joint_set_revolute(j, &s));
    s.hertz = -1;
    CHECK(!b3u_joint_set_revolute(j, &s));
    step(w, 90);
    CHECK(fabsf(state(d.body_b).pose.rotation.z - sinf(.1f)) < .01f);
    CHECK(b3u_joint_destroy(j) && !b3u_joint_set_revolute(j, &s));

    d.type = B3U_DISTANCE;
    d.length = 3;
    B3uPose p = {0};
    p.position.x = 1;
    CHECK(b3u_body_place(d.body_b, p) && b3u_body_set_velocity(d.body_b, ZERO, ZERO));
    j = b3u_joint_create(w, &d);
    CHECK(j && b3u_joint_set_distance_range(j, 0, 2));
    CHECK(!b3u_joint_set_revolute(j, &s) && !b3u_joint_set_distance_range(j, 3, 2));
    CHECK(!b3u_joint_set_distance_range(j, -1, 2) && !b3u_joint_set_distance_range(j, 0, NAN));
    step(w, 30);
    B3uJointLoad load;
    CHECK(b3u_joint_get_load(j, &load) && fabsf(load.force.x) < 1e-5f &&
          fabsf(state(d.body_b).pose.position.x - 1) < 1e-5f);
    CHECK(b3u_body_set_velocity(d.body_b, V(4, 0, 0), ZERO));
    step(w, 30);
    CHECK(fabsf(state(d.body_b).pose.position.x - 2) < .01f);
    CHECK(b3u_joint_set_distance_range(j, 1, 2) && b3u_body_set_velocity(d.body_b, V(-4, 0, 0), ZERO));
    step(w, 30);
    CHECK(fabsf(state(d.body_b).pose.position.x - 1) < .01f);
    CHECK(b3u_joint_set_distance_range(j, 1.5f, 1.5f));
    step(w, 60);
    CHECK(fabsf(state(d.body_b).pose.position.x - 1.5f) < .01f);
    close_world(w);
    puts("Hinge motor, both stops, spring target, slack rope, lower limit and rod");
}

static void overlaps(void) {
    uint32_t w = world(0, 8, 2);
    B3uShapeDesc s = cube();
    s.half_extents = V(.1f, .1f, .1f);
    uint64_t a = box(w, B3U_STATIC, V(0, 0, 5), s);
    s.layer_bits = 1ULL << 63;
    s.local_pose.position.z = 2;
    s.sensor = 1;
    CHECK(b3u_body_add_shape(a, &s));
    CHECK(b3u_shape_set_material(a, 1, .2f, .5f, 65000));
    CHECK(!b3u_shape_set_material(a, 2, .2f, .5f, 0) && !b3u_shape_set_material(a, 0, NAN, .5f, 0));
    CHECK(!b3u_shape_set_material(a, 0, 0, -.1f, 0) && !b3u_shape_set_filter(a, -1, 1, ALL));
    uint64_t b = box(w, B3U_DYNAMIC, V(0, 0, 7), cube());
    B3uOverlap hits[4] = {0};
    CHECK(b3u_world_overlap_aabb(w, V(-1, -1, 4), V(1, 1, 8), ALL, 0, hits, 4) == 3);
    CHECK(b3u_world_overlap_aabb(w, V(-1, -1, 4), V(1, 1, 8), ALL, a, hits, 4) == 1 && hits[0].body == b);
    CHECK(b3u_world_overlap_sphere(w, V(0, 0, 7), .2f, s.layer_bits, 0, hits, 4) == 1);
    CHECK(hits[0].body == a && hits[0].shape_index == 1 && hits[0].sensor && hits[0].material_tag == 65000);
    CHECK(b3u_world_overlap_capsule(w, V(0, 0, 3), V(0, 0, 8), .2f, 1, b, hits, 4) == 1 &&
          hits[0].shape_index == 0);
    CHECK(!hits[0].sensor && !hits[0].material_tag);
    CHECK(b3u_world_overlap_sphere(w, V(.25f, .25f, 5), .16f, ALL, 0, hits, 4) ==
          0); // AABB overlaps, sphere misses
    B3uPose p = {0};
    p.position.z = 3;
    CHECK(!b3u_world_overlap_box(w, p, V(2.2f, .1f, .1f), ALL, 0, hits, 4));
    p.rotation.y = p.rotation.w = .70710678f;
    CHECK(b3u_world_overlap_box(w, p, V(2.2f, .1f, .1f), ALL, 0, hits, 4) == 1 && hits[0].body == a);
    hits[1].body = 42;
    CHECK(b3u_world_overlap_sphere(w, V(0, 0, 6), 5, ALL, 0, hits, 1) == 1 && hits[1].body == 42);
    CHECK(b3u_shape_set_filter(a, 0, 8, ALL));
    CHECK(b3u_world_overlap_aabb(w, V(-1, -1, 4), V(1, 1, 8), 8, 0, hits, 4) == 1 && hits[0].shape_index == 0);
    CHECK(!b3u_world_overlap_aabb(w, V(0, 0, 2), ZERO, ALL, 0, hits, 4));
    CHECK(!b3u_world_overlap_sphere(w, ZERO, 10, 0, 0, hits, 4) &&
          !b3u_world_overlap_capsule(w, ZERO, ZERO, NAN, ALL, 0, hits, 4));
    CHECK(!b3u_world_overlap_box(w, p, ZERO, ALL, 0, hits, 4) &&
          !b3u_world_overlap_box(w, p, V(5, 5, 5), ALL, 0, NULL, 4));
    CHECK(!b3u_world_overlap_sphere(w, ZERO, 10, ALL, 0, hits, 0));
    close_world(w);
    puts("Shape indices, tags, high bits, truncation, exclusion, exact overlaps and broad phase");
}

static void floor_material(void) {
    uint32_t w = world(-10, 64, 4);
    B3uShapeDesc s = cube();
    s.half_extents.x = 50;
    uint64_t floor = box(w, B3U_STATIC, V(0, -.5f, 0), s);
    uint64_t b = box(w, B3U_DYNAMIC, V(0, .5f, 0), cube());
    step(w, 5);
    CHECK(b3u_shape_set_material(floor, 0, 0, 0, 17));
    CHECK(b3u_body_set_velocity(b, V(3, 0, 0), ZERO));
    step(w, 20);
    CHECK(state(b).linear_velocity.x > 2.95f);
    CHECK(b3u_shape_set_material(floor, 0, 1, 0, 18));
    step(w, 20);
    CHECK(state(b).linear_velocity.x < 1);
    CHECK(b3u_shape_set_material(floor, 0, .3f, 1, 19));
    B3uPose p = {0};
    p.position.y = 1;
    CHECK(b3u_body_place(b, p) && b3u_body_set_velocity(b, V(0, -6, 0), ZERO));
    step(w, 9);
    CHECK(state(b).linear_velocity.y > 4);
    close_world(w);
    puts("Wet and dry friction during sustained contact and restitution on impact");
}

static void filtering(void) {
    uint32_t w = world(0, 8, 1);
    B3uShapeDesc s = cube();
    uint64_t a = box(w, B3U_STATIC, ZERO, s);
    s.sensor = 1;
    s.material_tag = 9;
    CHECK(b3u_body_add_shape(a, &s));
    uint64_t b = box(w, B3U_DYNAMIC, V(0, .99f, 0), cube());
    uint64_t other = box(w, B3U_DYNAMIC, V(5, 0, 0), cube());
    uint32_t w2 = world(0, 8, 1);
    uint64_t foreign = box(w2, B3U_DYNAMIC, ZERO, cube());
    CHECK(!b3u_world_set_pair_ignore(w, a, foreign, 1) && !b3u_world_set_pair_ignore(w, a, a, 1));
    CHECK(b3u_world_destroy(w2));
    B3uContactEvent e[8];
    uint64_t contacts = 0, sensors = 0;
    step(w, 1);
    CHECK(b3u_world_read_sensors(w, &sensors, e, 1) == 1 && e[0].sensor && e[0].phase == B3U_BEGAN &&
          e[0].material_tag_a == 9);
    CHECK(!b3u_world_read_sensors(w, &sensors, e, 1) && sensors == 2);
    CHECK(b3u_world_read_contacts(w, &contacts, e, 8) == 2 && e[0].sensor != e[1].sensor);
    CHECK(b3u_world_set_pair_ignore(w, a, b, 1) && b3u_world_set_pair_ignore(w, b, a, 1));
    CHECK(!b3u_world_set_pair_ignore(w, a, other, 1)); // one slot, duplicate consumed none
    step(w, 1);
    CHECK(b3u_world_read_contacts(w, &contacts, e, 8) == 2 && e[0].phase == B3U_ENDED && e[1].phase == B3U_ENDED);
    CHECK(b3u_world_read_sensors(w, &sensors, e, 8) == 1 && e[0].phase == B3U_ENDED);
    step(w, 3);
    CHECK(!b3u_world_read_contacts(w, &contacts, e, 8));
    CHECK(b3u_world_set_pair_ignore(w, b, a, 0) && b3u_world_set_pair_ignore(w, a, b, 0));
    step(w, 1);
    CHECK(b3u_world_read_contacts(w, &contacts, e, 8) == 2 && e[0].phase == B3U_BEGAN && e[1].phase == B3U_BEGAN);
    CHECK(b3u_shape_set_filter(b, 0, 1, 0));
    step(w, 1);
    CHECK(b3u_world_read_contacts(w, &contacts, e, 8) == 2 && e[0].phase == B3U_ENDED && e[1].phase == B3U_ENDED);
    CHECK(b3u_shape_set_filter(b, 0, 1, ALL));
    step(w, 1);
    CHECK(b3u_world_read_contacts(w, &contacts, e, 8) == 2 && e[0].phase == B3U_BEGAN && e[1].phase == B3U_BEGAN);
    CHECK(b3u_world_set_pair_ignore(w, a, b, 1));
    CHECK(b3u_body_destroy(b) && !b3u_world_set_pair_ignore(w, a, b, 0));
    uint64_t replacement = box(w, B3U_DYNAMIC, V(0, .999f, 0), cube());
    step(w, 1);
    CHECK(b3u_world_read_contacts(w, &contacts, e, 8) == 4);
    CHECK(b3u_world_set_pair_ignore(w, other, a, 1)); // recovered slot
    step(w, 2);
    sensors = 0;
    CHECK(!b3u_world_read_sensors(w, &sensors, NULL, 8) && !sensors);
    CHECK(b3u_world_read_sensors(w, &sensors, e, 8) == 4);
    CHECK(e[3].body_b == replacement && e[3].phase == B3U_STAYS && sensors > 8);
    close_world(w);
    puts("Live contact filtering, symmetric pair ignore, slot reuse, sensor wrap and independent readers");
}

static void held_prop(void) {
    uint32_t w = world(0, 8, 4);
    B3uShapeDesc sensor = cube();
    sensor.sensor = 1;
    uint64_t a = box(w, B3U_KINEMATIC, ZERO, sensor);
    uint64_t b = box(w, B3U_KINEMATIC, ZERO, sensor);
    uint64_t held = box(w, B3U_KINEMATIC, ZERO, cube());
    CHECK(b3u_world_set_pair_ignore(w, held, a, 1));
    CHECK(b3u_world_set_pair_ignore(w, b, held, 1));
    step(w, 1);
    CHECK(b3u_body_set_kinematic(held, 0));
    step(w, 1);
    B3uWorldStats stats;
    CHECK(b3u_world_get_stats(w, &stats) && stats.joints == 2 && stats.touching_pairs == 1);
    CHECK(b3u_body_destroy(a));
    CHECK(b3u_world_set_pair_ignore(w, b, held, 0));
    step(w, 1);
    CHECK(b3u_world_get_stats(w, &stats) && stats.joints == 0 && stats.touching_pairs == 1);
    close_world(w);
    puts("Kinematic pickup, two exclusions, type change and release");
}

static void mover(void) {
    uint32_t w = world(0, 8, 2);
    B3uShapeDesc s = cube();
    s.material_tag = 17;
    uint64_t wall = box(w, B3U_STATIC, V(0, 0, 5), s);
    s.sensor = 1;
    box(w, B3U_STATIC, V(0, 0, 2), s);
    B3uMover m = {V(0, 0, 1), V(0, -.3f, 0), V(0, .3f, 0), .5f};
    B3uVec3 delta = V(0, 0, 6);
    float fraction = b3u_world_cast_mover(w, &m, delta, 1, 0);
    CHECK(fabsf(fraction - .5f) < .01f);
    CHECK(b3u_world_cast_mover(w, &m, delta, 1, wall) == 1 && b3u_world_cast_mover(w, &m, delta, 2, 0) == 1);
    CHECK(b3u_world_cast_mover(w, NULL, delta, 1, 0) < 0 && b3u_world_cast_mover(w, &m, ZERO, 1, 0) == 1);
    m.origin.z = 4.1f;
    B3uMoverPlane planes[2];
    CHECK(!b3u_world_collide_mover(w, &m, 1, wall, planes, 2) && !b3u_world_collide_mover(w, &m, 1, 0, NULL, 1));
    CHECK(b3u_world_collide_mover(w, &m, 1, 0, planes, 2) == 1);
    CHECK(planes[0].shape.body == wall && planes[0].shape.material_tag == 17 && planes[0].normal.z < -.99f);
    CHECK(fabsf(planes[0].offset - .1f) < .01f && fabsf(planes[0].point.z - .4f) < .01f);
    B3uPlaneResult result;
    CHECK(b3u_solve_planes(V(1, 0, .5f), planes, 1, &result));
    CHECK(result.iterations > 0 && result.delta.x == 1 && result.delta.z < -.08f && planes[0].push > .58f);
    B3uVec3 v;
    CHECK(b3u_clip_vector(V(1, 2, 3), planes, 1, &v) && v.x == 1 && v.y == 2 && fabsf(v.z) < 1e-5f);
    planes[0].clip_velocity = 0;
    planes[0].push_limit = .02f;
    CHECK(b3u_solve_planes(ZERO, planes, 1, &result) && fabsf(result.delta.z + .02f) < 1e-5f);
    CHECK(b3u_clip_vector(delta, planes, 1, &v) && v.z == 6);
    CHECK(b3u_solve_planes(delta, NULL, 0, &result) && result.delta.z == 6);
    CHECK(!b3u_solve_planes(delta, planes, B3U_MAX_MOVER_PLANES + 1, &result) &&
          !b3u_clip_vector(delta, NULL, 1, &v));
    planes[0].normal = ZERO;
    CHECK(!b3u_solve_planes(delta, planes, 1, &result) && !b3u_clip_vector(delta, planes, 1, &v));
    close_world(w);
    puts("Mover fraction, planes, penetration, sliding, push limit and clipping");
}

static void mesh_sensors(void) {
    B3uVec3 vertices[] = {V(-1, 0, -1), V(0, 0, 1), V(1, 0, -1)};
    int32_t indices[] = {0, 1, 2};
    B3uShapeDesc mesh = cube(), sphere = cube();
    mesh.type = B3U_MESH;
    mesh.vertices = vertices;
    mesh.indices = indices;
    mesh.vertex_count = mesh.index_count = 3;
    mesh.sensor = sphere.sensor = 1;
    sphere.type = B3U_SPHERE;
    sphere.radius = .4f;
    for (int order = 0; order < 2; order++) {
        uint32_t w = world(0, 16, 2);
        uint64_t cursor = 0;
        for (int reuse = 0; reuse < 2; reuse++) {
            uint64_t floor = order ? 0 : box(w, B3U_STATIC, ZERO, mesh);
            uint64_t ball = box(w, B3U_KINEMATIC, V(0, .2f, 0), sphere);
            if (order) {
                floor = box(w, B3U_STATIC, ZERO, mesh);
            }
            step(w, 2);
            B3uPose away = {0};
            away.position.y = 3;
            CHECK(b3u_body_place(ball, away));
            step(w, 2);
            B3uContactEvent events[4];
            CHECK(b3u_world_read_sensors(w, &cursor, events, 4) == 3);
            for (int i = 0; i < 3; i++) {
                CHECK(events[i].body_a == floor && events[i].body_b == ball && events[i].phase == i);
            }
            CHECK(b3u_body_destroy(ball) && b3u_body_destroy(floor));
        }
        close_world(w);
    }
    puts("Mesh/convex sensor lifecycle in both orders and reused slots");
}

static void crowded_pairs(void) {
    B3uWorldDesc d = {0};
    d.pair_capacity = 1;
    uint32_t w = b3u_world_create(&d);
    B3uShapeDesc sensor = cube();
    sensor.sensor = 1;
    uint64_t a = box(w, B3U_STATIC, ZERO, sensor);
    uint64_t ignored = box(w, B3U_KINEMATIC, ZERO, cube());
    uint64_t eligible = box(w, B3U_KINEMATIC, ZERO, cube());
    CHECK(b3u_world_set_pair_ignore(w, ignored, a, 1));
    step(w, 2);
    uint64_t cursor = 0;
    B3uContactEvent events[3];
    CHECK(b3u_world_read_sensors(w, &cursor, events, 3) == 2);
    CHECK(events[0].body_b == eligible && events[0].phase == B3U_BEGAN);
    CHECK(events[1].body_b == eligible && events[1].phase == B3U_STAYS);
    close_world(w);

    w = b3u_world_create(&d);
    for (int i = 0; i < 5; i++) {
        box(w, B3U_STATIC, ZERO, cube());
    }
    uint64_t compound = box(w, B3U_DYNAMIC, V(0, .99f, 0), cube());
    B3uShapeDesc part = cube();
    CHECK(b3u_body_add_shape(compound, &part));
    CHECK(b3u_world_step(w, 1.f / 60, 4));
    B3uWorldStats stats;
    CHECK(b3u_world_get_stats(w, &stats) && stats.touching_pairs == 1 && stats.dropped_pairs == 9);
    close_world(w);
    puts("Ignored visitors before cap and exact compound overflow accounting");
}

static void stationary(void) {
    for (int mode = 0; mode < 4; ++mode) {
        uint32_t w = world(0, 8, 2);
        B3uJointDesc d = {0};
        d.body_a = box(w, B3U_STATIC, ZERO, cube());
        d.body_b = box(w, B3U_DYNAMIC, V(0, .99f, 0), cube());
        d.frame_a.position.y = .99f;
        d.max_force = mode == 3 ? .01f : 0;
        uint64_t weld = b3u_joint_create(w, &d);
        CHECK(weld);
        if (mode == 1 || mode == 2) {
            CHECK(b3u_world_set_pair_ignore(w, d.body_a, d.body_b, 1));
        }
        step(w, 2);
        if (mode == 3) {
            CHECK(b3u_body_add_force(d.body_b, V(0, -1, 0)));
            step(w, 1);
            uint64_t broken = 0;
            CHECK(b3u_world_read_broken_joints(w, &broken, 1) == 1 && broken == weld);
        } else {
            if (mode == 1) {
                CHECK(b3u_world_set_pair_ignore(w, d.body_a, d.body_b, 0));
                step(w, 1);
            }
            CHECK(b3u_joint_destroy(weld));
            if (mode == 2) {
                step(w, 1);
                CHECK(b3u_world_set_pair_ignore(w, d.body_a, d.body_b, 0));
            }
        }
        B3uWorldStats stats;
        CHECK(b3u_world_get_stats(w, &stats) && !stats.events_written);
        step(w, 2);
        uint64_t cursor = 0;
        B3uContactEvent events[3];
        CHECK(b3u_world_read_contacts(w, &cursor, events, 3) == 2);
        CHECK(events[0].phase == B3U_BEGAN && events[1].phase == B3U_STAYS);
        close_world(w);
    }
    puts("Stationary pair recovery after weld, both ignore orders and automatic break");
}

static void numeric_limits(void) {
    uint32_t w = world(0, 8, 2);
    uint64_t b = box(w, B3U_DYNAMIC, ZERO, cube());
    B3uMassData m = {1, ZERO, V(1e-12f, 1e-12f, 1e-12f), ZERO};
    CHECK(!b3u_body_set_mass_data(b, &m));
    m.diagonal = V(1, 1, 1);
    m.diagonal = V(1e10f, 2e10f, 3e10f);
    CHECK(b3u_body_set_mass_data(b, &m));
    CHECK(!b3u_body_set_velocity(b, ZERO, V(10000, 10000, 10000)));
    m.diagonal = V(FLT_MAX, 1e-8f, 1e-8f);
    CHECK(!b3u_body_set_mass_data(b, &m));
    m.diagonal = V(1, 1, 1);
    m.mass = 1e-9f;
    CHECK(b3u_body_set_mass_data(b, &m));
    CHECK(!b3u_world_explode(w, V(-1, 0, 0), 2, 100) && state(b).linear_velocity.x == 0);
    CHECK(!b3u_body_add_impulse(b, V(2, 0, 0)));
    m.mass = 1e-30f;
    CHECK(!b3u_body_set_mass_data(b, &m) && !b3u_body_add_impulse(b, V(1e10f, 0, 0)));
    m.mass = 1;
    m.diagonal = V(1e-10f, 1e-10f, 1e-10f);
    CHECK(b3u_body_set_mass_data(b, &m));
    CHECK(!b3u_body_apply_impulse_at_point(b, V(0, 1, 0), V(1, 0, 0)));
    CHECK(!b3u_body_apply_force_at_point(b, V(0, 1, 0), V(1, 0, 0)));
    CHECK(b3u_body_apply_impulse_at_point(b, V(0, 1e-10f, 0), V(1, 0, 0)));
    CHECK(fabsf(state(b).angular_velocity.z - 1) < .001f);
    CHECK(b3u_body_set_velocity(b, ZERO, ZERO));
    B3uShapeDesc s = cube();
    s.type = B3U_SPHERE;
    s.radius = 1e8f;
    s.density = 1000;
    CHECK(!b3u_body_add_shape(b, &s));
    s.radius = 100000;
    CHECK(!b3u_body_add_shape(b, &s));
    s.radius = 1000;
    CHECK(!b3u_body_add_shape(b, &s));
    CHECK(b3u_body_get_mass_data(b, &m) && m.diagonal.x == 1e-10f);
    CHECK(!b3u_shape_set_material(b, 0, FLT_MAX, 0, 0) && !b3u_shape_set_material(b, 0, 1, 2, 0));
    s.radius = .5f;
    CHECK(b3u_body_add_shape(b, &s) && b3u_shape_set_material(b, 1, 1, 1, UINT16_MAX));
    CHECK(!b3u_shape_set_material(b, 2, 1, 1, 0));
    B3uJointDesc d = {0};
    d.body_a = box(w, B3U_STATIC, ZERO, cube());
    d.body_b = b;
    d.type = B3U_DISTANCE;
    d.length = 100001;
    CHECK(!b3u_joint_create(w, &d));
    d.length = .004f;
    CHECK(!b3u_joint_create(w, &d));
    d.type = B3U_REVOLUTE;
    uint64_t hinge = b3u_joint_create(w, &d);
    B3uRevoluteSettings settings = {0};
    settings.enable_spring = 1;
    settings.hertz = FLT_MAX;
    settings.damping_ratio = 1;
    settings.target_angle = .5f;
    settings.max_spring_torque = 500;
    CHECK(hinge && !b3u_joint_set_revolute(hinge, &settings));
    settings.hertz = 4;
    settings.upper_angle = FLT_MAX;
    CHECK(!b3u_joint_set_revolute(hinge, &settings));
    step(w, 1);
    B3uJointLoad load;
    CHECK(b3u_joint_get_load(hinge, &load) && isfinite(load.torque.z));

    float bad[] = {NAN, INFINITY, -INFINITY, FLT_MAX};
    for (int i = 0; i < 4; ++i) {
        CHECK(!b3u_body_add_force(b, V(0, bad[i], 0)));
        CHECK(!b3u_body_add_torque(b, V(bad[i], 0, 0)));
        CHECK(!b3u_body_apply_impulse_at_point(b, ZERO, V(bad[i], 0, 0)));
        CHECK(!b3u_world_explode(w, ZERO, bad[i], 1));
        m.diagonal.x = bad[i];
        CHECK(!b3u_body_set_mass_data(b, &m));
    }
    B3uMover mover = {ZERO, V(-1e19f, 0, 0), V(1e19f, 0, 0), 1};
    B3uHit hit;
    CHECK(!b3u_world_sweep_all(w, mover.a, mover.b, 1, V(0, 0, 1), ALL, &hit, 1));
    CHECK(b3u_world_cast_mover(w, &mover, ZERO, ALL, 0) == -1);
    B3uMoverPlane p[2] = {0};
    CHECK(!b3u_world_collide_mover(w, &mover, ALL, 0, p, 2));
    p[0].normal = V(1, 0, 0);
    p[1].normal = V(.70710678f, .70710678f, 0);
    p[0].push_limit = p[1].push_limit = p[0].offset = p[1].offset = FLT_MAX;
    p[0].push = 42;
    B3uPlaneResult r = {ZERO, 99};
    CHECK(!b3u_solve_planes(ZERO, p, 2, &r) && p[0].push == 42 && r.iterations == 99);
    close_world(w);
    puts("Derived mass, moments, motor and mover limits with transactional rejection");
}

static void stress(void) {
    uint32_t w = world(0, 8, 4);
    uint64_t a = box(w, B3U_STATIC, ZERO, cube());
    uint64_t b = box(w, B3U_DYNAMIC, V(0, 2, 0), cube());
    B3uShapeDesc s = cube();
    s.sensor = 1;
    s.half_extents = V(3, 3, 3);
    CHECK(b3u_body_add_shape(a, &s));
    B3uJointDesc d = {0};
    d.body_a = box(w, B3U_STATIC, V(10, 0, 0), cube());
    d.body_b = box(w, B3U_DYNAMIC, V(10, 0, 0), cube());
    d.type = B3U_REVOLUTE;
    uint64_t hinge = b3u_joint_create(w, &d);
    B3uRevoluteSettings settings = {0};
    settings.enable_limit = 1;
    settings.lower_angle = -.5f;
    settings.upper_angle = .5f;
    d.type = B3U_DISTANCE;
    d.body_b = box(w, B3U_DYNAMIC, V(10, 2, 0), cube());
    d.length = 3;
    uint64_t rope = b3u_joint_create(w, &d);
    B3uMassData mass;
    B3uVec3 clipped;
    B3uMover m = {V(0, .95f, 0), ZERO, V(0, 1, 0), .5f};
    B3uOverlap hits[2];
    B3uMoverPlane plane;
    B3uPlaneResult result;
    B3uContactEvent e;
    B3uBodyState body_state;
    uint64_t cursor = 0;
    int64_t warm_bytes = 0;
#ifdef COUNT_ALLOCATIONS
    unsigned warm_allocations = 0;
#endif
    for (int i = 0; i < 550; i++) {
        CHECK(b3u_shape_set_material(a, 0, .4f, 0, (uint16_t)i));
        CHECK(b3u_body_get_mass_data(b, &mass) && b3u_body_set_mass_data(b, &mass));
        CHECK(b3u_body_apply_force_at_point(b, ZERO, ZERO));
        CHECK(b3u_body_apply_impulse_at_point(b, ZERO, ZERO));
        CHECK(b3u_shape_set_filter(b, 0, 1 + (i & 1), ALL));
        CHECK(b3u_joint_set_revolute(hinge, &settings));
        CHECK(b3u_joint_set_distance_range(rope, 0, 3));
        CHECK(b3u_world_set_pair_ignore(w, b, d.body_b, i & 1));
        CHECK(b3u_world_step_and_read_states(w, 1.f / 60, 4, &body_state, 1) == 1);
        CHECK(b3u_world_overlap_sphere(w, ZERO, 2, ALL, b, hits, 2) == 2);
        CHECK(b3u_world_overlap_aabb(w, V(-1, -1, -1), V(1, 1, 1), ALL, b, hits, 2) == 2);
        CHECK(b3u_world_overlap_capsule(w, ZERO, V(0, 1, 0), .2f, ALL, b, hits, 2) == 2);
        CHECK(b3u_world_overlap_box(w, (B3uPose){0}, V(1, 1, 1), ALL, b, hits, 2) == 2);
        CHECK(b3u_world_cast_mover(w, &m, V(0, 3, 0), ALL, b) == 1);
        CHECK(b3u_world_collide_mover(w, &m, ALL, b, &plane, 1) == 1);
        CHECK(b3u_solve_planes(ZERO, &plane, 1, &result));
        CHECK(b3u_clip_vector(V(0, -1, 0), &plane, 1, &clipped));
        CHECK(b3u_world_read_sensors(w, &cursor, &e, 1) == 1 && e.step == (uint64_t)i + 1);
        if (i == 49) {
            warm_bytes = b3u_engine_bytes();
#ifdef COUNT_ALLOCATIONS
            warm_allocations = atomic_load(&allocations);
            CHECK(warm_allocations > 0);
#endif
        }
        if (i >= 50) {
            CHECK(b3u_engine_bytes() == warm_bytes);
        }
    }
#ifdef COUNT_ALLOCATIONS
    CHECK(atomic_load(&allocations) == warm_allocations);
    puts("ASan allocator hooks counted zero allocations during the 500 ticks");
#endif
    close_world(w);
    puts("500 warmed ticks with stable engine bytes, zero after disposal");
}

int main(void) {
    setbuf(stdout, NULL);
#ifdef COUNT_ALLOCATIONS
    CHECK(__sanitizer_install_malloc_and_free_hooks(on_malloc, on_free) != 0);
#endif
    body_dynamics();
    constraints();
    overlaps();
    floor_material();
    filtering();
    held_prop();
    mover();
    mesh_sensors();
    crowded_pairs();
    stationary();
    numeric_limits();
    stress();
    return 0;
}
