// Snowfall desktop and lab assembly. Components own their own buffers;
// the scene owns the fixed clock, frame order and one worker pool.
#include "DesktopGpu.h"
#include <memory>
#include "BridgeLayout.h"
#include "LedgeField.h"
#include "GlobeSolver.h"
#include "GrainSolver.h"
#include "SceneSources.h"
#include "Surface3D.inl"

using namespace snowfall;
using namespace std;

class Sim {
    SceneJobs jobs;
    float accum = 0;
    void step(float dt) {
        seconds += dt;
        material.totals.steps++;
        sources.precipitation(dt);
        globes.advance(dt);
        particles.advance(dt);
    }

  public:
    Domain space;
    Frame frame{};
    float seconds = 0;
    SnowMaterial material{space};
    LedgeField supports;
    SceneSources sources{space, material, frame, supports.ledges};
    BallGesture hand{space, material, frame, supports.ledges};
    GlobeSolver globes{space, material, frame, supports.ledges, hand};
    GrainSolver particles{space, material, supports.ledges, frame, seconds, jobs};
    SurfaceRenderer renderer{space, material, frame, seconds, jobs};

    // One attempt per scene. After driver loss draw the same frame on CPU;
    // do not retry every tick or touch the integrated physics state.
    unique_ptr<DesktopGpu> gpu;
    HRESULT graphicsError = S_OK;
    int backend = 0;

    void releaseGraphics() {
        gpu.reset();
        backend = 0;
        graphicsError = S_OK;
        renderer.releaseBuffers();
    }
    void present(uint32_t* out, int width, int height) {
        if (!frame.mode && SUCCEEDED(graphicsError)) {
            try {
                if (!gpu || !gpu->matches(width, height)) {
                    gpu.reset();
                    gpu = make_unique<DesktopGpu>(width, height);
                }
                gpu->render(space, frame, material, out);
                backend = 1;
                return;
            } catch (HRESULT error) {
                graphicsError = error;
            } catch (const bad_alloc&) {
                graphicsError = E_OUTOFMEMORY;
            }
            gpu.reset();
        }
        backend = frame.mode ? 2 : -1;
        renderer.render(out, width, height);
    }

    Sim(float width, float height, float depth, float spacing)
        : space(width, height, depth, spacing) {}
    Sim(const Sim&) = delete;
    Sim& operator=(const Sim&) = delete;

    void setLedges(const Ledge* ledges, int count) {
        supports.setLedges(ledges, count, material, frame, seconds);
    }
    void run(const Frame& input, const Ledge* ledges, int count) {
        frame = input;
        frame.loops = clamp(frame.loops, 1, 10);
        material.totals.press = 0;
        sources.applyPreset(seconds, input.gravity);
        if (frame.noSun)
            frame.sun = 0;
        if (frame.noStorm)
            frame.storm = 0;
        if (frame.noWater && material.totals.water)
            material.clearWater();
        hand.shakeWindow();
        setLedges(ledges, count);
        hand.applyJolt();
        accum += clamp(frame.dt, 0.f, .085f);
        constexpr float tick = 1.f / 100;
        int steps = int((accum + .000001f) / tick);
        hand.walk(steps, tick, [&](float dt) {
            step(dt);
            accum -= dt;
        });
        material.updateStats(seconds);
    }
};

#ifdef SNOW_TEST
#include "Verify3D.inl"
#else
#define API extern "C" __declspec(dllexport)
API void* snow_create(float w, float h, float dep, float space) {
    try {
        if (!(w >= 64 && h >= 64 && w <= 16384 && h <= 16384 && dep >= 24 && dep <= 200 &&
              space >= 2.5f && space <= 12))
            return nullptr;
        return new Sim(w, h, dep, space);
    } catch (...) {
        return nullptr;
    }
}
// Only the owning worker calls this, between frames. Physics state stays alive.
API void snow_hibernate(Sim* sim) {
    sim->releaseGraphics();
    sim->particles.grid.releaseBuffers();
}
API void snow_destroy(Sim* sim) {
    delete sim;
}
API int snow_enter(Sim* sim, const Flight* shot) {
    try {
        return sim && shot && sim->material.arrive(*shot) ? 1 : 0;
    } catch (...) {
        return -1;
    }
}
API int snow_rebound(Sim* sim, const Flight* shot) {
    try {
        return sim && shot && sim->material.arrive(*shot, true) ? 1 : 0;
    } catch (...) {
        return -1;
    }
}
API int snow_take(Sim* sim, Flight* shots, int capacity) {
    if (!sim || !shots || capacity < int(sim->material.departures.size()))
        return -1;
    int n = int(sim->material.departures.size());
    if (n)
        memcpy(shots, sim->material.departures.data(), n * sizeof(Flight));
    sim->material.departures.clear();
    return n;
}
API int snow_flight_size() {
    return sizeof(Flight);
}
API int snow_run(Sim* sim, Frame* frame, Ledge* ledges, int count, Face* faces, int cap,
                 Stats* stats) {
    try {
        if (!sim || !frame || !stats || count < 0 || (count && !ledges) || !faces)
            return -1;
        sim->run(*frame, ledges, count);
        *stats = sim->material.totals;
        int n = 0;
        for (auto& q : sim->material.balls) {
            if (n >= cap)
                break;
            faces[n++] = {q.x.x, q.x.y, q.r, q.v.x, q.v.y, q.x.z, q.v.z, q.id};
        }
        return n;
    } catch (...) {
        return -1;
    }
}
API int snow_pixels(Sim* sim, uint32_t* out, int width, int height) {
    try {
        if (!sim || !out || width <= 0 || height <= 0)
            return 0;
        sim->present(out, width, height);
        return 1;
    } catch (...) {
        return 0;
    }
}
// 1 = hardware, -1 = CPU fallback, 2 = CPU inspection scene, 0 = not drawn.
API int snow_backend(Sim* sim) {
    return sim ? sim->backend : 0;
}
API int snow_graphics_error(Sim* sim) {
    return sim ? sim->graphicsError : E_POINTER;
}
API int snow_field(const char* record, const char* member, int kind) {
    return bridgeOffset(record, member, kind);
}
API int snow_abi() {
    return sizeof(Frame) * 1000000 + sizeof(Ledge) * 10000 + sizeof(Stats) * 100 + sizeof(Face);
}
#endif
