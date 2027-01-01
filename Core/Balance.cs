namespace FixedSimulations.Core;

// Every fixed number of the simulated battles and tournaments. What players may change is in ModConfiguration.
// Read notes: TUNING before you change a value: it says which ones are settled and why (#N = entry N there).
internal static class Balance
{
    internal const float PercentToShare = 0.01f;

    #region Engaged troops
    // As in real battles: the weaker side gets at least this share of the battle size (the stronger one 75 % at most).
    internal const float MinWeakerSideShare = 0.25f;

    // Attackers of a hideout whose side has no mobile party to ask the game model for.
    internal const int HideoutAttackersFallback = 40;
    #endregion

    #region Strikes
    // Strikes per vanilla tick: one strike is one landed hit (#8).
    internal const float StrikesPerTick = 2.2f;

    // Share of simulated hits that can only wound: the game's number for battles without the player, now for all battles (#17).
    internal const float SimulatedWoundChance = 0.1f;

    // Real landed hits average about half the model's ideal hit (sweet spot, full swing, launch speed):
    // Rhagaea REAL dmg/hit 30.4 / 32.2 vs model hit 57.6–58.3 / 64.7–66.2 (F23, #6).
    internal const float HitQuality = 0.51f;

    // Heavy hit: ≥ 0.65 × the victim's max HP (xHeavyShare in SIM and REAL logs). Capped each strike until HP memory (D8, #9).
    internal const float HeavyHitFraction = 0.65f;

    // DefaultCombatSimulationModel: troop power ratio exponent; morale factor (neutral 50, 0.5 % per point).
    internal const float VanillaPowerExponent = 0.7f;
    internal const float VanillaMoraleNeutral = 50f;
    internal const float VanillaMoralePerPoint = 0.005f;
    internal const float MinLeaderPower = 0.01f;

    // How often a striker or target that the phase does not allow is picked again.
    internal const int RerollAttempts = 12;
    #endregion

    #region Morale
    // Shock fitted to REAL Rhagaea morale (runs 1/5): sides hold 71–78 until 20–27 % are left (SIM at 26: 25–26), #11.
    internal const float ShockPerCasualty = 7f;

    // Mission casualty factor: 1 + 2 × share of the side already gone.
    internal const float ShockPerShareGone = 2f;

    // Mission-derived (the striker side gains ~2.25 across the shock radius).
    internal const float GainPerKill = 19f;
    internal const float MaxMorale = 100f;

    // Below it single troops flee.
    internal const float RoutThreshold = 25f;

    // Vanilla's floor for siege defenders and for fights in the lord's hall.
    internal const float SiegeMoraleFloor = 30f;
    #endregion

    #region Captains and war banners (#18)
    // Rules of the game (GeneralsAndCaptainsAssignmentLogic, 1.5.7): the general of so many troops leads a bodyguard instead of a formation,
    // when at least so many troops ride or walk as he does.
    internal const int GeneralTeamSize = 50;
    internal const int BodyguardCandidates = 10;

    // Rules of Battle Boosts and Banner Effects Actually Work: smaller formations get no new captain and no lord's banner.
    internal const int MinCaptainFormation = 10;
    internal const int MinBannerFormation = 10;

    // Share of a battle in which somebody carries the banner of a formation: with Banner Effects Actually Work (men pick it up again), and without.
    internal const float BannerCarriedShareWithMod = 0.5f;
    internal const float BannerCarriedShare = 0.25f;

    // Health of both fighters when the game is asked for the perks: some only count above 90 % or below 50 %.
    internal const float PerkHitPointRate = 0.7f;
    #endregion

    #region Battle phases: length
    internal const int ContactRounds = 1;
    internal const int SiegeContactRounds = 4;
    internal const int SiegeApproachRounds = 3; // ~3-minute march
    internal const int WaveApproachRounds = 1;  // REAL reinforcements shoot almost on arrival; 2 mute rounds starved big armies
    internal const int MinApproachRounds = 1;
    internal const int MaxApproachRounds = 8;
    internal const float NavalApproachRounds = 1f; // ships close fast; brief volley exchange

    // Much cavalry on either side forces contact early.
    internal const float MuchCavalryShare = 0.5f;
    internal const float MuchCavalryApproach = 0.4f;
    internal const float SomeCavalryShare = 0.25f;
    internal const float SomeCavalryApproach = 0.7f;
    internal const float RoughTerrainApproach = 0.6f;
    internal const float OpenTerrainApproach = 1.2f;

