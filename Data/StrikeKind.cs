using System;

namespace FixedSimulations.Data;

// What the bonuses of a captain depend on, next to the troops themselves.
[Flags]
internal enum StrikeKind
{
    None = 0,
    Missile = 1,
    StrikerMounted = 2,
    StruckMounted = 4,
    Naval = 8,
    Taken = 16, // the struck troop's side of the strike: less damage taken
}
