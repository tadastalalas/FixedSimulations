using MCM.Abstractions.Attributes;
using MCM.Abstractions.Attributes.v2;
using MCM.Abstractions.Base.Global;
using MCM.Common;

namespace FixedSimulations;

internal sealed class Settings : AttributeGlobalSettings<Settings>
{
    public override string Id => "FixedSimulations";
    public override string DisplayName => "Fixed Simulations";
    public override string FolderName => "FixedSimulations";
    public override string FormatType => "json2";

    [SettingPropertyBool("Enable Engaged Troop Cap", Order = 0, RequireRestart = false, HintText = "Simulated battles engage only as many troops as a real battle would, pulling reinforcements from reserves.")]
    [SettingPropertyGroup("General", GroupOrder = 0)]
    public bool Enabled { get; set; } = true;

    [SettingPropertyInteger("Reinforce Below (%)", 0, 90, "0 '%'", Order = 1, RequireRestart = false, HintText = "A side pulls reinforcements when its engaged troops drop below this percent of its cap share. Default: 50.")]
    [SettingPropertyGroup("General")]
    public int RefillThresholdPercent { get; set; } = 50;

    [SettingPropertyInteger("Manual Total Cap Override", 0, 2000, Order = 2, RequireRestart = false, HintText = "0 = derive caps from the game's Battle Size options (field/siege/sally-out/naval each use their own value). Any other value forces this total cap for all battle types.")]
    [SettingPropertyGroup("General")]
    public int ManualTotalCap { get; set; } = 0;
    
    [SettingPropertyDropdown("Troop Split Rule", Order = 3, RequireRestart = false, HintText = "Auto: equal 50/50 split when RBM is loaded (RBM equalizes real battles), otherwise vanilla proportional split (75% max per side). Or force a specific rule.")]
    [SettingPropertyGroup("General")]
    public Dropdown<string> SplitMode { get; set; } = new(["Auto (RBM aware)", "Vanilla Proportional", "Equal 50/50"], 0);
    
    [SettingPropertyBool("Use Unit Spawn Prioritization", Order = 4, RequireRestart = false, HintText = "Pick engaged troops in real-mission spawn order: heroes first, then by the Unit Spawn Prioritization option. AI sides follow the 'Unit Spawn Prioritization For AI' mod when it is enabled.")]
    [SettingPropertyGroup("General")]
    public bool UseSpawnPrioritization { get; set; } = true;
    
    [SettingPropertyBool("Replicate Real Battle Morale", Order = 5, RequireRestart = false, HintText = "Simulated battles use mission-style morale: drops with casualties, recovers when reinforcements arrive, low morale makes individual troops flee. Disables the vanilla -3 party morale per lost simulation round.")]
    [SettingPropertyGroup("General")]
    public bool ReplicateMorale { get; set; } = true;

    [SettingPropertyBool("Field Battles", Order = 0, RequireRestart = false)]
    [SettingPropertyGroup("Battle Types", GroupOrder = 1)]
    public bool CapField { get; set; } = true;

    [SettingPropertyBool("Sieges", Order = 1, RequireRestart = false)]
    [SettingPropertyGroup("Battle Types")]
    public bool CapSiege { get; set; } = true;

    [SettingPropertyBool("Sally Outs", Order = 2, RequireRestart = false)]
    [SettingPropertyGroup("Battle Types")]
    public bool CapSallyOut { get; set; } = true;

    [SettingPropertyBool("Raids", Order = 3, RequireRestart = false)]
    [SettingPropertyGroup("Battle Types")]
    public bool CapRaid { get; set; } = true;

    [SettingPropertyBool("Hideouts", Order = 4, RequireRestart = false, HintText = "Attacker is capped to the real hideout mission troop count; all bandits defend.")]
    [SettingPropertyGroup("Battle Types")]
    public bool CapHideout { get; set; } = true;

    [SettingPropertyBool("Naval Battles", Order = 5, RequireRestart = false)]
    [SettingPropertyGroup("Battle Types")]
    public bool CapNaval { get; set; } = true;
    
    [SettingPropertyBool("Use RCM Damage Model", Order = 0, RequireRestart = false, HintText = "When Realistic Combat Mod is loaded, simulated battle hits use its material-based armor/weapon pipeline (mail vs cut, plate vs pierce, concussive trauma, missile penetration). No effect without RCM.")]
    [SettingPropertyGroup("Combat Mods (RCM / RBM)", GroupOrder = 2)]
    public bool RcmSimulationDamage { get; set; } = true;
    
    [SettingPropertyBool("Use RBM Damage Model", Order = 1, RequireRestart = false, HintText = "When RBM's Combat module is enabled (and RCM is not), simulated hits use RBM's armor rework: per-zone armor and materials through RBM's own damage formula. Calibration and Horse Hit Share apply. No effect without RBM Combat.")]
    [SettingPropertyGroup("Combat Mods (RCM / RBM)")]
    public bool RbmSimulationDamage { get; set; } = true;

