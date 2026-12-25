#pragma once
#include "SceneJobs.h"
namespace snowfall {
class NeighborGrid {
    const Domain& space;
    SceneJobs& jobs;
    int nx, ny, nz;
    vector<int> grid, next;
    float h;
    float cellSize;

  public:
    float h2, invh2, k0;
    // A pair belongs to its rightmost cell. Even bands touch only their
    // own cells and the last column of the odd band to the left, and vice
    // versa. This keeps equal-and-opposite updates race-free without locks.
    struct Band {
        vector<int> cells;
        vector<Pair> dry, wet;
    };
    vector<Band> bands;
    size_t pairCount = 0, liquidCount = 0;
    NeighborGrid(const Domain& space, SceneJobs& jobs) : space(space), jobs(jobs) {
        h = 2.03f * space.spacing;
        h2 = h * h;
        invh2 = 1 / h2;
        k0 = 315.f / (64 * pi) * cube(space.waterSpacing / h);
        configure(h);
    }
    void configure(float size) {
        cellSize = size;
        nx = int(space.width / size) + 5;
        ny = int((space.height + 160) / size) + 6;
        nz = int(space.depth / size) + 5;
        grid.resize(size_t(nx) * ny * nz, -1);
        bands.resize((nx + 1) / 2);
    }
    int cell(Vec3 p) const {
        int x = clamp(int(p.x / cellSize) + 2, 1, nx - 2), y = clamp(int((p.y + 160) / cellSize) + 2, 1, ny - 2),
            z = clamp(int(p.z / cellSize) + 2, 1, nz - 2);
        return x + nx * (y + ny * z);
    }
    // Batch neighbouring parcels in memory after large bursts. Indices
    // are only used within a solve and get rebuilt immediately afterwards.
    vector<Grain> ordered;
    vector<int> offsets;
    void groupByColumn(vector<Grain>& grains) {
        auto column = [&](const Grain& p) {
            return clamp(int(p.x.x / cellSize), 0, nx - 1);
        };
        offsets.assign(nx, 0);
        for (const auto& p : grains)
            ++offsets[column(p)];
        int start = 0;
        for (int& cursor : offsets) {
            int count = cursor;
            cursor = start;
            start += count;
        }
        ordered.resize(grains.size());
        for (const auto& p : grains)
            ordered[offsets[column(p)]++] = p;
        ordered.swap(grains);
    }
    void releaseBuffers() {
        decltype(ordered){}.swap(ordered);
        decltype(offsets){}.swap(offsets);
        decltype(grid){}.swap(grid);
        decltype(next){}.swap(next);
        decltype(bands){}.swap(bands);
        pairCount = liquidCount = 0;
    }
    void rebuild(const vector<Grain>& grains, bool denseSnow = false) {
        // The dry contact kernel stops at 1.14 spacings. Retain a small
        // margin for the second projection. Liquids always use full support.
        const float size = denseSnow ? 1.22f * space.spacing : h;
        if (size != cellSize) {
            releaseBuffers();
            configure(size);
        }
        if (grid.empty()) {
            grid.resize(size_t(nx) * ny * nz, -1);
            bands.resize((nx + 1) / 2);
        }
        for (auto& band : bands) {
            for (int k : band.cells)
                grid[k] = -1;
            band.cells.clear();
            band.dry.clear();
            band.wet.clear();
        }
        next.resize(grains.size());
        for (int i = 0; i < int(grains.size()); i++) {
            auto& p = grains[i];
            if (p.dead)
                continue;
            int c = cell(p.x);
            if (grid[c] < 0)
                bands[(c % nx) / 2].cells.push_back(c);
            next[i] = grid[c];
            grid[c] = i;
        }
        // Enumerate each cell pair once. Skip all empty cell pairs before
        // entering the particle loop, including the empty sky above a ledge.
        const float dryRange = denseSnow ? sq(size) : 2.04f * space.spacing * space.spacing;
        jobs.run(int(bands.size()), grains.size() >= 2300, [&](int index) {
            auto& band = bands[index];
            for (int c : band.cells) {
                int heads[13], used = 0;
                for (int z = -1; z <= 1; z++)
                    for (int y = -1; y <= 1; y++) {
                        const int k = c + nx * (y + ny * z);
                        if (grid[k - 1] >= 0)
                            heads[used++] = grid[k - 1];
                        if ((z < 0 || (!z && y < 0)) && grid[k] >= 0)
                            heads[used++] = grid[k];
                    }
                for (int i = grid[c]; i >= 0; i = next[i]) {
                    const auto& p = grains[i];
                    for (int j = -1; j < used; j++) {
                        for (int m = j < 0 ? next[i] : heads[j]; m >= 0; m = next[m]) {
                            const auto& q = grains[m];
                            bool liquid = p.water && q.water;
                            if (norm2(p.x - q.x) < (liquid ? h2 : dryRange))
                                (liquid ? band.wet : band.dry).push_back({i, m});
                        }
                    }
                }
            }
        });
        pairCount = liquidCount = 0;
        for (auto& b : bands) {
            pairCount += b.dry.size() + b.wet.size();
            liquidCount += b.wet.size();
        }
    }
    template <class Body> void contacts(size_t count, Body body) {
        if (!count)
            return;
        for (int offset = 0; offset < 2; offset++)
            jobs.run((int(bands.size()) + 1 - offset) / 2, count >= 26000,
                     [&](int k) { body(bands[k * 2 + offset]); });
    }
};
} // namespace snowfall
