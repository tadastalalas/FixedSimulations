using FixedSimulations.Core;
using FixedSimulations.Simulation;
using HarmonyLib;
using TaleWorlds.CampaignSystem.MapEvents;

namespace FixedSimulations.Patches;

// FS-FEATURE: Runtime state of a simulated battle removed when it ends | gate: always | Postfix: after vanilla ended the session or the battle
[HarmonyPatch]
internal static class SimulationCleanupPatches
{
    [HarmonyPostfix]
    [HarmonyPatch(typeof(MapEventSide), nameof(MapEventSide.EndSimulation))]
    private static void EndSimulationPostfix(MapEventSide __instance) => Globals.Reserves.Remove(__instance);

    [HarmonyPostfix]
    [HarmonyPatch(typeof(MapEvent), "FinalizeEventAux")]
    private static void FinishBattlePostfix(MapEvent __instance)
    {
        BattlePhases.LogBattleEnd(__instance);
        Globals.Phases.Remove(__instance);
        Globals.Reserves.Remove(__instance.AttackerSide);
        Globals.Reserves.Remove(__instance.DefenderSide);
        Globals.Morale.Remove(__instance.AttackerSide);
        Globals.Morale.Remove(__instance.DefenderSide);
        Globals.Health.Remove(__instance.AttackerSide);
        Globals.Health.Remove(__instance.DefenderSide);
        BattleCaptains.Remove(__instance);
    }
}
