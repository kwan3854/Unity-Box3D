#include "fixture.hpp"
#include <algorithm>
#include <array>
#include <chrono>

int main() {
    constexpr int warmup = 120, samples = 600;
    std::printf("{\"dt_seconds\":%.9g,\"substeps\":4,\"warmup\":%d,\"samples\":%d,\"results\":[", dt, warmup,
                samples);
    bool first = true;
    for (int count : {64, 160, 512}) {
        for (int workers : {1, 4}) {
            auto w = world(gravity, workers);
            floor_box(w);
            int nx = count == 64 ? 4 : 8, nz = count == 512 ? 8 : 4;
            for (int i = 0; i < count; i++) {
                box(w, {1.01f * (i % nx), .5f + 1.001f * (i / (nx * nz)), 1.01f * ((i / nx) % nz)},
                    {.5f, .5f, .5f});
            }
            step(w, warmup);
            std::array<double, samples> us{};
            for (auto& t : us) {
                auto start = std::chrono::steady_clock::now();
                int ok = b3u_world_step(w, dt, 4);
                auto end = std::chrono::steady_clock::now();
                CHECK(ok);
                t = std::chrono::duration<double, std::micro>(end - start).count();
            }
            auto s = stats(w);
            CHECK(s.awake_bodies == count && s.worker_count == workers && !s.sanitized_bodies && !s.dropped_pairs);
            std::sort(us.begin(), us.end());
            auto percentile = [&](int p) { return us[(p * samples + 99) / 100 - 1]; };
            std::printf("%s\n  {\"bodies\":%d,\"workers\":%d,\"p50_us\":%.3f,\"p95_us\":%.3f,\"p99_us\":%.3f}",
                        first ? "" : ",", count, workers, percentile(50), percentile(95), percentile(99));
            first = false;
            CHECK(b3u_world_destroy(w));
        }
    }
    std::puts("\n]}");
    CHECK(b3u_engine_bytes() == 0);
}
