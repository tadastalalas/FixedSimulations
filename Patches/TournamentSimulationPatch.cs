using FixedSimulations.Core;
using FixedSimulations.Simulation;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.CampaignSystem.TournamentGames;
using TaleWorlds.Library;

namespace FixedSimulations.Patches;

// FS-FEATURE: AI tournaments fought as a bracket | gate: setting:TournamentBrackets | Postfix: replaces only the winner, vanilla has granted the skill experience
// Postfix: vanilla loop already grants hero skill XP; only the winner selection is replaced. The tournament is still in the manager's list here.
[HarmonyPatch(typeof(TournamentManager), "SimulateTournament")]
internal static class TournamentSimulationPatch
{
    [HarmonyPostfix]
    private static void Postfix(TournamentManager __instance, MBList<CharacterObject> participants, Town town, ref CharacterObject winner)
    {
        if (!ModSettings.TournamentBrackets || participants == null || participants.Count == 0 || town?.Culture == null) return;
        winner = TournamentSimulation.Simulate(participants, town, __instance.GetTournamentGame(town)) ?? winner;
    }
}
