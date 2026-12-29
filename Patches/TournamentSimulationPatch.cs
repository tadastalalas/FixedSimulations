using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.TournamentGames;
using TaleWorlds.Library;

namespace FixedSimulations.Patches;

// Postfix: vanilla loop already grants hero skill XP; only the winner selection is replaced.
[HarmonyPatch(typeof(TournamentManager), "SimulateTournament")]
internal static class TournamentSimulationPatch
{
    [HarmonyPostfix]
    private static void Postfix(MBList<CharacterObject> participants, ref CharacterObject winner)
    {
        if (participants == null || participants.Count == 0 || !(Settings.Instance?.TournamentBrackets ?? true)) return;
        winner = TournamentSimulation.Simulate(participants) ?? winner;
    }
}