    // Vanilla AI charges at once unless the leader of the closing side knows tactics.
    internal const float ApproachWithoutTactics = 0.3f;
    internal const float ApproachFromTactics = 0.7f;
    internal const int FullTacticsSkill = 150;
    #endregion

    #region Battle phases: ammunition and shields
    internal const float StrikesPerArcherAmmo = 1f / 8f;   // ~30 arrows ≈ 4 sim strikes
    internal const float StrikesPerHaAmmo = 1f / 6f;       // fires more, each strike cheaper via hit-rate factor
    internal const float StrikesPerJavAmmo = 1f / 2.5f;    // one landed hit per 2.5 javelins carried

    // A missile that meets a shield is blocked: no damage, ammo spent. REAL Rhagaea ×5 blocked ÷ (landed + blocked) missiles,
    // shielded foot classes 1767 / 5345, mounted 465 / 2620 (#10).
    internal const float FootMissileBlock = 0.33f;
    internal const float MountedMissileBlock = 0.18f;
    #endregion

    #region Learning from real battles (#15)
    // HitQuality and the two block shares above are the start values.
    internal const float LearningStartHealth = 1f;

    // The start value weighs as much as this many hits; a big battle has about 1000 to 2000.
    internal const int LearningStartHits = 2000;
    internal const int LearningMinHits = 50;            // fewer hits in a battle say nothing
    internal const int LearningMaxHitsPerBattle = 1000;
    internal const int LearningMaxHits = 8000;          // old battles fade
    internal const float LearningMaxStep = 0.05f;       // one battle moves a value by 5 % of its start value at most

    // Hard limits: no setup and no fault can push a simulation further than this.
    internal const float LearningMinHitFactor = 0.25f;
    internal const float LearningMaxHitFactor = 1f;
    internal const float LearningMinBlock = 0.05f;
    internal const float LearningMaxBlock = 0.7f;
    internal const float LearningMinHealth = 0.5f;
    internal const float LearningMaxHealth = 2f;
    #endregion

    #region Battle phases: who strikes
    // RBM melee strike shares: the shield wall holds and blocks while javelins/archers
    // do the killing; rejected picks re-roll onto another striker (total strikes unchanged).
    internal const float InfMeleeStrikeShare = 0.5f;
    internal const float CavMeleeStrikeShare = 0.7f;
    internal const float ArcherMeleeStrikeShare = 0.4f; // out of arrows only: archers mostly hang back (#13)
    internal const float WallArcherMeleeShare = 0.10f;  // REAL: ~10% of wall-archer kills are melee (attackers cresting the platforms)
    #endregion

    #region Battle phases: who is struck
    // Siege assault: attacker archers stand off at range but still eat wall volleys
    // (REAL Pendraic ×3: 105-120 archer deaths of ~100 engaged; 0.5 gave 57-80).
    internal const float SiegeAttackerArcherStruck = 0.65f;

    // Siege march: chance that a defender who is no archer is not in cover.
    internal const float MarchDefenderStruck = 0.2f;

    // Share of melee strikes that the front line keeps away from the archers behind it.
    internal const float WallArcherScreen = 0.65f;
    internal const float RbmArcherScreen = 0.85f;
    internal const float VanillaArcherScreen = 0.70f;
    #endregion

    #region Battle phases: damage factors
    internal const float DefenderHoldFire = 1.22f;   // standing line's edge over the advancing one
    internal const float AttackerAdvanceFire = 0.4f; // advancing troops barely shoot back
    internal const float VanillaHorseArcherFactor = 0.80f;
    internal const float VanillaJavelinFactor = 0.60f;
    internal const float VanillaArcherAfterApproachFactor = 0.50f;
    internal const float RaidPenalty = 0.85f;
    internal const float CycleChargeShare = 0.25f;     // part of the charge bonus RBM cavalry keeps through the melee
    internal const float SpearMeleeFactor = 0.7f;      // field: REAL spear kills 1.3–3× SIM at 0.45 in both field battles (#12)
    internal const float SiegeSpearMeleeFactor = 0.45f; // sieges keep the pike factor until gate 3 measures them

    // Per-battle day-form of a side in field battles: 0.9 to 1.1.
    internal const float MinForm = 0.9f;
    internal const float FormRange = 0.2f;
    #endregion

