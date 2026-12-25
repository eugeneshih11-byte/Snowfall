#pragma once
#include "SnowMaterial.h"
#include "SceneJobs.h"
namespace snowfall {
class SurfaceRenderer {
    const Domain& space;
    const SnowMaterial& material;
    const Frame& frame;
    const float& seconds;
    SceneJobs& jobs;

  public:
    SurfaceRenderer(const Domain& space, const SnowMaterial& material, const Frame& frame,
                    const float& seconds, SceneJobs& jobs)
        : space(space), material(material), frame(frame), seconds(seconds), jobs(jobs) {}

  private:
    // Screen-space surface reconstruction. Opaque and liquid depths are
    // accumulated separately, then bilateral filtering preserves silhouettes.
    struct Pixel {
        float ice, water, thickness, shade;
        int kind;
    };
    vector<Pixel> pixels;
    vector<float> filtered;
    // Splatting records each covered pixel once. Empty desktop regions never
    // need a filter pass. Water can also cover an already shaded snow pixel.
    vector<int> covered, wet;
    vector<uint32_t> backdrop;
    int backdropWidth = 0;
    int iw = 0, ih = 0;
    float cs = 1, sn = 0, ct = 1, st = 0, scale = 1;
    static uint32_t color(float r, float green, float blue, float alpha = 1) {
        auto byte = [](float k) { return uint32_t(clamp(k, 0.f, 255.f) + .5f); };
        alpha = sat(alpha);
        return (byte(alpha * 255) << 24) | (byte(r * alpha) << 16) | (byte(green * alpha) << 8) |
               byte(blue * alpha);
    }
    Vec3 screen(Vec3 p) const {
        if (!frame.mode)
            return {p.x * scale, (p.y + (p.z - space.depth * .5f) * .025f) * scale, p.z * scale};
        float x = p.x - space.width * .5f, y = p.y - space.height * .74f,
              z = p.z - space.depth * .5f;
        float ax = cs * x + sn * z, az = -sn * x + cs * z;
        return {iw * .5f + ax * scale, ih * .5f + (ct * y + st * az) * scale,
                (ct * az - st * y) * scale};
    }
    Vec3 local(Vec3 n) const {
        float z = n.z * ct + n.y * st;
        return {n.x * cs - z * sn, n.y * ct - n.z * st, n.x * sn + z * cs};
    }
    void line(uint32_t* out, Vec3 v0, Vec3 v1, uint32_t ink, float width = .5f) {
        Vec3 p = screen(v0), q = screen(v1);
        int n = max(1, int(max(fabsf(p.x - q.x), fabsf(p.y - q.y)) * 1.28f));
        for (int j = 0; j <= n; j++) {
            Vec3 v = p + (q - p) * (float(j) / n);
            int x = int(v.x), y = int(v.y);
            if (x >= 0 && x < iw && y >= 0 && y < ih) {
                out[x + y * iw] = ink;
                if (width > 1 && y + 1 < ih)
                    out[x + (y + 1) * iw] = ink;
            }
        }
    }
    void box(uint32_t* out) {
        if (backdropWidth != iw || backdrop.size() != size_t(ih) * iw) {
            backdropWidth = iw;
            backdrop.resize(size_t(ih) * iw);
            for (int y = 0; y < ih; y++)
                for (int x = 0; x < iw; x++) {
                    float f = max(0.f, 1 - sq((x - .46f * iw) / (.71f * iw)) -
                                           sq((y - .54f * ih) / (.73f * ih)));
                    backdrop[x + y * iw] = color(9 + 9 * f, 16 + 21 * f, 30 + 26 * f);
                }
        }
        memcpy(out, backdrop.data(), backdrop.size() * sizeof(uint32_t));
        // Analytic ray / floor intersection and soft contact shadows.
        float halfZ = .5f * (fabsf(sn) * space.width + fabsf(cs) * space.depth);
        float floorY = ih * .5f + scale * ct * space.height * .26f,
              rise = scale * max(.04f, st) * halfZ;
        int top = max(0, int(floorY - rise) - 1), end = min(ih, int(floorY + rise) + 2);
        jobs.run(max(0, (end - top + 7) / 8), iw * (end - top) > 46000, [&](int block) {
            for (int y = top + 8 * block; y < min(end, top + 8 * block + 8); y++)
                for (int x = 0; x < iw; x++) {
                    float vx = (x - iw * .5f) / scale, vy = (y - ih * .5f) / scale;
                    float vz = (vy - ct * space.height * .26f) / max(.04f, st);
                    float col = vx * cs - vz * sn + space.width * .5f,
                          z = vx * sn + vz * cs + space.depth * .5f;
                    if (col < 0 || col > space.width || z < 0 || z > space.depth)
                        continue;
                    float band = (1 - z / space.depth) * .42f + .43f;
                    float spec = frame.sun > 0 ? frame.sun * expf(-sq((col - frame.sx) / 65) -
                                                                  sq((z - space.depth * .3f) / 65))
                                               : 0;
                    float edge =
                        sat(.12f * min(min(col, space.width - col), min(z, space.depth - z)));
                    float shadow = frame.mode == 1 ? expf(-sq((col - space.width * .555f) / 30) -
                                                          sq((z - space.depth * .52f) / 24))
                                                   : 0;
                    float val = band * (.83f + .17f * edge) * (1 - .68f * shadow);
                    out[x + y * iw] = color(15 + 23 * val + 33 * spec, 26 + 46 * val + 21 * spec,
                                            38 + 52 * val + 9 * spec);
                }
        });
        uint32_t gridInk = color(42, 75, 94);
        for (int i = 1; i < 15; i++)
            line(out, Vec3(space.width * i / 15, space.height, 0),
                 Vec3(space.width * i / 15, space.height, space.depth), gridInk);
        for (int i = 1; i < 5; i++)
            line(out, Vec3(0, space.height, space.depth * i / 5),
                 Vec3(space.width, space.height, space.depth * i / 5), gridInk);
        for (int k = 0; k < 2; k++) {
            float x = k * space.width, z = k * space.depth;
            line(out, Vec3(x, space.height, 0), Vec3(x, space.height, space.depth),
                 color(91, 146, 168), 1.2f);
            line(out, Vec3(0, space.height, z), Vec3(space.width, space.height, z),
                 color(84, 139, 160));
            for (int j = 0; j < 2; j++) {
                float x2 = space.width * j;
                line(out, Vec3(x, space.height, z), Vec3(x, space.height - 64, z),
                     color(63, 105, 126));
                line(out, Vec3(x2, space.height - 64, 0), Vec3(x2, space.height - 64, space.depth),
                     color(49, 83, 103));
            }
        }
        if (frame.mode == 1 && seconds < 2.1f) {
            float x = space.width * .318f;
            line(out, {x, space.height, 0}, {x, space.height - 55, 0}, color(142, 210, 224));
            line(out, {x, space.height, space.depth}, {x, space.height - 55, space.depth},
                 color(142, 210, 224));
            line(out, {x, space.height - 55, 0}, {x, space.height - 55, space.depth},
                 color(142, 210, 224));
        }
    }
    void splat(Vec3 center, float r, int kind, float shade, const Globe* globe = nullptr) {
        Vec3 c = screen(center);
        r = max(.7f, r * scale);
        int x0 = max(0, int(c.x - r)), x1 = min(iw - 1, int(c.x + r));
        int y0 = max(0, int(c.y - r)), y1 = min(ih - 1, int(c.y + r));
        for (int y = y0; y <= y1; y++) {
            float py = y + .5f - c.y, rr = sq(r) - sq(py);
            if (rr < 0)
                continue;
            for (int x = x0; x <= x1; x++) {
                float px = x + .5f - c.x;
                float z2 = rr - sq(px);
                if (z2 < 0)
                    continue;
                int index = x + y * iw;
                auto& p = pixels[index];
                if (p.ice >= c.z + r)
                    continue;
                float z = sqrtf(z2), depth = c.z + z;
                if (kind == 1) {
                    if (depth <= p.ice)
                        continue;
                    if (p.water <= -1e5f) {
                        wet.push_back(index);
                        if (p.ice <= -1e5f)
                            covered.push_back(index);
                    }
                    p.thickness += z * 1.35f;
                    p.water = max(p.water, depth);
                } else if (depth > p.ice) {
                    if (p.ice <= -1e5f)
                        covered.push_back(index);
                    p.ice = depth;
                    p.shade = shade;
                    p.kind = kind;
                    if (globe) {
                        Vec3 n = local(Vec3(px, py, z) * (1 / r));
                        float u = dot(n, globe->axis), v = dot(n, globe->up);
                        float patch = v + .16f * sinf(6 * u) + .023f * sinf(31 * u);
                        p.shade += .07f * sinf(u * 8 + v * 5) + .035f * cosf(v * 19 + u * 14) -
                                   .115f * expf(-sq((patch + .19f) * 9));
                    }
                }
            }
        }
    }
    template <bool liquid> void smooth(int pass) {
        float cutoff = scale * space.spacing * (liquid ? 1.7f : 1.72f);
        float inverse = 1 / cutoff;
        const auto& active = liquid ? wet : covered;
        const int count = int(active.size());
        for (int k = 0; k < pass; k++) {
            int jump = frame.mode ? (k < 2 ? 1 : 2) : 1;
            int stride = (k % 2 == 0 ? 1 : iw) * jump;
            jobs.run((count + 2047) / 2048, count > 15500, [&](int block) {
                for (int slot = block * 2048; slot < min(count, block * 2048 + 2048); slot++) {
                    int i = active[slot];
                    auto& p = pixels[i];
                    float base = liquid ? p.water : p.ice;
                    int x = i % iw, y = i / iw;
                    if (y < 2 * jump || y >= ih - 2 * jump || x < 2 * jump || x >= iw - 2 * jump) {
                        filtered[i] = base;
                        continue;
                    }
                    float sum = base * 2, wt = 2;
                    for (int j = -2; j <= 2; j++)
                        if (j) {
                            Pixel& q = pixels[i + stride * j];
                            float z = liquid ? q.water : q.ice;
                            float f =
                                max(0.f, 1 - sq((z - base) * inverse)) * (abs(j) == 1 ? 1.f : .55f);
                            sum += f * z;
                            wt += f;
                        }
                    filtered[i] = sum / wt;
                }
            });
            for (int i : active) {
                float& base = liquid ? pixels[i].water : pixels[i].ice;
                base = filtered[i];
            }
        }
    }
    Vec3 normal(int index, bool water, float depth) const {
        auto delta = [&](int offset) {
            auto& p = pixels[index + offset];
            float z = water ? p.water : p.ice;
            return fabsf(z - depth) < scale * space.spacing * 1.65f ? z - depth : 0.f;
        };
        Vec3 n(delta(-1) - delta(1), delta(-iw) - delta(iw), 2);
        return n * (1 / len(n));
    }

