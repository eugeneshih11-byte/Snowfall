#pragma once
#include "SnowMaterial.h"
namespace snowfall {
// Deliver pointer samples before each fixed step, preserving the velocity
// of a long stroke even when several steps share a desktop frame.
class BallGesture {
    const Domain& space;
    SnowMaterial& material;
    Frame& frame;
    const vector<Ledge>& ledges;
    float px = -999, py = -999, contactOffset = 0, gripX = 0, gripY = 0;
    float edgeSpeed = 0, edgeAge = 0;
    bool stillAtEdge(const Globe& q) const {
        const int side = edgeSpeed < 0 ? -1 : 1;
        if (frame.mode || (frame.gate != 2 && frame.gate != side))
            return false;
        return side < 0 ? q.x.x <= q.r + 3 && frame.dragX <= q.r + 3
                        : q.x.x >= space.width - q.r - 3 && frame.dragX >= space.width - q.r - 3;
    }
    void pushControl(float x, float y, float dt) {
        edgeAge += dt;
        float dx = x - px;
        stroke = max(0.f, stroke - dt);
        if (frame.grab != held) {
            for (auto& q : material.balls)
                if (q.id == held) {
                    if (!frame.grab && edgeSpeed && edgeAge <= .101f && stillAtEdge(q))
                        q.v.x = edgeSpeed;
                    q.v = limited(q.v * frame.throwGain, 1650);
                }
            edgeSpeed = 0;
            held = frame.grab;
            rolling = 0;
            stroke = 0;
            // The last bit of a throw must not be interpreted as a new push.
            px = x;
            py = y;
            return;
        }
        const bool moving = fabsf(dx) > .10f;
        if (!held && (moving || (stroke > 0 && rolling)) && x >= 0 && px >= 0) {
            int key = 0;
            float bed = space.height, score = 1e8f;
            auto mark = [&](int k, float y) {
                float distance = y - py;
                if (distance >= -4 && distance <= frame.limit + frame.maxRadius + 8 &&
                    distance < score) {
                    score = distance;
                    key = k;
                    bed = y;
                }
            };
            mark(-1, space.height);
            for (auto& e : ledges)
                if (px >= e.x0 && px <= e.x1)
                    mark(e.key, e.y);
            if (key && y <= bed + 5 && y >= bed - frame.limit - frame.maxRadius - 8) {
                Globe* target = nullptr;
                float best = 1e8f;
                for (auto& q : material.balls) {
                    if (!q.count || q.ground <= 0 || q.bed != key || py < q.x.y - q.r - 10)
                        continue;
                    bool driving = stroke > 0 && rolling == q.id;
                    if (!moving && !driving)
                        continue;
                    float gap = fabsf(q.x.x - px) - q.r;
                    if (gap > (driving ? 112 : 15))
                        continue;
                    float cost = gap - (driving ? 160.f : 0.f);
                    if (cost < best) {
                        best = cost;
                        target = &q;
                    }
                }
                if (!target && moving && stroke <= 0 &&
                    material.balls.size() < SnowMaterial::BallLimit) {
                    // The cursor sees the front of a projected 3D surface.
                    // Prefer the exposed grains; don't seed from the air, water
                    // or another window behind the selected strip.
                    int index = -1;
                    float cost = 1e8f;
                    for (int i = 0; i < int(material.grains.size()); i++) {
                        auto& p = material.grains[i];
                        if (p.water || p.dead || p.bed != key || p.age < .06f ||
                            fabsf(p.x.x - px) > 12 || p.x.y > bed ||
                            p.x.y < bed - frame.limit - space.spacing || fabsf(p.v.y) > 82 ||
                            py < p.x.y - 15)
                            continue;
                        float w = p.x.y + .23f * fabsf(p.x.x - px) + .27f * (space.depth - p.x.z);
                        if (w < cost) {
                            cost = w;
                            index = i;
                        }
                    }
                    if (index >= 0) {
                        Vec3 seed = material.grains[index].x;
                        int count = 0, budget = rollingLimit(bed);
                        for (auto& p : material.grains)
                            if (!p.water && !p.dead && p.bed == key &&
                                norm2(p.x - seed) < sq(2.72f * space.spacing) && p.x.y <= bed + 1 &&
                                fabsf(p.v.y) < 110 && count < budget) {
                                p.dead = true;
                                count++;
                            }
                        seed.y = min(seed.y - material.radius(count) * .75f,
                                     bed - material.radius(count));
                        target = &material.ball(seed, {}, count, false);
                        target->ground = .06f;
                        target->bed = key;
                    }
                }
                if (target) {
                    // Keep the initial contact continuous, then roll the
                    // centre under the hand. The hand can brake as well as
                    // push, but only while it is still over the snow.
                    if (rolling != target->id || stroke <= 0)
                        contactOffset = clamp(target->x.x - px, -target->r, target->r);
                    contactOffset *= expf(-fabsf(dx) / 31.f);
                    float error = px + contactOffset - target->x.x;
                    float goal =
                        clamp(dx / dt + clamp(error * 34.f, -540.f, 540.f), -1550.f, 1550.f);
                    float budget = dt * 55500.f / (1 + .27f * sq(target->r / 43));
                    float dv = clamp((goal - target->v.x) * .86f, -budget, budget);
                    target->v.x += dv;
                    target->omega.z += dv / target->r;
                    rolling = target->id;
                    // No renewal on a stationary pointer. Leaving the
                    // support or lifting the pointer permits free coasting.
                    if (moving)
                        stroke = .115f;
                }
            }
        }
        px = x;
        py = y;
    }

