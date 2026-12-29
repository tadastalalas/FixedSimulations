using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.GameComponents;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.Core;
using TaleWorlds.Library;

namespace FixedSimulations.Patches;

// FS-FEATURE: SIM hit = one landed hit through the active damage model | gate: always | Postfix: First stashes vanilla's number, Last rebuilds the hit
// Each simulated hit lands on a random body zone through the active damage model (RCM, RBM Combat, else Vanilla):
// weapon, skill, armor and body part like a mission hit. Vanilla's tier-based number is not used; its leader bonus
// (battle advantage, simulation perks, leader power) applies only with SimLeaderBonuses. The First postfix stashes
// vanilla's number before other mods' postfixes run, so their bonuses carry over as a ratio.
[HarmonyPatch(typeof(DefaultCombatSimulationModel), nameof(DefaultCombatSimulationModel.SimulateHit),
    typeof(CharacterObject), typeof(CharacterObject), typeof(PartyBase), typeof(PartyBase),
    typeof(float), typeof(MapEvent), typeof(float), typeof(float))]
internal static class SimulationHitRcmPatches
{
    // Heavy hit: ≥ 0.65 × the victim's max HP (xHeavyShare in SIM and REAL logs). Capped each strike until HP memory (D8, TUNING #9).
    internal const float HeavyHitFraction = 0.65f;
    // Real landed hits average about half the model's ideal hit (sweet spot, full swing, launch speed):
    // Rhagaea REAL dmg/hit 30.4 / 32.2 vs model hit 57.6–58.3 / 64.7–66.2 (F23, TUNING #6).
    internal const float HitQuality = 0.51f;
    // DefaultCombatSimulationModel: troop power ratio exponent; morale factor (neutral 50, 0.5 % per point).
    private const float VanillaPowerExponent = 0.7f;
    private const float VanillaMoraleNeutral = 50f;
    private const float VanillaMoralePerPoint = 0.005f;

    private static float _vanillaResult;
    private static float _vanillaFactors;

    // Diagnostics: mirrors the model selection in ZoneTableFor.
    internal static string DamageModelName =>
        (Settings.Instance?.RcmSimulationDamage ?? true) && RcmBridge.IsActive ? "RCM"
        : (Settings.Instance?.RbmSimulationDamage ?? true) && RbmBridge.IsCombatActive ? "RBM"
        : "Vanilla";

    // The active damage model's table for this pair; null when the Vanilla model failed (vanilla's number stands).
    internal static ZoneTable? ZoneTableFor(CharacterObject striker, CharacterObject struck)
    {
        if ((Settings.Instance?.RcmSimulationDamage ?? true) && RcmBridge.IsActive) return RcmSimulationModel.GetZoneTable(striker, struck);
        return (Settings.Instance?.RbmSimulationDamage ?? true) && RbmBridge.IsCombatActive
            ? RbmSimulationModel.GetZoneTable(striker, struck)
            : VanillaSimulationModel.GetZoneTable(striker, struck);
    }

    [HarmonyPostfix]
    [HarmonyPriority(Priority.First)]
    private static void CaptureVanilla(ref ExplainedNumber __result)
    {
        _vanillaResult = __result.ResultNumber;
        _vanillaFactors = __result.SumOfFactors;
    }

    [HarmonyPostfix]
    [HarmonyPriority(Priority.Last)]
    private static void ApplyRcm(ref ExplainedNumber __result, CharacterObject strikerTroop, CharacterObject struckTroop,
        PartyBase strikerParty, PartyBase struckParty, float strikerAdvantage, float strikerSideMorale, float struckSideMorale)
    {
        if (strikerTroop is null || struckTroop is null) return;
        if (SimulationPhasePatches.StrikeBlocked)
        {
            __result = new ExplainedNumber(0f); // stopped by a shield: vanilla skips a hit of 0 (TUNING #10)
            if (DebugLog.Enabled && SimulationPhasePatches.State is PhaseState bs && SimulationPhasePatches.StruckSide is MapEventSide bss
                && SimulationPhasePatches.TryGetStrikeClasses(out _, out TroopClass blockedClass))
                BattlePhases.OnBlocked(bs, bss, blockedClass);
            return;
        }
        float phaseFactor = SimulationPhasePatches.PendingFactor;
        ZoneTable? table = ZoneTableFor(strikerTroop, struckTroop);
        float hit = table is not null ? table.Sample(MBRandom.RandomFloat) * HitQuality : _vanillaResult; // failed model: vanilla's own number
        float leader = table is not null && (Settings.Instance?.SimLeaderBonuses ?? false)
            ? LeaderBonus(strikerParty, struckParty, strikerAdvantage, strikerSideMorale, struckSideMorale)
            : 1f;
        float calibration = Settings.Instance?.RcmCalibration ?? 1f;
        // Bonuses other mods added after the stash (BetterAttributes' hero bonus) carry over as a multiplier.
        float foreign = _vanillaResult > 0f ? __result.ResultNumber / _vanillaResult : 1f;
        float raw = hit * leader * foreign * calibration * phaseFactor;
        __result = new ExplainedNumber(MathF.Max(raw, 1f)); // no cap: HP memory decides downs (D8)
        if (DebugLog.Enabled && SimulationPhasePatches.State is PhaseState ps && SimulationPhasePatches.StruckSide is MapEventSide ss
            && SimulationPhasePatches.TryGetStrikeClasses(out _, out TroopClass struck))
            BattlePhases.OnHit(ps, ss, __result.ResultNumber, struck, SimulationPhasePatches.StrikeIsMissile,
                hit, leader, foreign, phaseFactor, raw >= SimulationHealthPatches.MaxHpOf(ss, struckTroop, struckParty) * HeavyHitFraction, raw < 1f);
    }

    // Vanilla's simulation-only leader bonus: battle advantage (Tactics, Pre-Battle Maneuvers, ...), simulation perk
    // factors (vanilla's factors minus its morale term) and the leaders' power modifiers (as in troop power).
    private static float LeaderBonus(PartyBase strikerParty, PartyBase struckParty, float strikerAdvantage, float strikerSideMorale, float struckSideMorale)
    {
        float morale = (MathF.Min(strikerSideMorale - VanillaMoraleNeutral, 0f) - MathF.Max(struckSideMorale - VanillaMoraleNeutral, 0f)) * VanillaMoralePerPoint;
        float perks = MathF.Max(1f + _vanillaFactors - morale, 0f);
        float strikerLeader = 1f + (strikerParty?.MapEventSide?.LeaderParty?.LeaderHero?.PowerModifier ?? 0f);
        float struckLeader = 1f + (struckParty?.MapEventSide?.LeaderParty?.LeaderHero?.PowerModifier ?? 0f);
        return strikerAdvantage * perks * MathF.Pow(strikerLeader / MathF.Max(struckLeader, 0.01f), VanillaPowerExponent);
    }
}