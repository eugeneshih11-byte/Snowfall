#pragma once
#include "SnowTypes.h"
#ifdef _WIN32
#ifndef NOMINMAX
#define NOMINMAX
#endif
#ifndef WIN32_LEAN_AND_MEAN
#define WIN32_LEAN_AND_MEAN
#endif
#include <windows.h>
#undef near
#undef far
#endif
namespace snowfall {
// Persistent workers per live 3D scene. The caller participates, small passes
// run inline, and no worker spins while the overlay is paused. A pass ends
// before its captured data can be reused by the next stage of the solver.
class SceneJobs {
    mutex gate;
    condition_variable start, finish;
    vector<thread> workers;
    atomic<int> cursor{0};
    int remaining = 0, total = 0;
    unsigned generation = 0;
    bool ending = false, initialized = false;
    void* capture = nullptr;
    void (*call)(void*, int) = nullptr;
    exception_ptr error;
    void help() {
        try {
            for (;;) {
                int k = cursor.fetch_add(1, memory_order_relaxed);
                if (k >= total)
                    break;
                call(capture, k);
            }
        } catch (...) {
            lock_guard<mutex> lock(gate);
            if (!error)
                error = current_exception();
        }
    }
    void threadMain() {
#ifdef _WIN32
        // std::thread starts at normal priority even when its parent runs below normal.
        SetThreadPriority(GetCurrentThread(), THREAD_PRIORITY_BELOW_NORMAL);
#endif
        unsigned seen = 0;
        unique_lock<mutex> lock(gate);
        for (;;) {
            start.wait(lock, [&] { return ending || seen != generation; });
            if (ending)
                return;
            seen = generation;
            lock.unlock();
            help();
            lock.lock();
            if (--remaining == 0)
                finish.notify_one();
        }
    }

  public:
    ~SceneJobs() {
        {
            lock_guard<mutex> lock(gate);
            ending = true;
        }
        start.notify_all();
        for (auto& t : workers)
            t.join();
    }
    template <class Body> void run(int count, bool enabled, Body body) {
        if (count < 2 || !enabled) {
            for (int k = 0; k < count; k++)
                body(k);
            return;
        }
        if (!initialized) {
            initialized = true;
            workers.reserve(3);
            int n = min(3, int(thread::hardware_concurrency()) / 3);
            try {
                for (int k = 0; k < n; k++)
                    workers.emplace_back(&SceneJobs::threadMain, this);
            } catch (const system_error&) { /* keep the workers we could start */
            }
        }
        if (workers.empty()) {
            for (int k = 0; k < count; k++)
                body(k);
            return;
        }
        {
            lock_guard<mutex> lock(gate);
            total = count;
            capture = &body;
            cursor = 0;
            remaining = int(workers.size());
            error = nullptr;
            call = [](void* ctx, int k) { (*static_cast<Body*>(ctx))(k); };
            generation++;
        }
        start.notify_all();
        help();
        unique_lock<mutex> lock(gate);
        finish.wait(lock, [this] { return remaining == 0; });
        if (error)
            rethrow_exception(error);
    }
};
} // namespace snowfall
