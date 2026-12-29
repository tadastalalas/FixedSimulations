using System.Collections.Generic;
using FixedSimulations.Core;
using FixedSimulations.Data;
using FixedSimulations.Simulation;
using HarmonyLib;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.Core;

namespace FixedSimulations.Patches;

// FS-FEATURE: Engaged troop cap | gate: setting:Enabled and the setting of the battle type | Postfix: benches the troops above the cap
[HarmonyPatch(typeof(MapEventSide), nameof(MapEventSide.MakeReadyForSimulation))]
internal static class SimulationTroopCapPatch
{
    private static void Postfix(MapEventSide __instance, FlattenedTroopRoster? priorTroops,
        List<UniqueTroopDescriptor> ____simulationTroopList,
        Dictionary<UniqueTroopDescriptor, MapEventParty> ____allocatedTroops)
    {
        if (____simulationTroopList is null || __instance.MapEvent is null) return;
        // TODO-FS: AI battles re-run setup every round, so engaged troops refill to cap each round (no waves, no wave morale recovery).
        Globals.Reserves.Remove(__instance);
        // HasTroopLimit battles lock allocations and trim rosters permanently — never bench troops there.
        if (__instance.HasTroopLimit || !EngagedCapHelper.IsCapEnabledFor(__instance.MapEvent)) return;

        int capShare = EngagedCapHelper.ComputeCapShare(__instance, ____simulationTroopList.Count);
        if (____simulationTroopList.Count <= capShare) return;

        if (ModSettings.UseSpawnPrioritization)
            SimulationSpawnOrder.Sort(____simulationTroopList, ____allocatedTroops, priorTroops);

        SimulationReserve reserve = new() { CapShare = capShare };
        for (int i = ____simulationTroopList.Count - 1; i >= capShare; i--)
            reserve.Troops.Add(____simulationTroopList[i]);
        ____simulationTroopList.RemoveRange(capShare, ____simulationTroopList.Count - capShare);
        Globals.Reserves[__instance] = reserve;
    }
}
