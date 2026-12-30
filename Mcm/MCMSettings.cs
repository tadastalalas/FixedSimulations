using FixedSimulations.Core;
using FixedSimulations.Data;
using MCM.Abstractions.Attributes;
using MCM.Abstractions.Attributes.v2;
using MCM.Abstractions.Base.Global;
using MCM.Common;

namespace FixedSimulations.Mcm;

// Compiled into FixedSimulations.MCM.dll (Mcm.targets), which is loaded only when MCM is active. MCM types belong only in this folder.
// Released: the Id and the property names. Changing one resets the players' saved value.
internal class MCMSettings : AttributeGlobalSettings<MCMSettings>
{
    private const string SaveFormat = "json2";
    private const string PercentFormat = "0 '%'";
    private const string OneDecimalFormat = "0.0";
    private const string TwoDecimalsFormat = "0.00";

    public override string Id => ModInfo.ModuleId;

    public override string DisplayName => Texts.ModName.ToString();

    public override string FolderName => ModInfo.ModuleId;

    public override string FormatType => SaveFormat;

    #region General
    [SettingPropertyBool(Texts.Ids.Enabled, Order = 0, RequireRestart = false, HintText = Texts.Ids.EnabledHint)]
    [SettingPropertyGroup(Texts.Ids.GroupGeneral, GroupOrder = 0)]
    public bool Enabled { get; set; } = ModConfiguration.EnabledDefault;

    [SettingPropertyInteger(Texts.Ids.RefillThresholdPercent, ModConfiguration.RefillThresholdPercentMin, ModConfiguration.RefillThresholdPercentMax, PercentFormat, Order = 1, RequireRestart = false, HintText = Texts.Ids.RefillThresholdPercentHint)]
    [SettingPropertyGroup(Texts.Ids.GroupGeneral, GroupOrder = 0)]
    public int RefillThresholdPercent { get; set; } = ModConfiguration.RefillThresholdPercentDefault;

    [SettingPropertyInteger(Texts.Ids.ManualTotalCap, ModConfiguration.ManualTotalCapMin, ModConfiguration.ManualTotalCapMax, Order = 2, RequireRestart = false, HintText = Texts.Ids.ManualTotalCapHint)]
    [SettingPropertyGroup(Texts.Ids.GroupGeneral, GroupOrder = 0)]
    public int ManualTotalCap { get; set; } = ModConfiguration.ManualTotalCapDefault;

    [SettingPropertyDropdown(Texts.Ids.SplitMode, Order = 3, RequireRestart = false, HintText = Texts.Ids.SplitModeHint)]
    [SettingPropertyGroup(Texts.Ids.GroupGeneral, GroupOrder = 0)]
    public Dropdown<string> SplitMode { get; set; } = new([Texts.Ids.Auto, Texts.Ids.SplitVanilla, Texts.Ids.SplitEqual], (int)ModConfiguration.SplitModeDefault);

    [SettingPropertyBool(Texts.Ids.UseSpawnPrioritization, Order = 4, RequireRestart = false, HintText = Texts.Ids.UseSpawnPrioritizationHint)]
    [SettingPropertyGroup(Texts.Ids.GroupGeneral, GroupOrder = 0)]
    public bool UseSpawnPrioritization { get; set; } = ModConfiguration.UseSpawnPrioritizationDefault;

    [SettingPropertyBool(Texts.Ids.ReplicateMorale, Order = 5, RequireRestart = false, HintText = Texts.Ids.ReplicateMoraleHint)]
    [SettingPropertyGroup(Texts.Ids.GroupGeneral, GroupOrder = 0)]
    public bool ReplicateMorale { get; set; } = ModConfiguration.ReplicateMoraleDefault;
    #endregion

    #region BattleTypes
    [SettingPropertyBool(Texts.Ids.CapField, Order = 0, RequireRestart = false)]
    [SettingPropertyGroup(Texts.Ids.GroupBattleTypes, GroupOrder = 1)]
    public bool CapField { get; set; } = ModConfiguration.CapFieldDefault;

    [SettingPropertyBool(Texts.Ids.CapSiege, Order = 1, RequireRestart = false)]
    [SettingPropertyGroup(Texts.Ids.GroupBattleTypes, GroupOrder = 1)]
    public bool CapSiege { get; set; } = ModConfiguration.CapSiegeDefault;

