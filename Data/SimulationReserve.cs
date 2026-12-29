using System.Collections.Generic;
using TaleWorlds.Core;

namespace FixedSimulations.Data;

// Benched troops of one side in a simulated battle.
internal sealed class SimulationReserve
{
    internal int CapShare;
    // Ordered worst-to-best: pop from the end to reinforce highest-priority troops first.
    internal readonly List<UniqueTroopDescriptor> Troops = [];
}
