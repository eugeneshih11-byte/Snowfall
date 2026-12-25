#pragma once
#include "SnowMaterial.h"
#include "NeighborGrid.h"
namespace snowfall {
// Predict positions and resolve solid contacts and liquid constraints.
// The two-phase grid is rebuilt once per fixed step, not for every iteration.
class GrainSolver {
    const Domain& space;
    SnowMaterial& material;
    const vector<Ledge>& ledges;
    const Frame& frame;
    const float& seconds;
    void project(Grain& p, float radius) {
        p.x.x = clamp(p.x.x, radius, space.width - radius);
        p.x.z = clamp(p.x.z, radius, space.depth - radius);
        if (p.x.y >= space.height - radius) {
            p.x.y = space.height - radius;
            p.bed = -1;
            p.castFrom = 0;
        }
        if (p.x.y < -140)
            p.x.y = -140;
        for (auto& e : ledges) {
            if (p.castFrom == e.key || p.x.x < e.x0 || p.x.x > e.x1 || p.x.z < e.z0 || p.x.z > e.z1)
                continue;
            // The front lip of a ledge has a row of drainage gaps. Powder
            // bridges them until it melts. Free liquid can spill in Z as
            // well as over either lateral end of the window.
            if (p.water && p.x.z > e.z1 - space.spacing * 1.05f)
                continue;
            if (p.before.y <= e.y - radius + .35f && p.x.y > e.y - radius) {
                p.x.y = e.y - radius;
                p.bed = e.key;
                p.castFrom = 0;
            }
        }
        if (frame.mode == 1) {
            // A finite-depth rock splits the stream in the inspection tank.
            Vec3 o(space.width * .54f, space.height - 5, space.depth * .50f);
            Vec3 u = p.x - o;
            float r = 19 + radius;
            if (norm2(u) < sq(r))
                p.x = o + u * (r / max(.0001f, len(u)));
            if (seconds < 2.1f && p.water && p.before.x < space.width * .318f)
                p.x.x = min(p.x.x, space.width * .318f - radius);
        }
    }
    void predict(float dt) {
        for (auto& p : material.grains) {
            if (p.dead)
                continue;
            p.age += dt;
            if (!p.water && frame.sun > 0) {
                float dx = p.x.x - frame.sx, dy = p.x.y - frame.sy;
                float heat = frame.sun * frame.melt;
                float sunward = 1 / (1 + sq(dx / (space.width * .21f)));
                float close = sat(1 - sqrtf(dx * dx + dy * dy) / 105);
                p.T += dt * heat * (.078f + .138f * sunward + 1.25f * sq(close) * frame.heat);
                // Vary exposure across grains so the illuminated edge
                // retreats progressively instead of thawing a whole row.
                float exposure = .48f + .52f * ((p.id * 2654435761u) >> 24) / 255.f;
                p.T += dt * frame.melt * lowLight(space, frame, p.x) * 4.85f * exposure;
                if (p.T >= 1) {
                    material.totals.thawed++;
                    if (frame.noWater) {
                        p.dead = true;
                        material.totals.removed++;
                        continue;
                    }
                    p.water = true;
                    p.bed = 0;
                }
            }
            p.before = p.x;
            p.v.y += dt * 1420 * frame.gravity * (p.water ? 1.f : .997f);
            if (frame.side != 0) {
                float shear = frame.side;
                if (!p.water && p.bed)
                    shear -= clamp(shear, -.26f * frame.gravity, .26f * frame.gravity);
                p.v.x += dt * 1420 * shear;
            }
            if (!p.water && p.age < .55f) {
                p.v.x += dt * frame.wind * snowAt(space, frame, p.x.x, p.x.y) * 42;
                p.v = p.v * (1 / (1 + .55f * dt));
            }
            if (p.water && p.x.y > space.height - 1.4f * space.spacing && frame.drains) {
                float side =
                    clamp((p.x.x - space.width * .5f) / max(space.spacing, space.width * .08f),
                          -1.f, 1.f);
                p.v.x += dt * (frame.flow * .85f * side - p.v.x) * 3.3f;
            }
            if (p.water && p.x.y < space.height - 2 * space.spacing)
                for (auto& e : ledges) {
                    if (p.x.x >= e.x0 && p.x.x <= e.x1 && p.x.y < e.y &&
                        p.x.y > e.y - 2.2f * space.spacing)
                        p.v.z += dt * (frame.flow * .30f - p.v.z) * 4.1f;
                }
            if (p.water && (fabsf(p.v.y) > 95 || p.v.x * p.v.x > 7000))
                p.bed = 0;
            p.x += limited(p.v, 1550) * dt;
            project(p, (p.water ? space.waterSpacing : space.spacing) * .5f);
        }
    }
    // Density >= rest density activates the unilateral incompressibility
    // constraint. Each pair contributes equal and opposite corrections.
    void constraints() {
        const float rest = space.waterSpacing / space.spacing;
        for (auto& p : material.grains) {
            p.dp = Vec3();
            if (p.water) {
                p.rho = grid.k0;
                p.grad = Vec3();
                p.gg = 0;
            }
        }
        grid.contacts(grid.liquidCount, [&](NeighborGrid::Band& band) {
            for (auto pair : band.wet) {
                auto& p = material.grains[pair.i];
                auto& q = material.grains[pair.j];
                Vec3 delta = p.x - q.x;
                float rr = norm2(delta);
                float w = max(0.f, 1 - rr * grid.invh2), u = grid.k0 * w * w;
                p.rho += u * w;
                q.rho += u * w;
                Vec3 grad = delta * (-6 * grid.invh2 * u);
                p.grad += grad;
                q.grad -= grad;
                float n = norm2(grad);
                p.gg += n;
                q.gg += n;
            }
        });
        if (grid.liquidCount)
            for (auto& p : material.grains)
                if (p.water) {
                    float pressure = max(p.rho - 1, 0.f);
                    p.lambda = -pressure / (norm2(p.grad) + p.gg + .02f * grid.invh2);
                    material.totals.press = max(material.totals.press, pressure);
                }
        grid.contacts(grid.pairCount, [&](NeighborGrid::Band& band) {
            for (auto pair : band.wet) {
                auto& p = material.grains[pair.i];
                auto& q = material.grains[pair.j];
                Vec3 delta = p.x - q.x;
                float rr = norm2(delta);
                if (rr < 1e-12f) {
                    delta = Vec3(.00011f, .0002f, .00017f);
                    rr = norm2(delta);
                }
                float w = max(0.f, 1 - rr * grid.invh2);
                Vec3 dp = delta * (-6 * grid.invh2 * grid.k0 * w * w * (p.lambda + q.lambda));
                // A short-range core suppresses pairing at a free surface.
                if (rr < sq(space.waterSpacing * .76f))
                    dp += delta * (.38f * (space.waterSpacing * .76f / sqrtf(rr) - 1));
                else if (rr > sq(space.waterSpacing) && rr < sq(space.waterSpacing * 1.62f))
                    dp -= delta * (.0014f * frame.viscosity * (1 - rr * grid.invh2));
                p.dp += dp;
                q.dp -= dp;
            }
            for (auto pair : band.dry) {
                auto& p = material.grains[pair.i];
                auto& q = material.grains[pair.j];
                if ((p.castFrom && p.castFrom == q.bed) || (q.castFrom && q.castFrom == p.bed))
                    continue;
                Vec3 delta = p.x - q.x;
                float rr = norm2(delta);
                if (rr < 1e-12f) {
                    delta = Vec3(.00011f, .0002f, .00017f);
                    rr = norm2(delta);
                }
                if (rr > sq(space.spacing * 1.14f))
                    continue;
                float dist = sqrtf(rr);
                bool snow = !p.water && !q.water;
                float gap =
                    space.spacing * (snow ? 1 - .045f * (p.pack + q.pack) : (.5f + .5f * rest));
                float overlap = gap - dist;
                Vec3 n = delta * (1 / dist);
                if (overlap > 0) {
                    Vec3 dp = n * (overlap * (snow ? .31f : .36f));
                    if (snow) {
                        Vec3 change = (p.x - p.before) - (q.x - q.before);
                        Vec3 shear = change - n * dot(change, n);
                        dp -= limited(shear * .28f, overlap * .31f * frame.friction);
                        if (overlap > .115f * space.spacing) {
                            p.pack = min(1.f, p.pack + .016f);
                            q.pack = min(1.f, q.pack + .016f);
                        }
                    }
                    p.dp += dp;
                    q.dp -= dp;
                    if (p.bed && !q.bed && n.y > .27f)
                        q.bed = p.bed;
                    if (q.bed && !p.bed && n.y < -.27f)
                        p.bed = q.bed;
                } else if (snow && dist < gap * 1.14f && norm2(p.v - q.v) < 4900) {
                    // Short-range wet-snow cohesion. High strain breaks a bond.
                    float bond = .052f * frame.cohesion * (1 + .31f * (p.T + q.T));
                    Vec3 dp = n * (overlap * bond);
                    p.dp += dp;
                    q.dp -= dp;
                }
            }
        });
        for (auto& p : material.grains)
            if (!p.dead) {
                p.x += limited(p.dp, space.spacing * .24f);
                project(p, (p.water ? space.waterSpacing : space.spacing) * .5f);
            }
    }
    void correct(float dt) {
        for (auto& p : material.grains)
            if (!p.dead) {
                p.v = limited((p.x - p.before) * (1 / dt), 1580);
                if (!p.water && p.bed && fabsf(p.v.y) < 50) {
                    float drag = 1 / (1 + dt * (fabsf(p.v.y) < 10 ? 14 : 6));
                    p.v.x *= drag;
                    p.v.z *= drag;
                }
                p.dp = Vec3();
            }
        grid.contacts(grid.pairCount, [&](NeighborGrid::Band& band) {
            for (auto* list : {&band.dry, &band.wet})
                for (auto pair : *list) {
                    auto& p = material.grains[pair.i];
                    auto& q = material.grains[pair.j];
                    float w = max(0.f, 1 - norm2(p.x - q.x) * grid.invh2);
                    if (w <= 0)
                        continue;
                    float c = p.water && q.water ? .017f * frame.viscosity
                                                 : (p.water || q.water ? .014f : .052f);
                    Vec3 exchange = (q.v - p.v) * (c * w * w);
                    p.dp += exchange;
                    q.dp -= exchange;
                    if (p.water != q.water && frame.sun > 0) {
                        auto& ice = p.water ? q : p;
                        ice.T += dt * w * .021f * frame.melt * frame.sun;
                    }
                }
        });
        for (auto& p : material.grains)
            if (!p.dead) {
                p.v += limited(p.dp, 168);
                if (p.water && frame.drains && p.x.y >= space.height - space.waterSpacing * .88f) {
                    if (p.x.x < 1.24f * space.spacing) {
                        material.totals.west++;
                        p.dead = true;
                    } else if (p.x.x > space.width - 1.24f * space.spacing) {
                        material.totals.east++;
                        p.dead = true;
                    }
                }
            }
        material.grains.erase(remove_if(material.grains.begin(), material.grains.end(),
                                        [](const Grain& p) { return p.dead; }),
                              material.grains.end());
    }

  public:
    NeighborGrid grid;
    GrainSolver(const Domain& space, SnowMaterial& material, const vector<Ledge>& ledges,
                const Frame& frame, const float& seconds, SceneJobs& jobs)
        : space(space), material(material), ledges(ledges), frame(frame), seconds(seconds),
          grid(space, jobs) {}
    void advance(float dt) {
        predict(dt);
        const bool denseSnow = frame.fast && !frame.mode && frame.sun <= 0 &&
                               !material.totals.water && material.grains.size() >= 6000;
        if (denseSnow && material.totals.steps % 12 == 0)
            grid.groupByColumn(material.grains);
        grid.rebuild(material.grains, denseSnow);
        for (int k = 0; k < frame.loops; k++)
            constraints();
        correct(dt);
    }
};
} // namespace snowfall