    [SettingPropertyBool(Texts.Ids.CapSallyOut, Order = 2, RequireRestart = false)]
    [SettingPropertyGroup(Texts.Ids.GroupBattleTypes, GroupOrder = 1)]
    public bool CapSallyOut { get; set; } = ModConfiguration.CapSallyOutDefault;

    [SettingPropertyBool(Texts.Ids.CapRaid, Order = 3, RequireRestart = false)]
    [SettingPropertyGroup(Texts.Ids.GroupBattleTypes, GroupOrder = 1)]
    public bool CapRaid { get; set; } = ModConfiguration.CapRaidDefault;

    [SettingPropertyBool(Texts.Ids.CapHideout, Order = 4, RequireRestart = false, HintText = Texts.Ids.CapHideoutHint)]
    [SettingPropertyGroup(Texts.Ids.GroupBattleTypes, GroupOrder = 1)]
    public bool CapHideout { get; set; } = ModConfiguration.CapHideoutDefault;

    [SettingPropertyBool(Texts.Ids.CapNaval, Order = 5, RequireRestart = false)]
    [SettingPropertyGroup(Texts.Ids.GroupBattleTypes, GroupOrder = 1)]
    public bool CapNaval { get; set; } = ModConfiguration.CapNavalDefault;
    #endregion

    #region CombatMods
    [SettingPropertyBool(Texts.Ids.RcmSimulationDamage, Order = 0, RequireRestart = false, HintText = Texts.Ids.RcmSimulationDamageHint)]
    [SettingPropertyGroup(Texts.Ids.GroupCombatMods, GroupOrder = 2)]
    public bool RcmSimulationDamage { get; set; } = ModConfiguration.RcmSimulationDamageDefault;

    [SettingPropertyBool(Texts.Ids.RbmSimulationDamage, Order = 1, RequireRestart = false, HintText = Texts.Ids.RbmSimulationDamageHint)]
    [SettingPropertyGroup(Texts.Ids.GroupCombatMods, GroupOrder = 2)]
    public bool RbmSimulationDamage { get; set; } = ModConfiguration.RbmSimulationDamageDefault;

    [SettingPropertyFloatingInteger(Texts.Ids.DamageCalibration, ModConfiguration.DamageCalibrationMin, ModConfiguration.DamageCalibrationMax, TwoDecimalsFormat, Order = 2, RequireRestart = false, HintText = Texts.Ids.DamageCalibrationHint)]
    [SettingPropertyGroup(Texts.Ids.GroupCombatMods, GroupOrder = 2)]
    public float DamageCalibration { get; set; } = ModConfiguration.DamageCalibrationDefault;

    [SettingPropertyInteger(Texts.Ids.HorseHitShare, ModConfiguration.HorseHitShareMin, ModConfiguration.HorseHitShareMax, PercentFormat, Order = 3, RequireRestart = false, HintText = Texts.Ids.HorseHitShareHint)]
    [SettingPropertyGroup(Texts.Ids.GroupCombatMods, GroupOrder = 2)]
    public int HorseHitShare { get; set; } = ModConfiguration.HorseHitShareDefault;

    [SettingPropertyBool(Texts.Ids.SimLeaderBonuses, Order = 4, RequireRestart = false, HintText = Texts.Ids.SimLeaderBonusesHint)]
    [SettingPropertyGroup(Texts.Ids.GroupCombatMods, GroupOrder = 2)]
    public bool SimLeaderBonuses { get; set; } = ModConfiguration.SimLeaderBonusesDefault;

    [SettingPropertyBool(Texts.Ids.LearnFromBattles, Order = 5, RequireRestart = false, HintText = Texts.Ids.LearnFromBattlesHint)]
    [SettingPropertyGroup(Texts.Ids.GroupCombatMods, GroupOrder = 2)]
    public bool LearnFromBattles { get; set; } = ModConfiguration.LearnFromBattlesDefault;

    [SettingPropertyBool(Texts.Ids.CaptainBonuses, Order = 6, RequireRestart = false, HintText = Texts.Ids.CaptainBonusesHint)]
    [SettingPropertyGroup(Texts.Ids.GroupCombatMods, GroupOrder = 2)]
    public bool CaptainBonuses { get; set; } = ModConfiguration.CaptainBonusesDefault;
    #endregion

