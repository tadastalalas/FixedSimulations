using TaleWorlds.Localization;

namespace FixedSimulations.Core;

internal static class Texts
{
    private const string ModVariable = "MOD";
    private const string MenuVariable = "MENU";
    private const string SettingVariable = "SETTING";

    #region Settings
    public static readonly TextObject ModName = new(Ids.ModName);
    #endregion

    #region Other mods
    public static readonly TextObject CombatModConflict = new(Ids.CombatModConflict);

    internal static TextObject SimulationModSwitchedOff(string mod) => new TextObject(Ids.SimulationModSwitchedOff).SetTextVariable(ModVariable, mod);

    // RBM's own text ids, so its menu and setting show the names the player sees in RBM.
    internal static TextObject RbmAutoResolveSwitchedOff() => new TextObject(Ids.RbmAutoResolveSwitchedOff)
        .SetTextVariable(MenuVariable, new TextObject(Ids.RbmMenu)).SetTextVariable(SettingVariable, new TextObject(Ids.RbmAutoResolveSetting));

    internal static TextObject OtherSimulationMod(string mod) => new TextObject(Ids.OtherSimulationMod).SetTextVariable(ModVariable, mod);

    internal static TextObject SimulationModNotSwitchedOff(string mod) => new TextObject(Ids.SimulationModNotSwitchedOff).SetTextVariable(ModVariable, mod);
    #endregion

