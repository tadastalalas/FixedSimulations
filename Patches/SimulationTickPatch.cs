using HarmonyLib;
using TaleWorlds.CampaignSystem.GameComponents;
using TaleWorlds.Core;

namespace FixedSimulations.Patches;

// FS-FEATURE: One strike = one landed hit: 2.2× vanilla's strikes per round | gate: always | Postfix: scales vanilla's tick count
// D3 (docs/SIM_MODEL.md): a strike deals one real hit's damage, so a round needs more strikes than vanilla's bundled ones.
// REAL Rhagaea ×5 landed 2.1–2.3× the SIM's strikes (F24); 2.2 keeps battle length in rounds near the F24 build (TUNING #8).
// TODO-FS: naval battles and sea raids keep NavalDLC's own tick formula (it never calls this one): troop fights there run ~2.2× longer in rounds while ship weapons keep vanilla pace.
[HarmonyPatch(typeof(DefaultCombatSimulationModel), nameof(DefaultCombatSimulationModel.GetSimulationTicksForBattleRound))]
internal static class SimulationTickPatch
{
    private const float StrikesPerTick = 2.2f;

    private static void Postfix(ref (int defenderRounds, int attackerRounds) __result) =>
        __result = (MBRandom.RoundRandomized(__result.defenderRounds * StrikesPerTick),
            MBRandom.RoundRandomized(__result.attackerRounds * StrikesPerTick));
}