    #region Battle phases: retreat
    internal const float RetreatStrengthRatio = 0f; // RBM 15 % retreat rule off: in all 8 REAL runs the losing side fought to the last (F4, F23, #7)
    internal const int RetreatMinTroops = 20;
    #endregion

    #region Siege assaults: damage factors
    internal const float SiegeApproachAttackerFactor = 2.5f;
    internal const float SiegeApproachDefenderFactor = 0.80f;

    // Courtyard melee by class: REAL Pendraic ×3 def kills Inf 5-11 / Spear 21-33 / JavInf melee ~11 vs sim
    // 22 / 65 / 53, while wall archers in melee (35-61) already match — so no flat cut.
    internal const float CourtyardSpearFactor = 0.45f;
    internal const float CourtyardInfantryFactor = 0.40f;
    internal const float CourtyardJavelinFactor = 0.25f;

    // Wall archers with stockpiles do the killing (REAL Pendraic def Archer/r ~420; 1.10 gave 365);
    // jav volleys at 0.35 — REAL Pendraic def JavInf/r 31-40 kills vs 252-271 at 0.5 with an unbounded pool.
    internal const float SiegeAttackerArcherFactor = 0.85f;
    internal const float SiegeDefenderArcherFactor = 1.25f;
    internal const float SiegeDefenderJavelinFactor = 0.35f;

    // Fight for the wall by wall level. Anchors: L1 sieges ran attacker-favored (R 0.44-0.75), L2 defender-favored (R 1.25-3.7),
    // breach ≈ L1 (Drapand 0.84). Tower loss is a mild choke, not a cliff (Diathma: tower died, attacker still won at 0.75:1).
    internal const float AttackerWallLevel1 = 0.85f;
    internal const float AttackerWallLevel2 = 0.70f;
    internal const float AttackerWallLevel3 = 0.60f;
    internal const float DefenderWallLevel1 = 1.15f;
    internal const float DefenderWallLevel2 = 1.30f;
    internal const float DefenderWallLevel3 = 1.40f;
    internal const float BreachedAttackerWall = 0.95f;
    internal const float BreachedDefenderWall = 1.05f;
    internal const float NoTowerAttackerFactor = 0.85f;
    internal const float LostTowerAttackerFactor = 0.92f;
    internal const float NoTowerDefenderBonus = 0.10f;

    // The wall advantage persists through the long melee grind, reduced but level-dependent.
    internal const float AttackerMeleeLevel1 = 1.00f;
    internal const float AttackerMeleeLevel2 = 0.90f;
    internal const float AttackerMeleeLevel3 = 0.85f;
    internal const float DefenderMeleeLevel1 = 1.05f;
    internal const float DefenderMeleeLevel2 = 1.20f;
    internal const float DefenderMeleeLevel3 = 1.30f;

    // Breach: fight spills into the courtyard; REAL Pendraic ×3 had def Spear/Inf melee kills at ¼ of sim's 1.0.
    internal const float BreachedDefenderMelee = 0.6f;
    #endregion

    #region Siege assaults: engines
    internal const int CatapultRate = 3;   // shots per simulated round (~1 minute of mission time)
    internal const int BallistaRate = 6;
    internal const int TrebuchetRate = 2;
    internal const int CatapultAmmo = 24;
    internal const int BallistaAmmo = 40;
    internal const int TrebuchetAmmo = 16;
    internal const int HitsToFellEngine = 6;
    internal const int RamHitsToFell = 6;          // low, armored, hard to hit: REAL rams reached the wall 3/3 (#2)
    internal const float EngineTargetShare = 0.4f;
    internal const float RamTargetShare = 0.15f;   // once towers are down, most shots go back to troops
    internal const float CounterBatteryShare = 0.5f;
    internal const int CounterBatteryHitsToKill = 3;
    internal const int TowerRaceRounds = 2;            // towers dock ~2 approach rounds in (REAL 115-220s, #3)
    internal const float AttackerCatKillChance = 0.15f; // REAL: onager 1/28, 3/27 vs battlement cover (#4)
    internal const float AttackerBalKillChance = 0.25f; // REAL: ballista 18/52 (#4)
    internal const float AttackerTrebKillChance = 0.15f;

    // Kills of one defender catapult shot, before the density factor.
    internal const int MaxKillsOnRunners = 3; // scattered runners: 0-3
    internal const int MaxKillsOnMarch = 3;   // spread column: 1-3
    internal const int MaxKillsAtWall = 4;    // packed assault at walls: 1-4