    #region Phases
    [SettingPropertyBool(Texts.Ids.PhasesEnabled, Order = 0, RequireRestart = false, HintText = Texts.Ids.PhasesEnabledHint)]
    [SettingPropertyGroup(Texts.Ids.GroupPhases, GroupOrder = 3)]
    public bool PhasesEnabled { get; set; } = ModConfiguration.PhasesEnabledDefault;

    [SettingPropertyDropdown(Texts.Ids.Doctrine, Order = 1, RequireRestart = false, HintText = Texts.Ids.DoctrineHint)]
    [SettingPropertyGroup(Texts.Ids.GroupPhases, GroupOrder = 3)]
    public Dropdown<string> Doctrine { get; set; } = new([Texts.Ids.Auto, Texts.Ids.DoctrineVanilla, Texts.Ids.DoctrineRbm], (int)ModConfiguration.DoctrineDefault);

    [SettingPropertyInteger(Texts.Ids.ApproachRounds, ModConfiguration.ApproachRoundsMin, ModConfiguration.ApproachRoundsMax, Order = 2, RequireRestart = false, HintText = Texts.Ids.ApproachRoundsHint)]
    [SettingPropertyGroup(Texts.Ids.GroupPhases, GroupOrder = 3)]
    public int ApproachRounds { get; set; } = ModConfiguration.ApproachRoundsDefault;

    [SettingPropertyFloatingInteger(Texts.Ids.ChargeBonus, ModConfiguration.ChargeBonusMin, ModConfiguration.ChargeBonusMax, TwoDecimalsFormat, Order = 3, RequireRestart = false, HintText = Texts.Ids.ChargeBonusHint)]
    [SettingPropertyGroup(Texts.Ids.GroupPhases, GroupOrder = 3)]
    public float ChargeBonus { get; set; } = ModConfiguration.ChargeBonusDefault;
    #endregion

    #region Tournaments
    [SettingPropertyBool(Texts.Ids.TournamentBrackets, Order = 0, RequireRestart = false, HintText = Texts.Ids.TournamentBracketsHint)]
    [SettingPropertyGroup(Texts.Ids.GroupTournaments, GroupOrder = 4)]
    public bool TournamentBrackets { get; set; } = ModConfiguration.TournamentBracketsDefault;

    [SettingPropertyFloatingInteger(Texts.Ids.TournamentDecisiveness, ModConfiguration.TournamentDecisivenessMin, ModConfiguration.TournamentDecisivenessMax, OneDecimalFormat, Order = 1, RequireRestart = false, HintText = Texts.Ids.TournamentDecisivenessHint)]
    [SettingPropertyGroup(Texts.Ids.GroupTournaments, GroupOrder = 4)]
    public float TournamentDecisiveness { get; set; } = ModConfiguration.TournamentDecisivenessDefault;

    [SettingPropertyInteger(Texts.Ids.TournamentTroopStrength, ModConfiguration.TournamentTroopStrengthMin, ModConfiguration.TournamentTroopStrengthMax, PercentFormat, Order = 2, RequireRestart = false, HintText = Texts.Ids.TournamentTroopStrengthHint)]
    [SettingPropertyGroup(Texts.Ids.GroupTournaments, GroupOrder = 4)]
    public int TournamentTroopStrength { get; set; } = ModConfiguration.TournamentTroopStrengthDefault;
    #endregion

    #region Technical
    [SettingPropertyBool(Texts.Ids.LogPlayerBattlesOnly, Order = 0, RequireRestart = false, HintText = Texts.Ids.LogPlayerBattlesOnlyHint)]
    [SettingPropertyGroup(Texts.Ids.GroupTechnical, GroupOrder = 5)]
    public bool LogPlayerBattlesOnly { get; set; } = ModConfiguration.LogPlayerBattlesOnlyDefault;

    // "Technical settings" is always the last group and "Logging for debugging" its last entry. The property keeps its released name.
    [SettingPropertyBool(Texts.Ids.LoggingEnabled, Order = 1, RequireRestart = false, HintText = Texts.Ids.LoggingEnabledHint)]
    [SettingPropertyGroup(Texts.Ids.GroupTechnical, GroupOrder = 5)]
    public bool DebugLogs { get; set; } = ModConfiguration.LoggingEnabledDefault;
    #endregion
}
