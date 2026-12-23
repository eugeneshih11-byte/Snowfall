#pragma once
#include "SnowTypes.h"
#include <type_traits>

namespace snowfall {
// Ask the compiler for each field's actual type and position. Array order
// does not define the ABI. Names identify fields even after a reordering.
template <class T> constexpr int bridgeKind() {
    static_assert(std::is_same_v<T, int> || std::is_same_v<T, float>);
    static_assert(sizeof(T) == 4);
    return std::is_same_v<T, float> ? 1 : 2;
}
inline int bridgeOffset(const char* record, const char* member, int kind) {
    struct Field {
        const char* record;
        const char* member;
        int kind;
        int offset;
    };
#define SIZE(T) {#T, "", 0, int(sizeof(T))}
#define FIELD(T, M) {#T, #M, bridgeKind<decltype(T::M)>(), int(offsetof(T, M))}
    static constexpr Field fields[] = {
        SIZE(Frame),
        FIELD(Frame, dt),
        FIELD(Frame, gravity),
        FIELD(Frame, settle),
        FIELD(Frame, depth),
        FIELD(Frame, spacing),
        FIELD(Frame, cohesion),
        FIELD(Frame, viscosity),
        FIELD(Frame, flow),
        FIELD(Frame, heat),
        FIELD(Frame, melt),
        FIELD(Frame, alpha),
        FIELD(Frame, sun),
        FIELD(Frame, sx),
        FIELD(Frame, sy),
        FIELD(Frame, storm),
        FIELD(Frame, axis),
        FIELD(Frame, width),
        FIELD(Frame, wind),
        FIELD(Frame, limit),
        FIELD(Frame, friction),
        FIELD(Frame, strength),
        FIELD(Frame, throwGain),
        FIELD(Frame, maxRadius),
        FIELD(Frame, x),
        FIELD(Frame, y),
        FIELD(Frame, dragX),
        FIELD(Frame, dragY),
        FIELD(Frame, turn),
        FIELD(Frame, pitch),
        FIELD(Frame, flakes),
        FIELD(Frame, speed),
        FIELD(Frame, dropSize),
        FIELD(Frame, loops),
        FIELD(Frame, grab),
        FIELD(Frame, merge),
        FIELD(Frame, mode),
        FIELD(Frame, reset),
        FIELD(Frame, drains),
        FIELD(Frame, gate),
        FIELD(Frame, fast),
        FIELD(Frame, noWater),
        FIELD(Frame, noSun),
        FIELD(Frame, noStorm),
        FIELD(Frame, side),
        FIELD(Frame, jolt),
        FIELD(Frame, shakeKey),
        FIELD(Frame, shakeSpeed),
        FIELD(Frame, lowSun),
        SIZE(Flight),
        FIELD(Flight, y),
        FIELD(Flight, r),
        FIELD(Flight, vx),
        FIELD(Flight, vy),
        FIELD(Flight, spin),
        FIELD(Flight, angle),
        FIELD(Flight, loose),
        FIELD(Flight, z),
        FIELD(Flight, vz),
        FIELD(Flight, wx),
        FIELD(Flight, wy),
        FIELD(Flight, inset),
        SIZE(Ledge),
        FIELD(Ledge, x0),
        FIELD(Ledge, x1),
        FIELD(Ledge, y),
        FIELD(Ledge, z0),
        FIELD(Ledge, z1),
        FIELD(Ledge, base),
        FIELD(Ledge, span),
        FIELD(Ledge, key),
        SIZE(Face),
        FIELD(Face, x),
        FIELD(Face, y),
        FIELD(Face, r),
        FIELD(Face, vx),
        FIELD(Face, vy),
        FIELD(Face, z),
        FIELD(Face, vz),
        FIELD(Face, key),
        SIZE(Stats),
        FIELD(Stats, snow),
        FIELD(Stats, water),
        FIELD(Stats, balls),
        FIELD(Stats, packed),
        FIELD(Stats, added),
        FIELD(Stats, west),
        FIELD(Stats, east),
        FIELD(Stats, broken),
        FIELD(Stats, merged),
        FIELD(Stats, thawed),
        FIELD(Stats, live),
        FIELD(Stats, steps),
        FIELD(Stats, exported),
        FIELD(Stats, removed),
        FIELD(Stats, time),
        FIELD(Stats, zmin),
        FIELD(Stats, zmax),
        FIELD(Stats, press),
        FIELD(Stats, energy),
    };
#undef FIELD
#undef SIZE
    if (!record || !member)
        return -1;
    for (const auto& field : fields) {
        if (kind == field.kind && !std::strcmp(field.record, record) &&
            !std::strcmp(field.member, member))
            return field.offset;
    }
    return -1;
}
} // namespace snowfall
