using FixedSimulations.Core;
using FixedSimulations.Data;

namespace FixedSimulations.Mcm;

// Created by McmBridge.Load. Reads the live values, players change them in the middle of a game.
internal sealed class McmSettingsReader : McmBridge
{
    internal override bool HasSettings() => MCMSettings.Instance != null;

    internal override bool Enabled() => MCMSettings.Instance?.Enabled ?? ModConfiguration.EnabledDefault;

    internal override int RefillThresholdPercent() => MCMSettings.Instance?.RefillThresholdPercent ?? ModConfiguration.RefillThresholdPercentDefault;

    internal override int ManualTotalCap() => MCMSettings.Instance?.ManualTotalCap ?? ModConfiguration.ManualTotalCapDefault;

    internal override TroopSplitRule SplitMode() => (TroopSplitRule)(MCMSettings.Instance?.SplitMode.SelectedIndex ?? (int)ModConfiguration.SplitModeDefault);

    internal override bool UseSpawnPrioritization() => MCMSettings.Instance?.UseSpawnPrioritization ?? ModConfiguration.UseSpawnPrioritizationDefault;

    internal override bool ReplicateMorale() => MCMSettings.Instance?.ReplicateMorale ?? ModConfiguration.ReplicateMoraleDefault;

    internal override bool CapField() => MCMSettings.Instance?.CapField ?? ModConfiguration.CapFieldDefault;

    internal override bool CapSiege() => MCMSettings.Instance?.CapSiege ?? ModConfiguration.CapSiegeDefault;

    internal override bool CapSallyOut() => MCMSettings.Instance?.CapSallyOut ?? ModConfiguration.CapSallyOutDefault;

    internal override bool CapRaid() => MCMSettings.Instance?.CapRaid ?? ModConfiguration.CapRaidDefault;

    internal override bool CapHideout() => MCMSettings.Instance?.CapHideout ?? ModConfiguration.CapHideoutDefault;

    internal override bool CapNaval() => MCMSettings.Instance?.CapNaval ?? ModConfiguration.CapNavalDefault;

    internal override bool RcmSimulationDamage() => MCMSettings.Instance?.RcmSimulationDamage ?? ModConfiguration.RcmSimulationDamageDefault;

    internal override bool RbmSimulationDamage() => MCMSettings.Instance?.RbmSimulationDamage ?? ModConfiguration.RbmSimulationDamageDefault;

    internal override float DamageCalibration() => MCMSettings.Instance?.DamageCalibration ?? ModConfiguration.DamageCalibrationDefault;

    internal override int HorseHitShare() => MCMSettings.Instance?.HorseHitShare ?? ModConfiguration.HorseHitShareDefault;

    internal override bool SimLeaderBonuses() => MCMSettings.Instance?.SimLeaderBonuses ?? ModConfiguration.SimLeaderBonusesDefault;

    internal override bool LearnFromBattles() => MCMSettings.Instance?.LearnFromBattles ?? ModConfiguration.LearnFromBattlesDefault;

    internal override bool CaptainBonuses() => MCMSettings.Instance?.CaptainBonuses ?? ModConfiguration.CaptainBonusesDefault;

    internal override bool PhasesEnabled() => MCMSettings.Instance?.PhasesEnabled ?? ModConfiguration.PhasesEnabledDefault;

    internal override BattleDoctrine Doctrine() => (BattleDoctrine)(MCMSettings.Instance?.Doctrine.SelectedIndex ?? (int)ModConfiguration.DoctrineDefault);

    internal override int ApproachRounds() => MCMSettings.Instance?.ApproachRounds ?? ModConfiguration.ApproachRoundsDefault;

    internal override float ChargeBonus() => MCMSettings.Instance?.ChargeBonus ?? ModConfiguration.ChargeBonusDefault;

    internal override bool TournamentBrackets() => MCMSettings.Instance?.TournamentBrackets ?? ModConfiguration.TournamentBracketsDefault;

    internal override float TournamentDecisiveness() => MCMSettings.Instance?.TournamentDecisiveness ?? ModConfiguration.TournamentDecisivenessDefault;

    internal override int TournamentTroopStrength() => MCMSettings.Instance?.TournamentTroopStrength ?? ModConfiguration.TournamentTroopStrengthDefault;

    internal override bool LogPlayerBattlesOnly() => MCMSettings.Instance?.LogPlayerBattlesOnly ?? ModConfiguration.LogPlayerBattlesOnlyDefault;

    internal override bool LoggingEnabled() => MCMSettings.Instance?.DebugLogs ?? ModConfiguration.LoggingEnabledDefault;
}