    // Bin projected spheres into horizontal strips. Each worker owns whole
    // rows, including its depth buffer. There is no shared pixel append list.
    struct Disc {
        Vec3 center;
        float radius, shade;
        const Globe* ball;
    };
    struct DryPixel {
        float depth, shade;
    };
    vector<DryPixel> dry;
    vector<Disc> discs;
    vector<vector<int>> strips;
    bool dryVisible = false;

    void dryDesktop(uint32_t* out) {
        constexpr int rows = 12;
        const int bands = (ih + rows - 1) / rows;
        strips.resize(bands);
        for (auto& band : strips)
            band.clear();
        discs.clear();
        auto project = [&](Vec3 pos, float radius, float shade, const Globe* ball) {
            Vec3 c = screen(pos);
            float r = max(.7f, radius * scale);
            if (c.y + r < 0 || c.y - r >= ih || c.x + r < 0 || c.x - r >= iw)
                return;
            int index = int(discs.size());
            discs.push_back({c, r, shade, ball});
            for (int b = max(0, int(c.y-r)/rows); b <= min(bands-1, int(c.y+r)/rows); ++b)
                strips[b].push_back(index);
        };
        for (auto& q : material.balls)
            project(q.x, q.r, .95f, &q);
        for (auto& p : material.grains) {
            float grain = float((p.id * 266991u) % 31) * .0011f;
            float radius = space.spacing * (p.age < .16f || norm2(p.v) > sq(98.f) ? .49f : .865f);
            project(p.x, radius, .94f + grain - .092f*p.T - .054f*p.pack, nullptr);
        }
        dryVisible = !discs.empty();
        dry.resize(size_t(iw)*ih);
        jobs.run(bands, discs.size() > 500, [&](int b) {
            int first = b*rows, last = min(ih, first+rows);
            fill(dry.begin()+first*iw, dry.begin()+last*iw, DryPixel{-1e5f,0});
            for (int index : strips[b]) {
                const auto& disc = discs[index];
                const auto& c = disc.center;
                const float r = disc.radius;
                int bottom = min(last-1, int(c.y+r));
                for (int y = max(first, int(c.y-r)); y <= bottom; ++y) {
                    float py = y+.5f-c.y, rr = r*r - py*py;
                    if (rr <= 0) continue;
                    float dx = sqrtf(rr);
                    int right = min(iw-1, int(c.x+dx));
                    for (int x = max(0,int(c.x-dx)); x <= right; ++x) {
                        auto& p = dry[y*iw+x];
                        float px = x+.5f-c.x, zz = rr-px*px;
                        if (zz < 0 || p.depth >= c.z+r) continue;
                        float z = sqrtf(zz);
                        if (c.z+z <= p.depth) continue;
                        p = {c.z+z,disc.shade};
                        if (disc.ball) {
                            Vec3 n = Vec3(px,py,z)*(1/r);
                            float u = dot(n,disc.ball->axis), v = dot(n,disc.ball->up);
                            p.shade += .048f*sinf(9*u+5*v) + .024f*cosf(19*v+14*u);
                        }
                    }
                }
            }
        });
        // Read neighbouring rows only after the depth pass has joined.
        jobs.run(bands, discs.size() > 500, [&](int b) {
            if (strips[b].empty()) return;
            int bottom = min(ih,(b+1)*rows);
            for (int y=b*rows; y<bottom; ++y) {
                int above = y ? iw : 0, below = y+1<ih ? iw : 0;
                for (int x=0; x<iw; ++x) {
                    int k=y*iw+x;
                    const auto p = dry[k];
                    if (p.depth < -1e4f) continue;
                    auto slope = [&](int j) { return clamp(dry[j].depth-p.depth,-2.f,2.f); };
                    float a = slope(k-(x>0))-slope(k+(x+1<iw));
                    float d = slope(k-above)-slope(k+below);
                    float light = sat(.48f+.63f*(.974f-.39f*a-.78f*d)/sqrtf(4+a*a+d*d));
                    float noise = float(((x*378551u)^(y*999053u))&255)*.00015f-.019f;
                    float value = p.shade*(.78f+.27f*light)+noise;
                    out[k] = color(270*value-18,244*value+4,190*value+65);
                }
            }
        });
    }

