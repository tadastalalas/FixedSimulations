using FixedSimulations.Core;
using FixedSimulations.Diagnostics;
using FixedSimulations.Simulation;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;

namespace FixedSimulations.Patches;

// FS-FEATURE: Skipped tournament matches use the same strength of the fighters as simulated tournaments | gate: setting:TournamentBrackets | Postfix: replaces the two numbers the skipped match is fought with
// Only skipped matches call it (1.5.7: TournamentFightMissionController.Simulate, RBM's copy of that and Arena Overhaul Redux' team tournaments),
// always with the equipment of the match. Not a patch of Simulate: RBM replaces that one, Arena Overhaul Redux counts takedowns in it.
[HarmonyPatch(typeof(CharacterObject), nameof(CharacterObject.GetSimulationAttackPower))]
internal static class CharacterObjectPatch
{
    private static void Postfix(CharacterObject __instance, ref float attackPoints, ref float defencePoints, Equipment equipment)
    {
        if (!ModSettings.TournamentBrackets || __instance == null || equipment == null) return;
        if (!TournamentHits.TryStrength(__instance, equipment, out float attack, out float defence)) return;
        if (FsLog.Enabled) FsLog.Debug($"TOURN SKIP {__instance.Name}: attack {attackPoints:F0} -> {attack:F1}, defence {defencePoints:F0} -> {defence:F0}");
        attackPoints = attack;
        defencePoints = defence;
    }
}