  public:
    // A held sphere can reach an open edge before the mouse button comes up.
    // Remember only the first impact, never the pressure of a stationary grip.
    void checkEdge(const Globe& q) {
        if (edgeSpeed && !stillAtEdge(q))
            edgeSpeed = 0;
    }
    void catchEdge(float vx) {
        if (!edgeSpeed && fabsf(vx) >= 24) {
            edgeSpeed = vx;
            edgeAge = 0;
        }
    }
    int held = 0, rolling = 0;
    float stroke = 0;
    Vec3 handVelocity;
    BallGesture(const Domain& space, SnowMaterial& material, Frame& frame,
                const vector<Ledge>& ledges)
        : space(space), material(material), frame(frame), ledges(ledges) {}
    int rollingLimit(float bed) const {
        // Leave a visible, reachable part of a ball at the top of the desktop.
        // Excess powder stays on the ledge rather than removing support.
        return material.units(min(frame.maxRadius, max(5.f, bed * .70f)));
    }
    void shakeWindow() {
        // Resolve the impulse against the old support map. At the reversal
        // some of the leading edge may already be outside the new rectangle.
        if (frame.shakeKey > 0 && frame.shakeSpeed != 0 && !frame.mode) {
            float speed = clamp(frame.shakeSpeed, -855.f, 855.f), power = fabsf(speed);
            for (auto& q : material.balls)
                if (q.bed == frame.shakeKey && q.id != held && q.id != frame.grab) {
                    q.castFrom = q.bed;
                    q.bed = 0;
                    q.ground = 0;
                    if (rolling == q.id) {
                        rolling = 0;
                        stroke = 0;
                    }
                    q.v += Vec3(.88f * speed, -52 - .30f * power, 0);
                    q.omega.z -= .31f * speed / max(1.f, q.r);
                }
            for (auto& p : material.grains)
                if (!p.water && !p.dead && p.bed == frame.shakeKey &&
                    material.rnd() < min(.95f, .17f + power / 840)) {
                    p.castFrom = p.bed;
                    p.bed = 0;
                    p.v += Vec3(speed * (.68f + .55f * material.rnd()),
                                -(45 + .31f * power) * (.68f + .77f * material.rnd()),
                                power * .14f * material.signedRand());
                }
        }
    }
    void applyJolt() {
        // A kick belongs to the input sample, never to every solver substep.
        if (frame.jolt != 0) {
            float kick = clamp(frame.jolt, -1.55f, 1.55f), power = fabsf(kick);
            for (auto& q : material.balls)
                if (q.id != frame.grab && q.id != held) {
                    q.v += Vec3(155 * kick, -228 * power, 0);
                    q.ground = 0;
                    q.bed = 0;
                }
            for (auto& p : material.grains) {
                if (!p.water && p.bed && material.rnd() > power * .64f)
                    continue;
                p.v +=
                    Vec3(kick * (82 + 137 * material.rnd()), -power * (112 + 200 * material.rnd()),
                         power * material.signedRand() * 72);
                p.bed = 0;
            }
        }
    }
    template <class Step> void walk(int steps, float tick, Step step) {
        // Input can arrive more slowly than the solver. Walk the stroke on
        // each fixed step instead of discarding a large cursor displacement.
        float startX = px, startY = py;
        bool valid =
            frame.x >= 0 && frame.x <= space.width && frame.y >= 0 && frame.y <= space.height + 5;
        if (!valid || px < 0 || px > space.width || py < 0 || py > space.height + 5 ||
            fabsf(frame.x - px) > max(320.f, steps * 62.f) ||
            fabsf(frame.y - py) > max(45.f, steps * 14.f)) {
            startX = px = frame.x;
            startY = py = frame.y;
            rolling = 0;
            stroke = 0;
        }
        const float endX = frame.dragX, endY = frame.dragY;
        const bool follow = frame.grab && frame.grab == held && steps > 0;
        float fromX = follow ? gripX : endX, fromY = follow ? gripY : endY;
        handVelocity =
            follow ? limited(Vec3(endX - fromX, endY - fromY, 0) * (1 / (steps * tick)), 1750)
                   : Vec3();
        for (int i = 1; i <= steps; i++) {
            float k = float(i) / steps;
            frame.dragX = fromX + (endX - fromX) * k;
            frame.dragY = fromY + (endY - fromY) * k;
            pushControl(startX + (frame.x - startX) * k, startY + (frame.y - startY) * k, tick);
            step(tick);
        }
        if (steps > 0) {
            gripX = endX;
            gripY = endY;
        }
    }
};
} // namespace snowfall