  public:
    bool hasSnow() const { return dryVisible || !covered.empty(); }
    bool hasWater() const { return !wet.empty(); }
    void releaseBuffers() {
        decltype(dry){}.swap(dry);
        decltype(discs){}.swap(discs);
        decltype(strips){}.swap(strips);
        dryVisible = false;
        decltype(pixels){}.swap(pixels);
        decltype(filtered){}.swap(filtered);
        decltype(covered){}.swap(covered);
        decltype(wet){}.swap(wet);
        decltype(backdrop){}.swap(backdrop);
        backdropWidth = 0;
    }
    void render(uint32_t* out, int width, int height) {
        iw = width;
        ih = height;
        if (frame.mode) {
            cs = cosf(frame.turn);
            sn = sinf(frame.turn);
            st = sinf(frame.pitch);
            ct = cosf(frame.pitch);
            float extentZ = .5f * (fabsf(sn) * space.width + fabsf(cs) * space.depth);
            float extentX = .5f * (fabsf(cs) * space.width + fabsf(sn) * space.depth);
            float bottomMargin = st * extentZ + ct * space.height * .26f;
            scale = min(min(.46f * iw / extentX, .46f * ih / max(1.f, bottomMargin)),
                        ih / (space.height * 1.06f));
            box(out);
        } else {
            scale = float(iw) / space.width;
            memset(out, 0, size_t(iw) * ih * 4);
        }
        dryVisible = false;
        if (frame.fast && !frame.mode && frame.sun <= 0 && !material.totals.water) {
            if (!pixels.empty()) releaseBuffers();
            dryDesktop(out);
            return;
        }
        if (!dry.empty()) releaseBuffers();
        const Pixel clear{-1e5f, -1e5f, 0, 0, 0};
        if (pixels.size() != size_t(iw) * ih)
            pixels.assign(size_t(iw) * ih, clear);
        else
            for (int k : covered)
                pixels[k] = clear;
        covered.clear();
        wet.clear();
        filtered.resize(pixels.size());
        if (frame.mode == 1)
            splat(Vec3(space.width * .54f, space.height - 5, space.depth * .5f), 19, 3, .55f);
        for (auto& q : material.balls)
            splat(q.x, q.r, 2, .95f, &q);
        for (auto& p : material.grains)
            if (!p.water) {
                float grain = float((p.id * 266991u) % 31) * .0011f;
                float shade = .94f + grain - .092f * p.T - .054f * p.pack;
                splat(p.x, space.spacing * (p.age < .16f || norm2(p.v) > sq(98.f) ? .49f : .865f),
                      0, shade);
            }
        smooth<false>(frame.fast ? (frame.mode ? 4 : 2) : (frame.mode ? 8 : 4));
        bool hasWater = false;
        for (auto& p : material.grains)
            if (p.water) {
                float r = space.waterSpacing *
                          (norm2(p.v) > sq(186.f) ? .56f * sqrtf(frame.dropSize) : .98f);
                splat(p.x, r, 1, 1);
                hasWater = true;
            }
        if (hasWater)
            smooth<true>(frame.fast ? (frame.mode ? 4 : 2) : (frame.mode ? 8 : 4));
        Vec3 lightDir(-.39f, -.78f, .487f);
        float low = 0;
        if (!frame.mode && frame.sun > 0) {
            // The dominant light follows the arc. Low sun grazes the
            // snow and gives the side facing the horizon an amber rim.
            float elevation = sat(1 - frame.sy / space.height);
            low = sq(1 - elevation);
            Vec3 toward(1.85f * (frame.sx / space.width - .5f), -.12f - .82f * elevation, .45f);
            Vec3 mix = lightDir * (1 - frame.sun) + toward * (frame.sun / len(toward));
            lightDir = mix * (1 / len(mix));
        }
        const int count = int(covered.size());
        jobs.run((count + 1023) / 1024, count > 7500, [&](int block) {
            for (int slot = block * 1024; slot < min(count, block * 1024 + 1024); slot++) {
                int k = covered[slot];
                int x = k % iw, y = k / iw;
                if (x == 0 || x >= iw - 1 || y == 0 || y >= ih - 1)
                    continue;
                auto& p = pixels[k];
                uint32_t base = out[k];
                float noise = float(((x * 378551u) ^ (y * 999053u)) % 103) / 103 - .5f;
                if (p.ice > -1e5f) {
                    Vec3 n = normal(k, false, p.ice);
                    float lambert = sat(dot(n, lightDir) * .63f + .48f);
                    float gloss = sq(cube(cube(sat(dot(n, Vec3(-.20f, -.45f, .87f))))));
                    float value =
                        p.shade * (.75f + .305f * lambert) + .038f * gloss + .043f * noise;
                    float warm = frame.sun * sat(1 - fabsf(x / scale - frame.sx) / 135);
                    float amber = frame.sun * low * lambert;
                    if (p.kind == 3)
                        base = color(12 + 72 * lambert, 25 + 78 * lambert, 38 + 85 * lambert);
                    else
                        base = color(270 * value - 18 + 9 * warm + 43 * amber,
                                     244 * value + 4 - 15 * amber,
                                     190 * value + 65 - 14 * warm - 68 * amber);
                }
                if (p.water > p.ice && frame.alpha > 0) {
                    Vec3 n = normal(k, true, p.water);
                    float sheen = cube(1 - sat(n.z));
                    float thickness = 1 - expf(-p.thickness / (space.spacing * scale * 3.1f));
                    float highlight =
                        cube(sq(sq(sq(sq(sat(-.34f * n.x - .46f * n.y + .82f * n.z))))));
                    float glow = sq(sq(sq(sq(sat(.29f * n.x - .57f * n.y + .77f * n.z)))));
                    float rim = sat(.08f - .8f * n.y);
                    float lit = .19f + .58f * rim + .57f * sheen + .91f * highlight + .48f * glow;
                    float warm = frame.sun * sat(1 - fabsf(x / scale - frame.sx) / 95);
                    float spec = lit * (1 + .3f * warm);
                    float alpha = sat((.32f + .5f * thickness + .31f * sheen + .5f * highlight) *
                                      frame.alpha);
                    float red = min(255.f, 10 + 112 * spec + (19 + 82 * low) * warm);
                    float green = min(255.f, 61 + 122 * lit + 10 * warm + 30 * (1 - thickness));
                    float blue = min(255.f, 102 + 121 * lit + 31 * (1 - thickness));
                    // Premultiplied over. No screen capture or backdrop sampling.
                    float mix = 1 - alpha;
                    auto chan = [&](float c, int shift) {
                        return uint32_t(
                                   clamp(c * alpha + mix * ((base >> shift) & 255), 0.f, 255.f) +
                                   .5f)
                               << shift;
                    };
                    base = chan(255, 24) | chan(red, 16) | chan(green, 8) | chan(blue, 0);
                }
                out[k] = base;
            }
        });
    }
};
} // namespace snowfall
