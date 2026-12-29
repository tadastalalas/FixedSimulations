using System.Collections.Generic;
using FixedSimulations.Core;
using FixedSimulations.Data;
using FixedSimulations.Simulation;
using HarmonyLib;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.Core;

namespace FixedSimulations.Patches;

// FS-FEATURE: The reserve routs together with its side | gate: always, only with a reserve | Prefix: the reserve is back before vanilla routs the side
[HarmonyPatch(typeof(MapEventSide), nameof(MapEventSide.Route))]
internal static class SimulationRoutePatch
{
    // When a side breaks, vanilla routs every allocated troop. Flush our benched reserves
    // back into the fight first (announced to the UI) so rout marking, pursuit rounds and
    // scoreboard arithmetic stay exactly vanilla.
    private static void Prefix(MapEventSide __instance,
        List<UniqueTroopDescriptor> ____simulationTroopList,
        Dictionary<UniqueTroopDescriptor, MapEventParty> ____allocatedTroops)
    {
        Globals.Reserves.TryGetValue(__instance, out SimulationReserve? reserve);
        BattlePhases.OnSideRout(__instance, ____simulationTroopList?.Count ?? 0, reserve?.Troops.Count ?? 0);
        if (reserve is null || ____simulationTroopList is null) return;
        Globals.Reserves.Remove(__instance);

        IBattleObserver? observer = Globals.GetBattleObserver(__instance.MapEvent);
        List<UniqueTroopDescriptor> troops = reserve.Troops;
        for (int i = 0; i < troops.Count; i++)
        {
            ____simulationTroopList.Add(troops[i]);
            if (observer is not null && ____allocatedTroops.TryGetValue(troops[i], out MapEventParty? party))
                observer.TroopNumberChanged(__instance.MissionSide, party.Party, party.Troops[troops[i]].Troop, 1);
        }
    }
}