    // Splash lethality scales with target packing (REAL kills/shot: ~4.5 vs 3534 attackers
    // at Lageta, ~1.3 vs 513 at Gersegos; flat rates death-spiral small armies).
    internal const float NormalDensityTroops = 2000f;
    internal const float MinDensityFactor = 0.33f;
    internal const float MaxDensityFactor = 1.75f;

    // An engine kill deals this many times the max HP of a troop that is no hero (heroes: once).
    internal const int EngineKillHitPointFactor = 2;
    #endregion

    #region Damage models: where a hit lands
    internal const float HeadHitShare = 0.06f;
    internal const float FaceHitShare = 0.04f;
    internal const float HeadAndFaceHitShare = 0.10f; // models without a face zone
    internal const float NeckHitShare = 0.05f;
    internal const float ChestHitShare = 0.20f;
    internal const float AbdomenHitShare = 0.15f;
    internal const float ShoulderHitShare = 0.15f;
    internal const float ArmHitShare = 0.15f;
    internal const float LegHitShare = 0.20f;
    #endregion

    #region Damage models: weapons and armor
    internal const float UnarmedBaseMagnitude = 20f; // rare path; the punch magnitude of vanilla and RBM needs an Agent
    internal const float UnarmedWeight = 5f;
    internal const float MinNakedHit = 0.05f;
    internal const float MinDamageFactor = 0.01f;
    internal const float PilumFactor = 3f;           // pila, as in RBM's ComputeBlowDamage
    internal const float RbmLauncherDamage = 100f;   // RBM rebases launcher + ammo damage to ammo + 100

    // Realistic Combat Mod
    internal const float RcmReferenceMagnitude = 35f; // RCM's pipeline is linear in magnitude; value cancels out
    internal const float SoftHelmetBluntArmor = 0.25f;
    internal const float SoftHelmetConcussion = 2.5f;
    internal const float MinPenetrationResistance = 0.01f;
    internal const float FreeWeaponWeight = 1f;       // heavier weapons add concussion
    internal const float NeckArmorFromBody = 0.35f;
    internal const float MaxFaceCoverage = 0.9f;
    internal const float OpenFaceCoverage = 0.1f;     // up to this, missiles and thrusts ignore the face guard
    internal const float HalfBardingBodyArmor = 10f; // most armor the body of a horse with half barding has
    internal const float ArrowMass = 0.1f;
    internal const float BoltMass = 0.15f;
    internal const float SlingStoneMass = 0.08f;
    internal const float StoneMass = 0.35f;
    internal const float ThrowingAxeMass = 1f;
    internal const float ThrowingAxePenetration = 0.6f;
    internal const float ThrowingKnifeMass = 0.4f;
    internal const float ThrowingKnifePenetration = 0.8f;
    internal const float JavelinMass = 1.2f;
    #endregion

    #region Tournaments
    // Skill of a fighter: weapon skill + half of his footwork (athletics, or riding on a horse), 1 = 300 points (#16).
    internal const float TournamentSkillCap = 300f;
    internal const float FootworkShare = 0.5f;
    internal const float MinCompetence = 0.05f;

    // A shot hits with skill ÷ (skill + this): 33 % at 150 points, 50 % at 300, before shields.
    internal const float TournamentMissileEvasion = 1f;

    // Turns in which only missiles fly, until the fighters meet.
    internal const int TournamentApproachTurns = 3;

    // A match without a decision ends here: the teams with more health left go on.
    internal const int TournamentMaxTurns = 1000;

    // Keeps the draw of a fighter's form away from 0 and 1, where it has no end.
    internal const float MinFormRoll = 0.0001f;

    // The game's bracket (TournamentBehavior.CreateTournamentTree): 2 or 4 teams per match, half of them go on.
    internal const int TournamentTeamBitsLimit = 3;
    internal const int TournamentTeamSizeDefault = 4;
    internal const int TournamentTeamsPerMatchDefault = 4;

    // RBM Tournament takes the shields away in half of the matches with teams of up to 2.
    internal const float RbmNoShieldChance = 0.5f;
    internal const int RbmNoShieldTeamSize = 2;

    // Balanced Tournament Armor leaves out sets with this many times the armor of the weakest one.
    internal const float SharedArmorMaxRatio = 2f;
    #endregion
}