    [SettingPropertyFloatingInteger("Damage Calibration", 0.25f, 10f, "0.00", Order = 2, RequireRestart = false, HintText = "Multiplier on simulated hit damage for every damage model (RCM, RBM, Vanilla). 1.0 = each simulated strike deals one real landed hit's damage (calibrated on real battles). Raise to shorten battles. Default: 1.0.")]
    [SettingPropertyGroup("Combat Mods (RCM / RBM)")]
    public float RcmCalibration { get; set; } = 1f;

    [SettingPropertyInteger("Horse Hit Share (%)", 0, 60, "0 '%'", Order = 3, RequireRestart = false, HintText = "Share of hits against mounted troops that strike the (barded) horse instead of the rider. Applies to newly computed matchups. Default: 25.")]
    [SettingPropertyGroup("Combat Mods (RCM / RBM)")]
    public int HorseHitShare { get; set; } = 25;
    
    [SettingPropertyBool("Leader Bonuses in Simulations", Order = 4, RequireRestart = false, HintText = "Vanilla gives simulated hits a bonus from the army leader's Tactics skill, simulation perks (e.g. Pre-Battle Maneuvers) and power modifier; it can triple every hit. Real battles have no such bonus. On = keep vanilla's bonus; Off = realistic. Default: Off.")]
    [SettingPropertyGroup("Combat Mods (RCM / RBM)")]
    public bool SimLeaderBonuses { get; set; } = false;
    
    [SettingPropertyBool("Enable Battle Phasing", Order = 0, RequireRestart = false, HintText = "Simulated battles run in phases: approach under missile fire, cavalry contact charge, then melee. Horse archers skirmish on their own ammo clock; reinforcement waves regroup before engaging.")]
    [SettingPropertyGroup("Battle Phases", GroupOrder = 3)]
    public bool PhasesEnabled { get; set; } = true;

    [SettingPropertyDropdown("Doctrine", Order = 1, RequireRestart = false, HintText = "Auto: RBM AI tactics profile when RBM is loaded (longer approach, archer flanking fire, cycle charges, 15% retreat rule), otherwise vanilla blob-charge behavior scaled by leader Tactics skill.")]
    [SettingPropertyGroup("Battle Phases")]
    public Dropdown<string> Doctrine { get; set; } = new(["Auto (RBM aware)", "Vanilla", "RBM"], 0);

    [SettingPropertyInteger("Approach Duration (rounds)", 1, 8, Order = 2, RequireRestart = false, HintText = "Baseline simulation rounds of missile-only fighting before lines meet. Scaled by closing side's cavalry, terrain, and (vanilla doctrine) leader Tactics. Default: 4.")]
    [SettingPropertyGroup("Battle Phases")]
    public int ApproachRounds { get; set; } = 4;

    [SettingPropertyFloatingInteger("Cavalry Charge Bonus", 0f, 1f, "0.00", Order = 3, RequireRestart = false, HintText = "Extra cavalry damage on first contact, reduced by the defender's spear fraction. RBM doctrine keeps a quarter of it through the melee (cycle charging). Default: 0.30.")]
    [SettingPropertyGroup("Battle Phases")]
    public float ChargeBonus { get; set; } = 0.30f;
    
    [SettingPropertyBool("Simulate Tournament Brackets", Order = 0, RequireRestart = false, HintText = "AI tournaments run as a bracket (heats of four, top two advance, final duel) with per-match probabilistic outcomes instead of vanilla's single highest-score draw.")]
    [SettingPropertyGroup("Tournaments", GroupOrder = 4)]
    public bool TournamentBrackets { get; set; } = true;

    [SettingPropertyFloatingInteger("Skill Decisiveness", 0.5f, 4f, "0.0", Order = 1, RequireRestart = false, HintText = "Exponent on strength per match roll. Higher = skilled fighter wins more reliably; 1.0 = proportional. Default: 2.0.")]
    [SettingPropertyGroup("Tournaments")]
    public float TournamentDecisiveness { get; set; } = 2f;

    [SettingPropertyInteger("Troop Strength (%)", 25, 100, "0 '%'", Order = 2, RequireRestart = false, HintText = "Damage multiplier for non-hero participants (stands in for hero combat perks). Default: 85.")]
    [SettingPropertyGroup("Tournaments")]
    public int TournamentTroopStrength { get; set; } = 85;

    [SettingPropertyBool("Debug Logs", Order = 0, RequireRestart = false, HintText = "Writes battle summaries (phases, per-class kills/deaths) to Modules\\FixedSimulations\\Logs\\FixedSimulations.log for calibration. No per-hit spam.")]
    [SettingPropertyGroup("Technical Settings", GroupOrder = 5)]
    public bool DebugLogs { get; set; } = false;
    
    [SettingPropertyBool("Log Player Battles Only", Order = 1, RequireRestart = false, HintText = "Only log simulated battles the player participates in; skips background AI-vs-AI battles. Real battle logs are always player battles.")]
    [SettingPropertyGroup("Technical Settings")]
    public bool LogPlayerBattlesOnly { get; set; } = false;
}