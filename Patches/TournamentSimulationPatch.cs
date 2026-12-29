using FixedSimulations.Core;
using FixedSimulations.Simulation;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.TournamentGames;
using TaleWorlds.Library;

namespace FixedSimulations.Patches;

// FS-FEATURE: AI tournaments fought as a bracket | gate: setting:TournamentBrackets | Postfix: replaces only the winner, vanilla has granted the skill experience
// Postfix: vanilla loop already grants hero skill XP; only the winner selection is replaced.
[HarmonyPatch(typeof(TournamentManager), "SimulateTournament")]
internal static class TournamentSimulationPatch
{
    [HarmonyPostfix]
    private static void Postfix(MBList<CharacterObject> participants, ref CharacterObject winner)
    {
        if (participants == null || participants.Count == 0 || !ModSettings.TournamentBrackets) return;
        winner = TournamentSimulation.Simulate(participants) ?? winner;
    }
}
