using System.Collections.Generic;
using FixedSimulations.Core;
using FixedSimulations.Data;
using FixedSimulations.Diagnostics;
using FixedSimulations.Simulation;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.CharacterDevelopment;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.Core;
using TaleWorlds.Library;

namespace FixedSimulations.Patches;

// FS-FEATURE: Battle phases: approach, contact, melee | gate: setting:PhasesEnabled | Prefix/Postfix: clock of the round, skips strikes the phase forbids, picks striker and target again
// Drives the phase engine: SimulateBattleRound is the phase clock; SimulateSingleTroopHit
// prefix gates/skips strikes ("marching troops don't fight"); SelectRandomSimulationTroop
// postfix re-rolls striker/target per phase eligibility. Single-threaded by design.
[HarmonyPatch]
internal static class SimulationPhasePatches
{
    private static PhaseState? _state;
    private static MapEventSide? _strikerSide;
    private static MapEventSide? _struckSide;
    private static TroopClass _strikerClass;
    private static TroopClass _struckClass;
    private static bool _strikeIsMissile;
    private static bool _strikeBlocked;
    private static UniqueTroopDescriptor _struckDescriptor;
    private static CharacterObject? _struckTroop;

    // Consumed by the SimulateHit Last postfix; 1.0 when phasing is inactive for this strike.
    internal static float PendingFactor = 1f;
    internal static bool StrikeIsMissile => _strikeIsMissile;
    internal static bool StrikeBlocked => _strikeBlocked;
    internal static PhaseState? State => _state;
    internal static MapEventSide? StruckSide => _struckSide;
    internal static bool TryGetStrikeClasses(out TroopClass striker, out TroopClass struck)
    {
        striker = _strikerClass;
        struck = _struckClass;
        return _state is not null;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(MapEvent), "SimulateBattleRound")]
    private static void RoundPrefix(MapEvent __instance)
    {
        BattlePhases.BeginRound(__instance);
        BattleCaptains.BeginRound(__instance);
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(MapEvent), "SimulateBattleRound")]
    private static void RoundPostfix(MapEvent __instance)
    {
        BattlePhases.EndRound(__instance);
        BattlePhases.CaptureResult(__instance);
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(MapEvent), "SimulateSingleTroopHit")]
    private static bool HitPrefix(MapEvent __instance, BattleSideEnum side)
    {
        PendingFactor = 1f;
        _strikeBlocked = false;
        _state = null;
        _struckTroop = null;
        if (!Globals.Phases.TryGetValue(__instance, out PhaseState? state)) return true;
        MapEventSide strikerSide = __instance.GetMapEventSide(side);
        if (!BattlePhases.HasEligibleStriker(state, strikerSide)) return false; // side is still marching
        _state = state;
        _strikerSide = strikerSide;
        _struckSide = strikerSide.OtherSide;
        return true;
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(MapEvent), "SimulateSingleTroopHit")]
    private static void HitPostfix()
    {
        _state = null;
        _strikerSide = null;
        _struckSide = null;
        PendingFactor = 1f;
        _strikeBlocked = false;
        StrikeBonuses.Clear();
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(MapEventSide), nameof(MapEventSide.SelectRandomSimulationTroop))]
    private static void SelectPostfix(MapEventSide __instance, ref UniqueTroopDescriptor __result,
        List<UniqueTroopDescriptor> ____simulationTroopList,
        ref int ____selectedSimulationTroopIndex,
        ref UniqueTroopDescriptor ____selectedSimulationTroopDescriptor,
        ref CharacterObject ____selectedSimulationTroop)
    {
        if (_state is null || ____simulationTroopList is null || ____simulationTroopList.Count == 0) return;
        if (____selectedSimulationTroop is null) return;
        if (__instance == _strikerSide)
            RerollStriker(__instance, ref __result, ____simulationTroopList,
                ref ____selectedSimulationTroopIndex, ref ____selectedSimulationTroopDescriptor, ref ____selectedSimulationTroop);
        else if (__instance == _struckSide)
            RerollStruck(__instance, ref __result, ____simulationTroopList,
                ref ____selectedSimulationTroopIndex, ref ____selectedSimulationTroopDescriptor, ref ____selectedSimulationTroop);
    }

    private static void RerollStriker(MapEventSide side, ref UniqueTroopDescriptor result,
        List<UniqueTroopDescriptor> list, ref int index, ref UniqueTroopDescriptor descriptor, ref CharacterObject troop)
    {
        PhaseState state = _state!;
        for (int attempt = 0; attempt < Balance.RerollAttempts; attempt++)
        {
            TroopClass cls = BattlePhases.EffectiveClass(state, troop);
            if (BattlePhases.CanStrike(state, side, cls, descriptor) && BattlePhases.AcceptStrikerMix(state, side, cls)) break;
            index = MBRandom.RandomInt(list.Count);
            descriptor = list[index];
            troop = side.GetAllocatedTroop(descriptor);
        }
        // TODO-FS: last re-roll pick is used unchecked; Approach leaks melee strikes at (1-p)^13 (p = eligible share).
        result = descriptor;
        _strikerClass = BattlePhases.EffectiveClass(state, troop);
        _strikeIsMissile = BattlePhases.IsMissileStrike(state, side, _strikerClass);
        if (_strikeIsMissile) BattlePhases.ConsumeAmmo(state, side, _strikerClass);
    }

    private static void RerollStruck(MapEventSide side, ref UniqueTroopDescriptor result,
        List<UniqueTroopDescriptor> list, ref int index, ref UniqueTroopDescriptor descriptor, ref CharacterObject troop)
    {
        PhaseState state = _state!;
        TroopClass cls = BattlePhases.EffectiveClass(state, troop);
        for (int attempt = 0; attempt < Balance.RerollAttempts; attempt++)
        {
            if (BattlePhases.MayBeStruck(state, side, cls, descriptor, _strikeIsMissile, _strikerClass)) break;
            index = MBRandom.RandomInt(list.Count);
            descriptor = list[index];
            troop = side.GetAllocatedTroop(descriptor);
            cls = BattlePhases.EffectiveClass(state, troop);
        }
        // TODO-FS: last re-roll pick is used unchecked (screening/wave rules can be bypassed).
        result = descriptor;
        _struckClass = cls;
        _struckDescriptor = descriptor;
        _struckTroop = troop;
        _strikeBlocked = _strikeIsMissile && BattlePhases.IsMissileBlocked(cls, TroopClassifier.Get(troop).HasShield);
        PendingFactor = BattlePhases.StrikeFactor(state, _strikerSide!, _strikerClass, _strikeIsMissile, cls);
    }

    // Runs while strike context is still set (inside SimulateSingleTroopHit): class tallies for the debug log
    // attribute each casualty to the right striker/victim class; the hit ledger gets the applied damage.
    [HarmonyPostfix]
    [HarmonyPatch(typeof(MapEventSide), "ApplySimulationDamageToSelectedTroop")]
    private static void CasualtyPostfix(MapEventSide __instance, bool __result)
    {
        if (_state is null || __instance != _struckSide) return;
        if (__result) BattlePhases.OnCasualty(__instance, _struckClass, _strikerClass, _strikeIsMissile);
        // Ledger: landed strikes only; the damage argument holds the HP-memory verdict by now, so log the strike's damage.
        if (FsLog.Enabled && !_strikeBlocked)
            BattlePhases.OnStrikeApplied(_state, __instance, SimulationHealthPatches.StrikeDamage, __result, _strikeIsMissile, _struckClass, _struckDescriptor, _struckTroop);
    }

    [HarmonyPostfix]
    [HarmonyPatch(typeof(MapEventSide), nameof(MapEventSide.OnTroopWounded))]
    private static void WoundedPostfix(MapEventSide __instance)
    {
        if (_state is not null && __instance == _struckSide) _state.Wounded[(int)__instance.MissionSide]++;
        else if (__instance == Globals.ArtilleryVictim && Globals.Phases.TryGetValue(__instance.MapEvent, out PhaseState? state))
            state.Wounded[(int)__instance.MissionSide]++; // siege artillery, outside strike context
    }
}
