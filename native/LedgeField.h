#pragma once
#include "SnowMaterial.h"
namespace snowfall {
class LedgeField {
    struct SupportMotion {
        int key;
        float sampled, speed;
    };
    vector<SupportMotion> supports;

  public:
    vector<Ledge> ledges;
    void setLedges(const Ledge* l, int n, SnowMaterial& material, const Frame& frame,
                   float seconds) {
        if (n == int(ledges.size()) && (!n || memcmp(l, ledges.data(), n * sizeof(Ledge)) == 0))
            return;
        // Keep material in world coordinates. A surface can push up and
        // apply a bounded tangential impulse, but it cannot pull down.
        struct Move {
            int key;
            float y, dy, carry, impulse;
            bool split;
        };
        vector<Move> moves;
        vector<SupportMotion> active;
        for (int j = 0; j < n; j++) {
            const auto& edge = l[j];
            if (any_of(active.begin(), active.end(),
                       [&](const SupportMotion& m) { return m.key == edge.key; }))
                continue;
            auto old = find_if(ledges.begin(), ledges.end(),
                               [&](const Ledge& e) { return e.key == edge.key; });
            auto prior = find_if(supports.begin(), supports.end(),
                                 [&](const SupportMotion& m) { return m.key == edge.key; });
            SupportMotion motion{edge.key, seconds, 0};
            if (prior != supports.end())
                motion = *prior;
            if (old != ledges.end()) {
                float dx = fabsf(edge.span - old->span) < .6f ? edge.base - old->base : 0,
                      dy = edge.y - old->y;
                float dt = clamp(seconds - motion.sampled, .012f, .085f);
                if (seconds - motion.sampled > .15f)
                    motion.speed = 0;
                float gravity = 1420 * frame.gravity, cap = .64f * gravity * dt;
                float carry = 0, dv = 0;
                if (dx || dy || old->span != edge.span) {
                    float start = motion.speed;
                    motion.sampled = seconds;
                    motion.speed += clamp(clamp(dx / dt, -95.f, 95.f) - start, -cap, cap);
                    carry = clamp((start + motion.speed) * .5f * dt, min(0.f, dx), max(0.f, dx));
                    if (fabsf(dx) <= .5f * cap * dt)
                        carry = dx;
                    dv = clamp(dx / dt * .22f, -cap * .42f, cap * .42f);
                }
                bool split =
                    dy > max(fabsf(dx) > 2 * fabsf(dy) ? 4.f : .8f, .5f * gravity * dt * dt) ||
                    dy < -max(18.f, dt * 540);
                if (split)
                    motion.speed = 0;
                moves.push_back({edge.key, old->y, dy, carry, dv, split});
            }
            active.push_back(motion);
        }
        auto move = [&](Vec3& p, Vec3& v, int& key, bool ball, bool wet) {
            if (key <= 0)
                return;
            auto m =
                find_if(moves.begin(), moves.end(), [&](const Move& e) { return e.key == key; });
            if (m == moves.end() || m->split) {
                key = 0;
                return;
            }
            if ((!ball && fabsf(v.y) > 82) || p.y > m->y + .5f ||
                p.y < m->y - frame.limit - frame.maxRadius - 4) {
                key = 0;
                return;
            }
            float x = p.x + (ball ? 0 : m->carry * (wet ? .14f : 1.f));
            for (int j = 0; j < n; j++)
                if (l[j].key == key && x >= l[j].x0 && x <= l[j].x1 && p.z >= l[j].z0 &&
                    p.z <= l[j].z1) {
                    p.x = x;
                    p.y += min(0.f, m->dy);
                    if (ball)
                        v.x += m->impulse;
                    return;
                }
            if (!ball)
                v.x += m->impulse;
            key = 0;
        };
        for (auto& p : material.grains)
            move(p.x, p.v, p.bed, false, p.water);
        for (auto& q : material.balls)
            if (q.bed > 0) {
                move(q.x, q.v, q.bed, true, false);
                if (!q.bed)
                    q.ground = 0;
            }
        supports.swap(active);
        ledges.clear();
        if (n)
            ledges.assign(l, l + n);
    }
};
} // namespace snowfall