    internal static class Ids
    {
        #region Settings
        public const string ModName = "{=FS_SfJ68h3}Fixed Simulations";
        public const string GroupGeneral = "{=FS_JKtr4Xc}General";
        public const string Enabled = "{=FS_ZuPp74v}Enable Engaged Troop Cap";
        public const string EnabledHint = "{=FS_QcyH9EA}Simulated battles engage only as many troops as a real battle would and pull reinforcements from the reserves. [Default: enabled]";
        public const string RefillThresholdPercent = "{=FS_iJHmmGl}Reinforce Below (%)";
        public const string RefillThresholdPercentHint = "{=FS_4vVbxwX}A side pulls reinforcements when its engaged troops drop below this percent of its share of the cap. [Default: 50]";
        public const string ManualTotalCap = "{=FS_lLlup5J}Manual Total Cap Override";
        public const string ManualTotalCapHint = "{=FS_ECzSJ4s}0 = the caps follow the game's Battle Size options (field battles, sieges, sally outs and naval battles each use their own value). Any other value is the total cap for all battle types. [Default: 0]";
        public const string SplitMode = "{=FS_ohpoxna}Troop Split Rule";
        public const string SplitModeHint = "{=FS_puDQv1m}Auto: equal 50/50 split when RBM is loaded (RBM equalizes real battles), otherwise the game's proportional split (at most 75% for one side). Or choose a rule. [Default: Auto]";
        public const string Auto = "{=FS_lDVcz0P}Auto (RBM aware)";
        public const string SplitVanilla = "{=FS_DBeq0tO}Vanilla Proportional";
        public const string SplitEqual = "{=FS_720KYdy}Equal 50/50";
        public const string UseSpawnPrioritization = "{=FS_nQeTkyF}Use Unit Spawn Prioritization";
        public const string UseSpawnPrioritizationHint = "{=FS_MLyjUQD}Picks the engaged troops in the spawn order of real battles: heroes first, then by the game's Unit Spawn Prioritization option. AI sides follow the mod Unit Spawn Prioritization For AI when it is enabled. [Default: enabled]";
        public const string ReplicateMorale = "{=FS_RZxBdcW}Replicate Real Battle Morale";
        public const string ReplicateMoraleHint = "{=FS_IrLd4WG}Simulated battles use the morale of real battles: it drops with casualties, recovers when reinforcements arrive, and low morale makes single troops flee. Parties no longer lose 3 morale per lost simulation round. [Default: enabled]";
        public const string GroupBattleTypes = "{=FS_y9DfYSd}Battle Types";
        public const string CapField = "{=FS_P8VhZtJ}Field Battles";
        public const string CapSiege = "{=FS_es8YrZ6}Sieges";
        public const string CapSallyOut = "{=FS_yf2ogSa}Sally Outs";
        public const string CapRaid = "{=FS_85MXe1S}Raids";
        public const string CapHideout = "{=FS_uawOTPP}Hideouts";
        public const string CapHideoutHint = "{=FS_NvQXDoL}The attackers are capped to the troop count of the real hideout mission; all bandits defend. [Default: enabled]";
        public const string CapNaval = "{=FS_XTLfglr}Naval Battles";
        public const string GroupCombatMods = "{=FS_tTZshpx}Combat Mods (RCM / RBM)";
        public const string RcmSimulationDamage = "{=FS_aq5FJYq}Use RCM Damage Model";
        public const string RcmSimulationDamageHint = "{=FS_KJB6c9w}When Realistic Combat Mod (RCM) is loaded, simulated hits use its armor and weapon rules (mail against cuts, plate against pierce, blunt trauma, missile penetration). No effect without RCM. [Default: enabled]";
        public const string RbmSimulationDamage = "{=FS_WUE1K30}Use RBM Damage Model";
        public const string RbmSimulationDamageHint = "{=FS_Mjsd6oz}When RBM's Combat module is enabled (and RCM is not loaded), simulated hits use RBM's armor values, materials and damage formula. No effect without RBM Combat. [Default: enabled]";
        public const string DamageCalibration = "{=FS_vft7dFI}Damage Calibration";
        public const string DamageCalibrationHint = "{=FS_1uqSPI4}Multiplies the damage of simulated hits, with or without RCM or RBM. 1.0 = every hit deals the damage of one landed hit in a real battle. Raise it to shorten battles. [Default: 1.0]";
        public const string HorseHitShare = "{=FS_goT1C9i}Horse Hit Share (%)";
        public const string HorseHitShareHint = "{=FS_UozZ5ZT}Share of the hits against mounted troops that strike the horse and its armor instead of the rider. Applies to newly computed matchups. [Default: 25]";
        public const string SimLeaderBonuses = "{=FS_RHE2RtV}Leader Bonuses in Simulations";
        public const string SimLeaderBonusesHint = "{=FS_vOmdRGs}The game gives simulated hits a bonus from the army leader's Tactics skill, simulation perks (e.g. Pre-Battle Maneuvers) and power. It can triple every hit. Real battles have no such bonus. [Default: disabled]";
        public const string LearnFromBattles = "{=FS_Lb3xQ9e}Learn From My Battles";
        public const string LearnFromBattlesHint = "{=FS_h7RzVn2}After every battle you fight yourself, the simulated hits, shields and hit points move a little towards what really happened, also with other combat mods. Who wins does not matter. Kept outside your saves. Off = the values of the mod. [Default: enabled]";
        public const string CaptainBonuses = "{=FS_Cp7tN2k}Captains And War Banners";
        public const string CaptainBonusesHint = "{=FS_Qe4wBn8}The captain of a formation and the war banner above it help its troops in simulated battles as they do in real ones: damage dealt and taken, and morale. Heroes hit with their own perks. The same rules for you and for the AI. [Default: enabled]";
        public const string GroupPhases = "{=FS_NmNj6Rw}Battle Phases";
        public const string PhasesEnabled = "{=FS_g1GhrNA}Enable Battle Phasing";
        public const string PhasesEnabledHint = "{=FS_4uC2WB4}Simulated battles run in phases: approach under missile fire, cavalry charge, then melee. Horse archers skirmish while their arrows last, and reinforcements regroup before they fight. [Default: enabled]";
        public const string Doctrine = "{=FS_qrVqFiP}Doctrine";
        public const string DoctrineHint = "{=FS_Xd57aL2}Auto: RBM tactics when RBM is loaded (longer approach, repeated cavalry charges), otherwise the simple charge of the game's AI, which depends on the leader's Tactics skill. [Default: Auto]";
        public const string DoctrineVanilla = "{=FS_gTF9wn5}Vanilla";
        public const string DoctrineRbm = "{=FS_w53Y0Zb}RBM";
        public const string ApproachRounds = "{=FS_xM681Zt}Approach Duration (rounds)";
        public const string ApproachRoundsHint = "{=FS_ShsKtP9}Rounds of missile fire before the lines meet. Cavalry, terrain and (Vanilla doctrine) the leader's Tactics skill change it. [Default: 4]";
        public const string ChargeBonus = "{=FS_5LeEfCt}Cavalry Charge Bonus";
        public const string ChargeBonusHint = "{=FS_QNFglNJ}Extra cavalry damage on first contact. Enemy spears reduce it. With the RBM doctrine a quarter of it stays through the melee. [Default: 0.30]";
        public const string GroupTournaments = "{=FS_O9Rk6SD}Tournaments";
        public const string TournamentBrackets = "{=FS_O36kjE8}Simulate Tournament Brackets";
        public const string TournamentBracketsHint = "{=FS_uq2IxpC}AI tournaments are fought in rounds, alone or in teams, with the weapons of the town, as in the tournaments you join. Matches you skip use the same strength of the fighters. [Default: enabled]";
        public const string TournamentDecisiveness = "{=FS_PGJ4sdb}Skill Decisiveness";
        public const string TournamentDecisivenessHint = "{=FS_dUrPIK9}Higher = the better fighter wins more often. 1.0 = in proportion to strength. [Default: 2.0]";
        public const string TournamentTroopStrength = "{=FS_6gjFwg2}Troop Strength (%)";
        public const string TournamentTroopStrengthHint = "{=FS_6uZRJMW}Damage of participants who are not heroes. It stands in for the combat perks that only heroes have. [Default: 85]";
        public const string GroupTechnical = "{=FS_8THh7zF}Technical settings";
        public const string LogPlayerBattlesOnly = "{=FS_sTIzZ3J}Log Player Battles Only";
        public const string LogPlayerBattlesOnlyHint = "{=FS_HFzOLGR}Logs only the simulated battles you take part in, not battles between AI parties. [Default: disabled]";
        public const string LoggingEnabled = "{=FS_JQMWa2k}Logging for debugging";
        public const string LoggingEnabledHint = "{=FS_1psRmxV}Writes battle summaries to a file in the logs folder of this mod (English only). [Default: disabled]";
        #endregion

