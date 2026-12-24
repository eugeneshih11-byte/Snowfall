#pragma once
#include "BallGesture.h"
namespace snowfall {
class GlobeSolver {
    const Domain& space;
    SnowMaterial& material;
    const Frame& frame;
    const vector<Ledge>& ledges;
    BallGesture& hand;
    float toughness(float r, float softness = 0) {
        float drop = clamp(2400.f / max(1.f, r), 70.f, 180.f) + .8f * softness;
        return frame.strength * sqrtf(2840 * drop);
    }
    void collideBalls() {
        for (int i = 0; i < int(material.balls.size()); i++)
            for (int j = i + 1; j < int(material.balls.size()); j++) {
                auto& p = material.balls[i];
                auto& q = material.balls[j];
                if (!p.count || !q.count)
                    continue;
                Vec3 delta = q.x - p.x;
                float dist = len(delta), overlap = p.r + q.r - dist;
                if (overlap <= 0)
                    continue;
                Vec3 n = dist > .0001f ? delta * (1 / dist) : Vec3(1, 0, 0);
                float approach = dot(p.v - q.v, n);
                if (approach > max(toughness(p.r), toughness(q.r))) {
                    breakBall(p, n * (-1), approach);
                    breakBall(q, n, approach);
                    continue;
                }
                float f = float(p.count) / (p.count + q.count);
                if (frame.merge && max(p.r, q.r) > 1.2f * min(p.r, q.r) && approach < 370 &&
                    p.id != hand.held && q.id != hand.held &&
                    material.radius(p.count + q.count) <= frame.maxRadius * 1.32f) {
                    p.x = p.x * f + q.x * (1 - f);
                    p.v = p.v * f + q.v * (1 - f);
                    p.omega = p.omega * f + q.omega * (1 - f);
                    p.count += q.count;
                    p.volumeOffset += q.volumeOffset;
                    p.r = material.packedRadius(p);
                    q.count = 0;
                    material.totals.merged++;
                    continue;
                }
                p.x -= n * (overlap * (1 - f));
                q.x += n * (overlap * f);
                if (approach > 0) {
                    p.v -= n * (approach * 1.13f * (1 - f));
                    q.v += n * (approach * 1.13f * f);
                }
            }
    }

