using System;
using System.Collections.Generic;
using FixedSimulations.Core;
using FixedSimulations.Data;
using FixedSimulations.Simulation;
using HarmonyLib;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.Core;

namespace FixedSimulations.Patches;

// FS-FEATURE: Reinforcement waves from the reserve | gate: setting:RefillThresholdPercent, only with a reserve | Postfix: refills after the strike was applied
[HarmonyPatch(typeof(MapEventSide), "ApplySimulationDamageToSelectedTroop")]
internal static class SimulationReinforcementPatch
{
    private static void Postfix(MapEventSide __instance, bool __result,
        List<UniqueTroopDescriptor> ____simulationTroopList,
        Dictionary<UniqueTroopDescriptor, MapEventParty> ____allocatedTroops)
    {
        if (!__result || ____simulationTroopList is null) return;
        if (!Globals.Reserves.TryGetValue(__instance, out SimulationReserve? reserve) || reserve.Troops.Count == 0) return;

        // TODO-FS: REAL F15: RBM field waves are synced across sides and refill each side to a FieldShare target recomputed from active + unspawned troops.
        int threshold = ModSettings.RefillThresholdPercent;
        int refillBelow = Math.Max(1, reserve.CapShare * threshold / 100);
        if (____simulationTroopList.Count >= refillBelow) return;

        IBattleObserver? observer = Globals.GetBattleObserver(__instance.MapEvent);
        List<UniqueTroopDescriptor> troops = reserve.Troops;
        int added = 0;
        while (____simulationTroopList.Count < reserve.CapShare && troops.Count > 0)
        {
            UniqueTroopDescriptor descriptor = troops[troops.Count - 1];
            troops.RemoveAt(troops.Count - 1);
            ____simulationTroopList.Add(descriptor);
            added++;
            // Announce the reinforcement exactly like vanilla AllocateTroops does, so UI counts stay correct.
            if (observer is not null && ____allocatedTroops.TryGetValue(descriptor, out MapEventParty? party))
                observer.TroopNumberChanged(__instance.MissionSide, party.Party, party.Troops[descriptor].Troop, 1);
        }
        // Fresh troops enter at base morale and pull the side average back up, like mission reinforcement waves.
        if (added > 0 && Globals.Morale.TryGetValue(__instance, out SimulationMorale? morale))
            morale.Current += (morale.Base - morale.Current) * added / ____simulationTroopList.Count;
        if (added > 0) BattlePhases.OnReinforcementWave(__instance, ____simulationTroopList, added);
        if (troops.Count == 0) Globals.Reserves.Remove(__instance);
    }
}
