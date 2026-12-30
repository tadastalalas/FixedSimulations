using System;

namespace FixedSimulations.Data;

// Shape of ModConfiguration.xml and the only place where defaults and ranges live (MCMSettings uses them too).
public class ModConfiguration
{
    public const bool EnabledDefault = true;
    public const int RefillThresholdPercentDefault = 50;
    public const int RefillThresholdPercentMin = 0;
    public const int RefillThresholdPercentMax = 90;
    public const int ManualTotalCapDefault = 0;
    public const int ManualTotalCapMin = 0;
    public const int ManualTotalCapMax = 2000;
    public const TroopSplitRule SplitModeDefault = TroopSplitRule.Auto;
    public const bool UseSpawnPrioritizationDefault = true;
    public const bool ReplicateMoraleDefault = true;
    public const bool CapFieldDefault = true;
    public const bool CapSiegeDefault = true;
    public const bool CapSallyOutDefault = true;
    public const bool CapRaidDefault = true;
    public const bool CapHideoutDefault = true;
    public const bool CapNavalDefault = true;
    public const bool RcmSimulationDamageDefault = true;
    public const bool RbmSimulationDamageDefault = true;
    public const float DamageCalibrationDefault = 1f;
    public const float DamageCalibrationMin = 0.25f;
    public const float DamageCalibrationMax = 10f;
    public const int HorseHitShareDefault = 25;
    public const int HorseHitShareMin = 0;
    public const int HorseHitShareMax = 60;
    public const bool SimLeaderBonusesDefault = false;
    public const bool LearnFromBattlesDefault = true;
    public const bool CaptainBonusesDefault = true;
    public const bool PhasesEnabledDefault = true;
    public const BattleDoctrine DoctrineDefault = BattleDoctrine.Auto;
    public const int ApproachRoundsDefault = 4;
    public const int ApproachRoundsMin = 1;
    public const int ApproachRoundsMax = 8;
    public const float ChargeBonusDefault = 0.30f;
    public const float ChargeBonusMin = 0f;
    public const float ChargeBonusMax = 1f;
    public const bool TournamentBracketsDefault = true;
    public const float TournamentDecisivenessDefault = 2f;
    public const float TournamentDecisivenessMin = 0.5f;
    public const float TournamentDecisivenessMax = 4f;
    public const int TournamentTroopStrengthDefault = 85;
    public const int TournamentTroopStrengthMin = 25;
    public const int TournamentTroopStrengthMax = 100;
    public const bool LogPlayerBattlesOnlyDefault = false;
    public const bool LoggingEnabledDefault = false;

    public GeneralSettingsSection GeneralSettings { get; set; } = new();

    public BattleTypeSettingsSection BattleTypeSettings { get; set; } = new();

    public CombatModSettingsSection CombatModSettings { get; set; } = new();

    public BattlePhaseSettingsSection BattlePhaseSettings { get; set; } = new();

    public TournamentSettingsSection TournamentSettings { get; set; } = new();

    // Always the last section.
    public TechnicalSettingsSection TechnicalSettings { get; set; } = new();

    internal void Clamp()
    {
        GeneralSettings.RefillThresholdPercent = Limit(GeneralSettings.RefillThresholdPercent, RefillThresholdPercentMin, RefillThresholdPercentMax);
        GeneralSettings.ManualTotalCap = Limit(GeneralSettings.ManualTotalCap, ManualTotalCapMin, ManualTotalCapMax);
        CombatModSettings.DamageCalibration = Limit(CombatModSettings.DamageCalibration, DamageCalibrationMin, DamageCalibrationMax, DamageCalibrationDefault);
        CombatModSettings.HorseHitShare = Limit(CombatModSettings.HorseHitShare, HorseHitShareMin, HorseHitShareMax);
        BattlePhaseSettings.ApproachRounds = Limit(BattlePhaseSettings.ApproachRounds, ApproachRoundsMin, ApproachRoundsMax);
        BattlePhaseSettings.ChargeBonus = Limit(BattlePhaseSettings.ChargeBonus, ChargeBonusMin, ChargeBonusMax, ChargeBonusDefault);
        TournamentSettings.TournamentDecisiveness = Limit(TournamentSettings.TournamentDecisiveness, TournamentDecisivenessMin, TournamentDecisivenessMax, TournamentDecisivenessDefault);
        TournamentSettings.TournamentTroopStrength = Limit(TournamentSettings.TournamentTroopStrength, TournamentTroopStrengthMin, TournamentTroopStrengthMax);
    }

    private static int Limit(int value, int min, int max) => Math.Min(Math.Max(value, min), max);

    private static float Limit(float value, float min, float max, float fallback) => float.IsNaN(value) ? fallback : Math.Min(Math.Max(value, min), max);

    public class GeneralSettingsSection
    {
        public bool Enabled { get; set; } = EnabledDefault;
        public int RefillThresholdPercent { get; set; } = RefillThresholdPercentDefault;
        public int ManualTotalCap { get; set; } = ManualTotalCapDefault;
        public TroopSplitRule SplitMode { get; set; } = SplitModeDefault;
        public bool UseSpawnPrioritization { get; set; } = UseSpawnPrioritizationDefault;
        public bool ReplicateMorale { get; set; } = ReplicateMoraleDefault;
    }

    public class BattleTypeSettingsSection
    {
        public bool CapField { get; set; } = CapFieldDefault;
        public bool CapSiege { get; set; } = CapSiegeDefault;
        public bool CapSallyOut { get; set; } = CapSallyOutDefault;
        public bool CapRaid { get; set; } = CapRaidDefault;
        public bool CapHideout { get; set; } = CapHideoutDefault;
        public bool CapNaval { get; set; } = CapNavalDefault;
    }

    public class CombatModSettingsSection
    {
        public bool RcmSimulationDamage { get; set; } = RcmSimulationDamageDefault;
        public bool RbmSimulationDamage { get; set; } = RbmSimulationDamageDefault;
        public float DamageCalibration { get; set; } = DamageCalibrationDefault;
        public int HorseHitShare { get; set; } = HorseHitShareDefault;
        public bool SimLeaderBonuses { get; set; } = SimLeaderBonusesDefault;
        public bool LearnFromBattles { get; set; } = LearnFromBattlesDefault;
        public bool CaptainBonuses { get; set; } = CaptainBonusesDefault;
    }

    public class BattlePhaseSettingsSection
    {
        public bool PhasesEnabled { get; set; } = PhasesEnabledDefault;
        public BattleDoctrine Doctrine { get; set; } = DoctrineDefault;
        public int ApproachRounds { get; set; } = ApproachRoundsDefault;
        public float ChargeBonus { get; set; } = ChargeBonusDefault;
    }

    public class TournamentSettingsSection
    {
        public bool TournamentBrackets { get; set; } = TournamentBracketsDefault;
        public float TournamentDecisiveness { get; set; } = TournamentDecisivenessDefault;
        public int TournamentTroopStrength { get; set; } = TournamentTroopStrengthDefault;
    }

    public class TechnicalSettingsSection
    {
        public bool LogPlayerBattlesOnly { get; set; } = LogPlayerBattlesOnlyDefault;

        // Always the last entry.
        public bool LoggingEnabled { get; set; } = LoggingEnabledDefault;
    }
}
