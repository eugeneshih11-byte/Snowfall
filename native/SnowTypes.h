#pragma once
// Snowfall | three-dimensional two-phase position-based solver. Distances
// are DIPs, time in seconds. Y points down, +Z faces the desktop viewer.
// One parcel carries a constant mass, also when compacted, melted or ejected.
#include <algorithm>
#include <cmath>
#include <cstdint>
#include <vector>
#include <random>
#include <limits>
#include <cstdio>
#include <cstring>
#include <stdexcept>
#include <atomic>
#include <condition_variable>
#include <mutex>
#include <thread>
#include <exception>
#include <cstddef>
namespace snowfall {
using namespace std;
struct Vec3 {
    float x = 0, y = 0, z = 0;
    Vec3() = default;
    Vec3(float a, float b, float c) : x(a), y(b), z(c) {}
    Vec3 operator+(Vec3 a) const { return {x + a.x, y + a.y, z + a.z}; }
    Vec3 operator-(Vec3 a) const { return {x - a.x, y - a.y, z - a.z}; }
    Vec3 operator*(float a) const { return {x * a, y * a, z * a}; }
    Vec3& operator+=(Vec3 a) {
        x += a.x;
        y += a.y;
        z += a.z;
        return *this;
    }
    Vec3& operator-=(Vec3 a) {
        x -= a.x;
        y -= a.y;
        z -= a.z;
        return *this;
    }
};
static float dot(Vec3 a, Vec3 b) {
    return a.x * b.x + a.y * b.y + a.z * b.z;
}
static float norm2(Vec3 a) {
    return dot(a, a);
}
static float len(Vec3 a) {
    return sqrtf(norm2(a));
}
static Vec3 cross(Vec3 a, Vec3 b) {
    return {a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x};
}
static Vec3 limited(Vec3 x, float m) {
    float n = norm2(x);
    return n > m * m ? x * (m / sqrtf(n)) : x;
}
static float sat(float x) {
    return clamp(x, 0.f, 1.f);
}
static float sq(float x) {
    return x * x;
}
static float cube(float x) {
    return x * x * x;
}
static constexpr float pi = 3.14159265f;
struct Frame {
    float dt, gravity, settle, depth, spacing, cohesion, viscosity, flow, heat, melt, alpha;
    float sun, sx, sy, storm, axis, width, wind, limit, friction, strength, throwGain, maxRadius;
    float x, y, dragX, dragY, turn, pitch, flakes, speed, dropSize;
    int loops, grab, merge, mode, reset, drains, gate, fast, noWater, noSun, noStorm;
    float side, jolt;
    int shakeKey;
    float shakeSpeed, lowSun;
};
struct Flight {
    float y, r, vx, vy, spin, angle, loose, z, vz, wx, wy, inset;
};
struct Ledge {
    float x0, x1, y, z0, z1, base, span;
    int key;
};
struct Grain {
    Vec3 x, v, before, dp, grad;
    float T = 0, lambda = 0, rho = 0, gg = 0, age = 0, pack = 0;
    int bed = 0, castFrom = 0;
    uint32_t id = 0;
    bool water = false, dead = false;
};
struct Globe {
    Vec3 x, v, omega, axis{1, 0, 0}, up{0, 1, 0};
    float r = 1, warm = 0, age = 0, ground = 0, volumeOffset = 0;
    int count = 0, id = 0, bed = 0, castFrom = 0;
};
struct Pair {
    int i, j;
};
struct Face {
    float x, y, r, vx, vy, z, vz;
    int key;
};
struct Stats {
    int snow, water, balls, packed, added, west, east, broken, merged, thawed, live, steps,
        exported, removed;
    float time, zmin, zmax, press, energy;
};

struct Domain {
    const float width, height, depth, spacing, waterSpacing;
    Domain(float width, float height, float depth, float spacing)
        : width(width), height(height), depth(depth), spacing(spacing),
          waterSpacing(spacing * .795f) {}
};

// A terrain surface only emits the mass of the current snowfall.
// Actual support and the evolving surface are resolved by the grains.
inline float snowAt(const Domain& space, const Frame& frame, float x, float y) {
    float f = (x - frame.axis + .14f * (y - space.height)) / max(2.f, frame.width);
    return sq(max(0.f, 1 - .5f * f * f)) * frame.storm;
}
inline float lowLight(const Domain& space, const Frame& frame, Vec3 pos) {
    if (frame.lowSun <= 0)
        return 0;
    float dx = (pos.x - frame.sx) / max(65.f, space.width * .142f),
          dy = (space.height - pos.y) / max(86.f, space.height * .36f);
    return frame.lowSun / sq(1 + dx * dx + dy * dy);
}
} // namespace snowfall
