using System.Collections.Generic;
using FixedSimulations.Core;
using FixedSimulations.Data;
using FixedSimulations.Simulation;
using HarmonyLib;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Library;

namespace FixedSimulations.Patches;

// FS-FEATURE: Morale of real battles in simulated ones | gate: setting:ReplicateMorale | Postfix: sets, reads and moves the side morale; Prefix: skips the flat -3 party morale per lost round
// Replicates mission morale in simulated battles: sinks per casualty (mission casualty
// factor), rises on kills, recovers via reinforcements, and routs individual troops at
// low morale instead of only vanilla's all-at-once side rout at 0.
[HarmonyPatch]
internal static class SimulationMoralePatches
{
    [HarmonyPostfix]
    [HarmonyPatch(typeof(MapEventSide), nameof(MapEventSide.MakeReadyForSimulation))]
    private static void InitPostfix(MapEventSide __instance)
    {
        if (__instance.MapEvent is null) return;
        if (__instance.HasTroopLimit || !ModSettings.ReplicateMorale || !EngagedCapHelper.IsCapEnabledFor(__instance.MapEvent))
        {
            Globals.Morale.Remove(__instance);
            return;
        }
        Globals.BypassMoraleOverride = true;
        float baseMorale = __instance.GetSideMorale();
        Globals.BypassMoraleOverride = false;
        // AI battles re-run setup each sim session: refresh Base, keep the battered Current.
        if (Globals.Morale.TryGetValue(__instance, out SimulationMorale? state)) state.Base = baseMorale;
        else Globals.Morale[__instance] = new SimulationMorale { Base = baseMorale, Current = baseMorale };
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(MapEventSide), nameof(MapEventSide.GetSideMorale))]
    private static void MoralePostfix(MapEventSide __instance, ref float __result)
    {
        if (Globals.BypassMoraleOverride || !Globals.Morale.TryGetValue(__instance, out SimulationMorale? state)) return;
        float value = state.Current;
        MapEvent mapEvent = __instance.MapEvent;
        if (mapEvent.EventType == MapEvent.BattleTypes.Siege && (__instance.MissionSide == BattleSideEnum.Defender || mapEvent.MapEventSettlement.CurrentSiegeState == Settlement.SiegeState.InTheLordsHall))
            value = MathF.Max(value, Balance.SiegeMoraleFloor); // mirror vanilla siege floor
        __result = value;
    }

    // Vanilla bleeds -3 persistent party morale per lost round; real battles have no such
    // drain (only end-of-battle rewards). Skip-prefix is the only way to suppress it.
    [HarmonyPrefix]
    [HarmonyPatch(typeof(MapEventSide), "OnRoundEnd")]
    private static bool RoundEndPrefix(MapEventSide __instance) => !Globals.Morale.ContainsKey(__instance);

    [HarmonyPostfix]
    [HarmonyPatch(typeof(MapEventSide), "ApplySimulationDamageToSelectedTroop")]
    private static void CasualtyPostfix(MapEventSide __instance, bool __result,
        List<UniqueTroopDescriptor> ____simulationTroopList,
        Dictionary<UniqueTroopDescriptor, MapEventParty> ____allocatedTroops)
    {
        if (!__result || ____simulationTroopList is null) return;
        if (!Globals.Morale.TryGetValue(__instance, out SimulationMorale? struck)) return;

        int engaged = ____simulationTroopList.Count;
        if (engaged <= 0) return;

        // Mission casualty factor: 1 + 2 * removedRatio; reinforcements grow the denominator.
        float removedRatio = (float)__instance.TroopCasualties / (__instance.TroopCasualties + engaged);
        // Captains and banners of the strike that did it (D11).
        struck.Current = MathF.Max(0f, struck.Current - Balance.ShockPerCasualty * (1f + Balance.ShockPerShareGone * removedRatio) * StrikeBonuses.ShockFactor() / engaged);

        if (Globals.Morale.TryGetValue(__instance.OtherSide, out SimulationMorale? striker))
        {
            int strikerEngaged = __instance.OtherSide.NumRemainingSimulationTroops;
            if (strikerEngaged > 0)
                striker.Current = MathF.Min(Balance.MaxMorale, striker.Current + Balance.GainPerKill * StrikeBonuses.GainFactor() / strikerEngaged);
        }

        // Low morale: individual troops flee (per-agent panic analogue; heroes hold the line).
        // Siege defenders have no line of retreat — REAL garrisons fight to the last man.
        if (struck.Current >= Balance.RoutThreshold || engaged <= 1) return;
        if (__instance.MapEvent.IsSiegeAssault && __instance.MissionSide == BattleSideEnum.Defender) return;
        if (MBRandom.RandomFloat >= (Balance.RoutThreshold - struck.Current) / Balance.RoutThreshold) return;
        int index = MBRandom.RandomInt(engaged);
        UniqueTroopDescriptor descriptor = ____simulationTroopList[index];
        if (!____allocatedTroops.TryGetValue(descriptor, out MapEventParty? party) || party.GetTroop(descriptor).IsHero) return;
        ____simulationTroopList[index] = ____simulationTroopList[engaged - 1];
        ____simulationTroopList.RemoveAt(engaged - 1);
        __instance.OnTroopRouted(descriptor, isOrderRetreat: false);
        BattlePhases.OnMoraleRout(__instance, party.GetTroop(descriptor));
        Globals.GetBattleObserver(__instance.MapEvent)?.TroopNumberChanged(__instance.MissionSide, party.Party, party.GetTroop(descriptor), -1, 0, 0, 1);
    }
}
