#pragma once
#include "SnowMaterial.h"
namespace snowfall {
// The desktop and both lab presets use the same material ledger.
class SceneSources {
    const Domain& space;
    SnowMaterial& material;
    const vector<Ledge>& ledges;
    Frame& frame;
    float source = 0;
    bool bottle = false;
    void tank() {
        // Water behind a gate. Snow on the far side of a granite boulder.
        if (!frame.noWater)
            material.lattice(
                Vec3(space.spacing, space.height - 46, space.spacing),
                Vec3(space.width * .318f - 2 * space.spacing, 46, space.depth - 2 * space.spacing),
                true);
        float spacing = space.spacing * 1.01f;
        for (float x = .66f * space.width; x < space.width - space.spacing; x += spacing)
            for (float z = space.spacing; z < space.depth - space.spacing; z += spacing) {
                float height = 2.5f +
                               43 * expf(-sq((x - .82f * space.width) / 37) -
                                         sq((z - .42f * space.depth) / 33)) +
                               14 * expf(-sq((x - .89f * space.width) / 25) -
                                         sq((z - .83f * space.depth) / 26));
                for (float y = 0; y < height; y += spacing)
                    material.add({x + material.signedRand() * .25f,
                                  space.height - y - space.spacing * .5f,
                                  z + material.signedRand() * .25f},
                                 {});
            }
        material.spawn({.74f * space.width, 35, space.depth * .52f}, {104, 640, -45},
                       material.units(19));
    }

  public:
    SceneSources(const Domain& space, SnowMaterial& material, Frame& frame,
                 const vector<Ledge>& ledges)
        : space(space), material(material), ledges(ledges), frame(frame) {}
    void precipitation(float dt) {
        if (frame.mode || frame.settle <= 0 || frame.sun > 0)
            return;
        float total = space.width;
        for (auto& e : ledges)
            total += max(0.f, e.x1 - e.x0);
        source += dt * total * space.depth / (space.spacing * space.spacing * space.spacing) *
                  frame.settle * (.46f + 1.63f * frame.storm);
        while (source >= 1) {
            if (!material.room(1)) {
                source -= floorf(source);
                break;
            }
            source--;
            float at = material.rnd() * total, x = at, y = space.height;
            int bed = -1;
            if (at >= space.width) {
                at -= space.width;
                for (auto& e : ledges) {
                    float size = e.x1 - e.x0;
                    if (at < size) {
                        x = e.x0 + at;
                        y = e.y;
                        bed = e.key;
                        break;
                    }
                    at -= size;
                }
            }
            if (x > space.width || x < 0 ||
                material.rnd() * (.46f + 1.63f * frame.storm) >
                    .46f + 1.63f * snowAt(space, frame, x, y))
                continue;
            float z = space.spacing * .5f + material.rnd() * (space.depth - space.spacing);
            float top = y;
            for (auto& p : material.grains)
                if (!p.dead && p.x.y <= y && p.x.y > y - frame.limit - 2 * space.spacing &&
                    fabsf(p.x.x - x) < 1.13f * space.spacing &&
                    fabsf(p.x.z - z) < 1.13f * space.spacing)
                    top = min(top, p.x.y - .5f * space.spacing);
            if (y - top >= frame.limit - space.spacing * .18f || top < space.spacing * .7f)
                continue;
            float height = 1.6f * space.spacing + material.rnd() * 3 * space.spacing;
            if (bed == -1 && material.rnd() < .035f)
                height += space.height * material.rnd() * .6f;
            float wind = snowAt(space, frame, x, y) * frame.wind * 24 * material.signedRand();
            material.add({x, top - height, z}, {wind, 16 * frame.speed, material.signedRand() * 7});
            material.grains.back().bed = bed;
        }
    }
    void applyPreset(float seconds, float requestedGravity) {
        if (frame.mode == 2) {
            // A small, repeatable powder bed for trying the desktop controls
            // without waiting for precipitation or the automatic thaw cycle.
            if (!material.totals.steps && !material.totals.added) {
                // Give the brush some real slopes, with a shallow run-up at
                // the left and deeper powder on the far side of the bed.
                for (float x = space.spacing; x < space.width - .5f * space.spacing;
                     x += space.spacing)
                    for (float z = .5f * space.spacing; z < space.depth; z += space.spacing) {
                        float depth = 9 + 2.1f * sinf(x * .062f + z * .04f) +
                                      1.4f * cosf(x * .11f - z * .08f) +
                                      11 * expf(-sq((x - space.width * .79f + .25f * z) / 49)) +
                                      3 * material.rnd();
                        for (float lift = .5f * space.spacing; lift < depth;
                             lift += space.spacing) {
                            if (!material.add({x + space.spacing * .12f * material.signedRand(),
                                               space.height - lift,
                                               z + .12f * space.spacing * material.signedRand()},
                                              {}))
                                break;
                            material.grains.back().bed = -1;
                            material.grains.back().age = .4f;
                        }
                    }
                int seed = material.units(min(13.f, frame.maxRadius));
                material.spawn({space.width * .21f, space.height - 14 - material.radius(seed),
                                space.depth * .5f},
                               {}, seed);
            }
            if (frame.reset & 2)
                material.spawn({.24f * space.width, 38, space.depth * .5f}, {120, 0, 0},
                               material.units(12));
            frame.sun = (frame.reset & 4) ? 1.f : 0.f;
            frame.sx = .5f * space.width;
            frame.sy = space.height - 40;
        } else if (frame.mode == 1) {
            if (!material.totals.steps && !material.totals.added)
                tank();
            if ((frame.reset & 2) != 0)
                material.spawn(
                    {.25f * space.width, 23, space.depth * (.33f + .34f * material.rnd())},
                    {192, 735, material.signedRand() * 97}, material.units(17));
            frame.gravity = .43f * requestedGravity;
            frame.drains = seconds >= 9.5f;
            frame.sun = sat((seconds - 4.4f) * .7f);
            frame.sx = space.width * (.83f - .065f * (seconds - 5));
            frame.sy = 33;
            frame.melt *= 1.24f;
            if (frame.reset & 4) {
                frame.sun = 1;
                frame.melt *= 1.5f;
                frame.drains = 1;
            }
            if (!bottle && seconds > 3.35f) {
                material.spawn({space.width * .22f, 32, space.depth * .57f}, {117, 660, -38},
                               material.units(15));
                bottle = 1;
            }
        }
    }
};
} // namespace snowfall