        #region Other mods
        public const string SimulationModSwitchedOff = "{=FS_cH7gIOB}{MOD} was switched off: Fixed Simulations calculates simulated battles itself. Please remove {MOD}.";
        public const string SimulationModNotSwitchedOff = "{=FS_YafM43V}Fixed Simulations could not switch off {MOD}. Simulated battles will be wrong. Please turn it off in its settings or remove it.";
        public const string RbmAutoResolveSwitchedOff = "{=FS_Rk4vT2n}Fixed Simulations calculates the simulated battles, so RBM's Auto Resolve is switched off. The rest of RBM stays on. To turn it off for good: main menu, {MENU}, {SETTING}.";
        public const string OtherSimulationMod = "{=FS_pW9sLe6}{MOD} also calculates simulated battles. Please do not use another auto resolve mod together with Fixed Simulations.";
        public const string RbmMenu = "{=RBM_CON_020}RBM Configuration";
        public const string RbmAutoResolveSetting = "{=RBM_CON_093}Detailed Auto Resolve";
        public const string CombatModConflict = "{=FS_w1NtLTn}Realistic Combat Mod and RBM's Combat module are both enabled and overwrite each other's armor and damage. Please disable Combat in the RBM settings (RBM AI is fine). Until then, simulated battles follow Realistic Combat Mod.";
        #endregion
    }
}