  public:
    GlobeSolver(const Domain& space, SnowMaterial& material, const Frame& frame,
                const vector<Ledge>& ledges, BallGesture& hand)
        : space(space), material(material), frame(frame), ledges(ledges), hand(hand) {}
    void breakBall(Globe& q, Vec3 normal, float speed) {
        int m = q.count;
        if (!m)
            return;
        float r = q.r, scale = min(450.f, speed * .44f);
        for (int k = 0; k < m; k++) {
            Vec3 n;
            do {
                n = {material.signedRand(), material.signedRand(), material.signedRand()};
            } while (norm2(n) > 1 || norm2(n) < 1e-4f);
            Vec3 offset = n * (r * 1.08f);
            Vec3 v = q.v * .32f + cross(q.omega, offset) * .38f + n * scale;
            v += normal *
                 (scale * (.09f + .58f * material.rnd()) - min(0.f, dot(v, normal)) * 1.32f);
            Vec3 start = q.x + offset;
            start.x = clamp(start.x, .5f * space.spacing, space.width - space.spacing * .5f);
            start.y = min(space.height - space.spacing * .5f, start.y);
            start.z = clamp(start.z, .5f * space.spacing, space.depth - .5f * space.spacing);
            material.add(start, v, false, false);
        }
        if (hand.held == q.id)
            hand.held = 0;
        q.count = 0;
        material.totals.broken++;
    }
    void advance(float dt) {
        for (auto& q : material.balls) {
            if (!q.count)
                continue;
            float r = q.r;
            q.age += dt;
            if (frame.sun > 0) {
                float dx = q.x.x - frame.sx;
                float exposure = sat(1 - (sqrtf(dx * dx + sq(q.x.y - frame.sy)) - q.r - 13) / 110);
                float dr = dt * frame.sun * frame.melt *
                           (2.2f + 1.9f / (1 + sq(dx / (space.width * .24f))) +
                            24 * frame.heat * sq(exposure));
                dr += dt * frame.melt * 8 * lowLight(space, frame, q.x);
                q.warm += dr * 3 * q.count / max(r, 1.f);
                while (q.warm >= 1 && q.count) {
                    q.warm -= 1;
                    q.count--;
                    material.totals.thawed++;
                    if (frame.noWater) {
                        material.totals.removed++;
                        continue;
                    }
                    float th = material.rnd() * pi * 2;
                    Vec3 offset(cosf(th) * r * .67f, r * .75f, sinf(th) * r * .67f);
                    material.add(q.x + offset, q.v * .72f + cross(q.omega, offset) * .2f, true,
                                 false);
                }
                if (!q.count)
                    continue;
                q.r = r = material.packedRadius(q);
            }
            bool grip = hand.held == q.id;
            q.ground = max(0.f, q.ground - dt);
            q.v.y += 1420 * frame.gravity * dt;
            q.v.x += 1420 * frame.side * dt;
            if (grip) {
                hand.checkEdge(q);
                Vec3 dest(frame.dragX, frame.dragY, space.depth * .5f);
                // A moving anchor needs velocity feed-forward. Interpolate
                // across solver ticks instead of jumping to the last sample.
                Vec3 error = dest - q.x - hand.handVelocity * dt;
                Vec3 aim = limited(error * 34.f, 1180) + hand.handVelocity;
                q.v += limited((aim - q.v) * .87f, dt * 59000);
                q.ground = 0;
                q.bed = 0;
            }
            q.v = limited(q.v, 1900);
            Vec3 last = q.x;
            q.x += q.v * dt;
            if (q.x.x < r || q.x.x > space.width - r) {
                float sign = q.x.x < r ? 1.f : -1.f;
                float speed = -q.v.x * sign;
                // Gate 2 opens both edges. The host dispatches each exit by its velocity.
                const bool openEdge = frame.gate == 2 || frame.gate == -sign;
                if (!frame.mode && !grip && openEdge && speed >= 24 &&
                    material.departures.size() < 16 && q.x.y >= -6 * space.height && r >= 1 &&
                    r <= 98 && fabsf(q.omega.z) <= 2000) {
                    float fraction =
                        sat(((sign > 0 ? r : space.width - r) - last.x) / (q.x.x - last.x));
                    float y = last.y + (q.x.y - last.y) * fraction;
                    material.departures.push_back(
                        {y / space.height, r, q.v.x, q.v.y, q.omega.z, atan2f(q.axis.y, q.axis.x),
                         0, sat(q.x.z / space.depth), q.v.z, q.omega.x, q.omega.y, 0});
                    material.totals.exported += q.count;
                    q.count = 0;
                    continue;
                }
                q.x.x = sign > 0 ? r : space.width - r;
                if (grip && openEdge && !frame.mode) {
                    hand.catchEdge(q.v.x);
                    q.v.x = 0;
                } else if (speed * 1.07f > .92f * toughness(r)) {
                    breakBall(q, Vec3(sign, 0, 0), speed);
                    continue;
                }
                else if (speed > 0)
                    q.v.x = sign * speed * .07f;
            }
            float padding = min(r, space.depth * .48f);
            if (q.x.z < padding || q.x.z > space.depth - padding) {
                q.x.z = clamp(q.x.z, padding, space.depth - padding);
                q.v.z *= -.11f;
            }
            float floor = space.height;
            int bed = -1;
            if (grip)
                q.castFrom = 0;
            for (auto& e : ledges)
                if (q.castFrom != e.key && e.y < floor && e.y > 0 && q.x.x >= e.x0 &&
                    q.x.x <= e.x1 && q.x.z >= e.z0 && q.x.z <= e.z1 && last.y + r <= e.y + .45f &&
                    q.v.y >= 0) {
                    floor = e.y;
                    bed = e.key;
                }
            float contact = 0, support = 0;
            Vec3 reaction;
            if (q.x.y + r >= floor) {
                if (!grip && q.v.y >= toughness(r)) {
                    q.x.y = floor - r;
                    breakBall(q, Vec3(0, -1, 0), q.v.y);
                    continue;
                }
                q.x.y = floor - r;
                q.v.y = min(0.f, q.v.y);
                contact = 1;
                q.bed = bed;
                q.castFrom = 0;
            }
            // A held ball can be rolled against a surface, too. Lifting it
            // above the supporting grains disengages the ground constraint.
            bool pressing = grip && frame.dragY >= q.x.y - .35f * r;
            int limit = hand.rollingLimit(floor), picked = 0, hits = 0;
            for (auto& p : material.grains) {
                if (p.dead || (q.castFrom && p.bed == q.castFrom) ||
                    (p.castFrom && p.castFrom == q.bed))
                    continue;
                float grain = (p.water ? space.waterSpacing : space.spacing) * .5f;
                Vec3 diff = p.x - q.x;
                float dist2 = norm2(diff);
                if (dist2 >= sq(r + grain) || dist2 < 1e-8f)
                    continue;
                float dist = sqrtf(dist2);
                Vec3 n = diff * (1 / dist);
                if (!p.water && n.y > .2f) {
                    if (p.x.y < floor && floor - p.x.y > 0 && floor - p.x.y <= frame.limit + 6 &&
                        q.x.y >= floor - 1.9f * r - frame.limit) {
                        if (!grip && q.v.y > toughness(r, floor - p.x.y)) {
                            q.count += picked;
                            picked = 0;
                            breakBall(q, n * (-1), q.v.y);
                            break;
                        }
                        hits++;
                        support = max(support, (r + grain - dist) * n.y);
                    }
                    if ((!grip || pressing) && q.count + picked < limit && fabsf(q.v.x) > 18 &&
                        fabsf(q.v.y) < 200 && fabsf(p.v.y) < 140 && n.x * q.v.x >= -32 &&
                        material.rnd() < sat((fabsf(q.v.x) + 22) * dt / space.spacing * .83f)) {
                        p.dead = true;
                        picked++;
                        continue;
                    }
                }
                Vec3 surface = q.v + cross(q.omega, n * r);
                float penetration = r + grain - dist;
                float closing = max(0.f, dot(surface - p.v, n));
                float impulse = (p.water ? .80f : .58f) * closing;
                p.x += n * min(penetration, grain * .94f);
                p.v += n * impulse;
                reaction -= n * impulse;
            }
            if (!q.count)
                continue;
            q.v += reaction * (1.f / q.count);
            if (picked) {
                float factor = float(q.count) / (q.count + picked);
                q.count += picked;
                q.r = material.packedRadius(q);
                q.v.x *= factor;
                q.v.z *= factor;
                q.omega = q.omega * (factor * r / q.r);
                q.x.y = min(q.x.y, floor - q.r);
            }
            if (hits && support > 0 && (!grip || pressing)) {
                contact = 1;
                q.x.y -= min(support * .64f, space.spacing * .35f);
                q.v.y = min(q.v.y, 0.f);
                q.bed = bed;
                q.castFrom = 0;
            }
            if (contact && (!grip || pressing)) {
                q.ground = .052f;
                if (grip)
                    q.omega.z += .91f * (q.v.x / q.r - q.omega.z);
                Vec3 slip(q.v.x - q.omega.z * q.r, 0, q.v.z + q.omega.x * q.r);
                Vec3 friction = limited(slip * (-1.f / 3.5f), dt * 1420 * frame.gravity * 1.18f);
                q.v += friction;
                q.omega += cross(Vec3(0, 1, 0), friction) * (2.5f / q.r);
                float drag =
                    dt * frame.friction * (hand.rolling == q.id && hand.stroke > 0 ? 45 : 105);
                q.v.x -= clamp(q.v.x, -drag, drag);
                q.v.z -= clamp(q.v.z, -drag, drag);
                q.v.x /= 1 + dt * (.66f + .0014f * fabsf(q.v.x));
                q.v.z /= 1 + dt * 1.8f;
            }
            if (q.ground <= 0)
                q.bed = 0;
            q.omega = q.omega * (1 / (1 + dt * (grip ? 2.f : .31f)));
            // Advect an orthonormal material basis with angular velocity.
            Vec3 rotation = q.omega * dt;
            q.axis += cross(rotation, q.axis);
            q.axis = q.axis * (1 / max(.001f, len(q.axis)));
            q.up += cross(rotation, q.up);
            q.up -= q.axis * dot(q.axis, q.up);
            q.up = q.up * (1 / max(.001f, len(q.up)));
        }
        collideBalls();
        material.balls.erase(remove_if(material.balls.begin(), material.balls.end(),
                                       [](const Globe& q) { return !q.count; }),
                             material.balls.end());
    }
};
} // namespace snowfall
