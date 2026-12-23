#pragma once
#include "SnowTypes.h"
namespace snowfall {
// Tracks all live mass, including snow packed in balls. Conversions keep
// the original parcel count. Only fresh material spends the scene budget.
class SnowMaterial {
    const Domain& space;
    int seq = 0, parcel = 0;
    mt19937 random{7613};

  public:
    explicit SnowMaterial(const Domain& space) : space(space) {}
    Stats totals{};
    vector<Grain> grains;
    vector<Globe> balls;
    vector<Flight> departures;
    float rnd() { return (random() >> 8) * (1.f / 16777216); }
    float signedRand() { return rnd() * 2 - 1; }
    float radius(int count) const { return space.spacing * .535f * cbrtf(float(max(1, count))); }
    int units(float r) const { return max(1, int(.5f + cube(r / (space.spacing * .535f)))); }
    // A packed ball reserves its full particle count before it can burst.
    // The ledger includes previous arrivals in this frame, unlike s.live.
    static constexpr int BallLimit = 32, ParcelLimit = 65536, IncomingLimit = 24576;
    bool room(int count) const {
        const auto live =
            int64_t(totals.added) - totals.west - totals.east - totals.removed - totals.exported;
        return count > 0 && live + count <= ParcelLimit;
    }
    bool canSpawn(int count) const { return balls.size() < BallLimit && room(count); }
    bool add(Vec3 x, Vec3 v, bool water = false, bool fresh = true) {
        if (fresh && !room(1))
            return false;
        Grain p;
        p.x = p.before = x;
        p.v = v;
        p.water = water;
        p.id = ++parcel;
        p.T = rnd() * .23f;
        grains.push_back(p);
        totals.added += fresh ? 1 : 0;
        return true;
    }
    Globe& ball(Vec3 x, Vec3 v, int count, bool fresh = true) {
        Globe q;
        q.x = x;
        q.v = v;
        q.id = ++seq;
        q.count = count;
        q.r = radius(count);
        balls.push_back(q);
        totals.added += fresh ? count : 0;
        return balls.back();
    }
    bool spawn(Vec3 x, Vec3 velocity, int count) {
        if (!canSpawn(count))
            return false;
        ball(x, velocity, count);
        return true;
    }
    float packedRadius(const Globe& q) const {
        if (q.volumeOffset == 0)
            return radius(q.count);
        return cbrtf(max(1.f, cube(space.spacing * .535f) * q.count + q.volumeOffset));
    }
    bool arrive(const Flight& f, bool rebound = false) {
        if (!(f.r >= 1 && f.r <= 98 && f.r * 2 + 4 < space.width && f.r * 2 < space.height &&
              f.y >= -6 && f.y <= 1.02f && fabsf(f.vx) <= 2300 && fabsf(f.vy) <= 4200 &&
              fabsf(f.spin) <= 2000 && fabsf(f.angle) <= 7 && f.z >= 0 && f.z <= 1 &&
              fabsf(f.vz) <= 2000 && fabsf(f.wx) <= 2000 && fabsf(f.wy) <= 2000 && f.loose >= 0 &&
              f.loose <= 4000000 && f.inset >= 0 && f.inset < space.width * .5f &&
              (rebound || fabsf(f.vx) >= 24)))
            return false;
        const int count = units(f.r);
        if (!canSpawn(count) || (!rebound && count > IncomingLimit))
            return false;
        float pad = min(f.r, space.depth * .48f);
        float x = f.inset > 0 ? (f.vx > 0 ? space.width - f.r - f.inset : f.r + f.inset)
                              : (f.vx > 0 ? f.r + 1 : space.width - f.r - 1);
        auto& q = ball({x, min(f.y * space.height, space.height - f.r),
                        clamp(space.depth * f.z, pad, space.depth - pad)},
                       {f.vx, f.vy, f.vz}, count);
        // Preserve the exact incoming radius even at different grain spacings.
        q.volumeOffset = cube(f.r) - cube(space.spacing * .535f) * q.count;
        q.r = f.r;
        q.omega = {f.wx, f.wy, f.spin};
        q.axis = {cosf(f.angle), sinf(f.angle), 0};
        q.up = {-q.axis.y, q.axis.x, 0};
        return true;
    }
    void lattice(Vec3 lower, Vec3 extent, bool wet) {
        float gap = wet ? space.waterSpacing : space.spacing;
        for (float y = lower.y + gap * .5f; y < lower.y + extent.y; y += gap)
            for (float z = lower.z + gap * .5f; z < lower.z + extent.z; z += gap)
                for (float x = lower.x + gap * .5f; x < lower.x + extent.x; x += gap)
                    add(Vec3(x, y, z) +
                            Vec3(signedRand(), signedRand(), signedRand()) * (gap * .025f),
                        {}, wet);
    }
    void clearWater() {
        auto end = remove_if(grains.begin(), grains.end(), [](const Grain& p) { return p.water; });
        totals.removed += int(grains.end() - end);
        grains.erase(end, grains.end());
    }
    void updateStats(float seconds) {
        totals.snow = totals.water = totals.packed = 0;
        totals.balls = int(balls.size());
        totals.time = seconds;
        totals.zmin = space.depth;
        totals.zmax = 0;
        totals.energy = 0;
        for (auto& p : grains) {
            if (p.water)
                totals.water++;
            else
                totals.snow++;
            totals.zmin = min(totals.zmin, p.x.z);
            totals.zmax = max(totals.zmax, p.x.z);
            totals.energy += norm2(p.v);
        }
        for (auto& q : balls)
            totals.packed += q.count;
        totals.live = totals.water + totals.snow + totals.packed;
    }
};
} // namespace snowfall
