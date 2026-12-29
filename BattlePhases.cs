using System.Collections.Generic;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.Core;
using TaleWorlds.Library;
using FixedSimulations.Patches;

namespace FixedSimulations;

internal enum BattlePhase { Approach, Contact, Melee }

internal sealed class SidePhaseData
{
    internal float ArcherStrikes;
    internal float HaStrikes;
    internal float JavStrikes;
    internal readonly int[] Counts = new int[TroopClassifier.ClassCount];
    internal readonly int[] Kills = new int[TroopClassifier.ClassCount];
    internal readonly int[] Deaths = new int[TroopClassifier.ClassCount];
    internal readonly HashSet<UniqueTroopDescriptor> ApproachingWave = [];
    internal int WaveRoundsLeft;

    internal int MissileCount => Counts[(int)TroopClass.FootArcher] + Counts[(int)TroopClass.JavelinInfantry]
        + Counts[(int)TroopClass.HorseArcher] + Counts[(int)TroopClass.JavelinCavalry];
    internal int FrontLineCount => Counts[(int)TroopClass.MeleeInfantry] + Counts[(int)TroopClass.SpearInfantry]
        + Counts[(int)TroopClass.JavelinInfantry] + Counts[(int)TroopClass.MeleeCavalry];
    internal int Total
    {
        get
        {
            int total = 0;
            for (int i = 0; i < Counts.Length; i++) total += Counts[i];
            return total;
        }
    }
}

internal sealed class PhaseState
{
    internal BattlePhase Phase;
    internal int RoundsInPhase;
    internal int ApproachRounds;
    internal int TotalRounds;
    internal bool Rbm;
    internal bool IsRaid;
    internal SiegeData? Siege;
    internal readonly SidePhaseData[] Sides = [new(), new()]; // BattleSideEnum: Defender = 0, Attacker = 1
    internal readonly int[][] LastKills = [new int[TroopClassifier.ClassCount], new int[TroopClassifier.ClassCount]];
    internal readonly int[][] LastDeaths = [new int[TroopClassifier.ClassCount], new int[TroopClassifier.ClassCount]];
    internal bool RetreatBroken;
    internal readonly float[] Form = [1f, 1f]; // per-battle day-form roll; field battles only
    internal int Id;
    internal CampaignTime Start;
    internal int FirstKillRound = -1;
    internal string RoutReason = "-";
    internal readonly int[] StartTroops = new int[2];
    internal readonly int[] Hits = new int[2];        // strikes landed on this side (struck index)
    internal readonly float[] Damage = new float[2];
    internal readonly int[] PhaseHits = new int[2];
    internal readonly int[] PhaseDeaths = new int[2];
    internal readonly int[] Waves = new int[2];
    internal readonly int[] Reinforced = new int[2];
    internal readonly int[] MoraleRouted = new int[2];
    internal readonly int[][] Spent = [new int[3], new int[3]]; // per side: archer / ha / jav strikes consumed this phase
    internal readonly int[][] Xtab = [new int[BattlePhases.XtabSize], new int[BattlePhases.XtabSize]]; // [killerSide] missile/melee × killer × victim
    internal readonly int[] Wounded = new int[2];
    internal readonly int[][][] HitsByClass = [ // [missile 0/1][struckSide][struckClass]
        [new int[TroopClassifier.ClassCount], new int[TroopClassifier.ClassCount]],
        [new int[TroopClassifier.ClassCount], new int[TroopClassifier.ClassCount]]];
    // SUMMARY v=2 ledger (log only; schema in docs/CALIBRATION.md). Side index as above.
    internal string Seed = "-";
    internal int PlayerSimRound = -1;                    // TotalRounds when the player simulation began; -1 = AI battle
    internal bool EndLogged;                             // finished + SUMMARY written (player sims: at the result round)
    internal readonly int[] Cas0 = new int[2];           // vanilla TroopCasualties at state start (it counts from map-event start)
    internal readonly int[] Initial = new int[2];        // engaged at state start
    internal readonly int[] Routed = new int[2];         // engaged troops routed by a side rout
    internal readonly int[] RoutedReserve = new int[2];  // benched troops routed with them (never fought)
    internal readonly int[][] Fled = [new int[TroopClassifier.ClassCount], new int[TroopClassifier.ClassCount]]; // morale flight per class
    internal readonly int[][] LastKillsByType = [new int[2], new int[2]]; // [killerSide][missile 0/1] at the previous snapshot
    internal readonly float[] Morale0 = [-1f, -1f];
    internal readonly float[] MaxHp = [-1f, -1f];        // average mission max HP of engaged non-hero troops at the start (log only, D9)
    internal readonly List<int> DownsPerRound = [];      // killed + wounded per round, both sides; index = round - 1
    internal int FirstMeleeRound = -1;
    internal bool InPursuit;
    internal int PursuitRounds;
    internal readonly int[] PursuitDowns = new int[2];
    internal int ResultRound = -1;
    internal readonly int[] AliveAtResult = [-1, -1];    // engaged when the result was set; 0 for a routed side
    internal readonly int[] ReserveAtResult = [-1, -1];  // benched when the result was set
    // 3b hit ledger (log only): [struck side], or [missile 0/1][struck side][struck class].
    internal readonly float[] Applied = new float[2];    // damage applied (after Mettle and vanilla's int cast)
    internal readonly float[] Base = new float[2];       // sums per strike: one landed hit from the damage model (HP),
    internal readonly float[] Foreign = new float[2];    //   other mods' bonus ratio,
    internal readonly float[] Leader = new float[2];     //   leader bonus (1 unless SimLeaderBonuses),
    internal readonly float[] PhaseF = new float[2];     //   phase factor
    internal readonly int[] Heavy = new int[2];          // raw FS damage ≥ HeavyHitFraction × max HP
    internal readonly int[] Floor = new int[2];          // raw FS damage < 1 (lifted to 1)
    internal readonly float[][][] AppliedByClass = [[new float[TroopClassifier.ClassCount], new float[TroopClassifier.ClassCount]],
        [new float[TroopClassifier.ClassCount], new float[TroopClassifier.ClassCount]]];
    internal readonly int[][][] HeavyByClass = [[new int[TroopClassifier.ClassCount], new int[TroopClassifier.ClassCount]],
        [new int[TroopClassifier.ClassCount], new int[TroopClassifier.ClassCount]]];
    internal readonly int[] Blocked = new int[2];        // missile strikes stopped by shields (no damage; not in Hits)
    internal readonly int[][] BlockedByClass = [new int[TroopClassifier.ClassCount], new int[TroopClassifier.ClassCount]]; // [struck side][struck class]
    internal readonly int[][] DownHits = [new int[BattlePhases.DownHitBuckets], new int[BattlePhases.DownHitBuckets]];
    internal readonly int[][,] FieldedTier = [new int[TroopClassifier.ClassCount, BattlePhases.TierBuckets], new int[TroopClassifier.ClassCount, BattlePhases.TierBuckets]];
    internal readonly int[][,] DownTier = [new int[TroopClassifier.ClassCount, BattlePhases.TierBuckets], new int[TroopClassifier.ClassCount, BattlePhases.TierBuckets]];
    internal Dictionary<UniqueTroopDescriptor, int>[]? StrikesOn; // strikes taken per troop until it goes down; logged battles only
}

// Doctrine-parameterized phase engine for simulated battles: approach under missile fire,
// cavalry contact, melee, plus horse-archer skirmish clocks and reinforcement-wave regrouping.
internal static class BattlePhases
{
    private const float StrikesPerArcherAmmo = 1f / 8f;   // ~30 arrows ≈ 4 sim strikes
    private const float StrikesPerHaAmmo = 1f / 6f;       // fires more, each strike cheaper via hit-rate factor
    private const float StrikesPerJavAmmo = 1f / 2.5f;    // one landed hit per 2.5 javelins carried
    private const float DefenderHoldFire = 1.22f;   // standing line's edge over the advancing one
    private const float AttackerAdvanceFire = 0.4f; // advancing troops barely shoot back
    // A missile that meets a shield is blocked: no damage, ammo spent. REAL Rhagaea ×5 blocked ÷ (landed + blocked) missiles,
    // shielded foot classes 1767 / 5345, mounted 465 / 2620 (TUNING #10).
    private const float FootMissileBlock = 0.33f;
    private const float MountedMissileBlock = 0.18f;
    private const float SpearMeleeFactor = 0.7f;       // field: REAL spear kills 1.3–3× SIM at 0.45 in both field battles (TUNING #12)
    private const float SiegeSpearMeleeFactor = 0.45f; // sieges keep the pike factor until gate 3 measures them
    private const float RetreatStrengthRatio = 0f; // RBM 15 % retreat rule off: in all 8 REAL runs the losing side fought to the last (F4, F23, TUNING #7)
    private const float RaidPenalty = 0.85f;
    // RBM melee strike shares: the shield wall holds and blocks while javelins/archers
    // do the killing; rejected picks re-roll onto another striker (total strikes unchanged).
    private const float InfMeleeStrikeShare = 0.5f;
    private const float CavMeleeStrikeShare = 0.7f;
    private const float ArcherMeleeStrikeShare = 0.4f; // out of arrows only: archers mostly hang back (TUNING #13)

    private static bool DoctrineRbm => (Settings.Instance?.Doctrine.SelectedIndex ?? 0) switch
    {
        1 => false,
        2 => true,
        _ => Globals.IsRbmLoaded,
    };

    internal static bool IsEnabledFor(MapEvent mapEvent)
    {
        if (!(Settings.Instance?.PhasesEnabled ?? true)) return false;
        return !mapEvent.IsHideoutBattle;
    }
    
    // No horses inside siege assaults: classes are viewed demoted there.
    internal static TroopClass EffectiveClass(PhaseState state, CharacterObject troop)
    {
        TroopClass cls = TroopClassifier.Get(troop).Class;
        return state.Siege is null ? cls : TroopClassifier.SiegeClass(cls);
    }

    internal static void BeginRound(MapEvent mapEvent)
    {
        // TODO-FS: SIM logging lives inside the phase engine; phases off / hideouts produce no SIM lines.
        if (!IsEnabledFor(mapEvent))
        {
            Globals.Phases.Remove(mapEvent);
            return;
        }
        if (!Globals.Phases.TryGetValue(mapEvent, out PhaseState? state))
        {
            state = CreateState(mapEvent);
            Globals.Phases[mapEvent] = state;
        }
        Recount(mapEvent, state);
        if (state.PlayerSimRound < 0 && mapEvent.IsPlayerSimulation) state.PlayerSimRound = state.TotalRounds;
        state.InPursuit = mapEvent.RetreatingSide != BattleSideEnum.None;
        if (state.InPursuit) state.PursuitRounds++;
        state.DownsPerRound.Add(0);
        for (int i = 0; i < 2; i++)
        {
            SidePhaseData side = state.Sides[i];
            if (side.WaveRoundsLeft > 0 && --side.WaveRoundsLeft == 0) side.ApproachingWave.Clear();
        }
        state.RoundsInPhase++;
        if (state.Phase == BattlePhase.Approach
            && (state.RoundsInPhase > state.ApproachRounds || (state.Siege is null && BothSidesOutOfApproachAmmo(state))))
            Transition(mapEvent, state, BattlePhase.Contact);
        else if (state.Phase == BattlePhase.Contact && state.RoundsInPhase > (state.Siege is null ? 1 : 4))
            Transition(mapEvent, state, BattlePhase.Melee);
        if (state.Siege is not null) SiegeAssault.FireRound(mapEvent, state);
        state.TotalRounds++;
        if (DebugLog.ShouldLog(mapEvent) && state.TotalRounds % 3 == 0)
        {
            string artillery = state.Siege is SiegeData sd ? $" E atk[{sd.EngineKillDelta(1)}] def[{sd.EngineKillDelta(0)}]" : "";
            DebugLog.Line($"SIM {Describe(mapEvent)}: r{state.TotalRounds} {state.Phase} A:{mapEvent.AttackerSide.NumRemainingSimulationTroops} D:{mapEvent.DefenderSide.NumRemainingSimulationTroops}"
                          + $" K atk[{DeltaTally(state.Sides[1].Kills, state.LastKills[1])}] def[{DeltaTally(state.Sides[0].Kills, state.LastKills[0])}]"
                          + $" D atk[{DeltaTally(state.Sides[1].Deaths, state.LastDeaths[1])}] def[{DeltaTally(state.Sides[0].Deaths, state.LastDeaths[0])}]{artillery}"
                          + $" Kr atk={KillDelta(state, 1, true)} def={KillDelta(state, 0, true)} Km atk={KillDelta(state, 1, false)} def={KillDelta(state, 0, false)}"
                          + $" M atk={MoraleOf(mapEvent.AttackerSide)} def={MoraleOf(mapEvent.DefenderSide)}"
                          + $" R atk={ReserveOf(mapEvent.AttackerSide)} def={ReserveOf(mapEvent.DefenderSide)}"
                          + $" fled atk={state.MoraleRouted[1]} def={state.MoraleRouted[0]}"
                          + $" C atk[{Tally(state.Sides[1].Counts)}] def[{Tally(state.Sides[0].Counts)}]"
                          + $" P atk(a={state.Sides[1].ArcherStrikes:0} j={state.Sides[1].JavStrikes:0}) def(a={state.Sides[0].ArcherStrikes:0} j={state.Sides[0].JavStrikes:0})");
        }
    }

    internal static void EndRound(MapEvent mapEvent)
    {
        if (!Globals.Phases.TryGetValue(mapEvent, out PhaseState? state) || !state.Rbm || state.Siege is not null) return;
        if (state.RetreatBroken || mapEvent.BattleState != BattleState.None || mapEvent.RetreatingSide != BattleSideEnum.None) return;
        // RBM: an army retreats when it drops below 15% strength after its final reinforcements.
        bool attackerBroken = IsBelowRetreatStrength(mapEvent.AttackerSide);
        bool defenderBroken = IsBelowRetreatStrength(mapEvent.DefenderSide);
        if (attackerBroken == defenderBroken) return;
        MapEventSide broken = attackerBroken ? mapEvent.AttackerSide : mapEvent.DefenderSide;
        state.RetreatBroken = true;
        if (DebugLog.ShouldLog(mapEvent))
            DebugLog.Line($"SIM {Describe(mapEvent)}: {broken.MissionSide} retreats (RBM <15% strength rule)");
        broken.Route();
        // Routed men must leave the sim list, or pursuit rounds re-kill them
        // (double TroopCasualties increment -> negative party rosters).
        Globals.SimulationTroopList(broken)?.Clear();
        Globals.Reserves.Remove(broken);
        // Routing the whole side zeroes its healthy roster; MapEvent.Update then stops running
        // sim rounds (TroopCount gate) and for AI battles nothing else sets BattleState
        // (CheckIfOneSideHasLost is PlayerEncounter-only). Declare the winner like vanilla's
        // morale-rout path does, or the event stalls forever with the loser at 0 troops.
        mapEvent.SetOverrideWinner(attackerBroken ? BattleSideEnum.Defender : BattleSideEnum.Attacker);
    }

        internal static void OnCasualty(MapEventSide struckSide, TroopClass struckClass, TroopClass strikerClass, bool strikeIsMissile)
    {
        if (!Globals.Phases.TryGetValue(struckSide.MapEvent, out PhaseState? state)) return;
        int struck = (int)struckSide.MissionSide;
        state.Sides[struck].Deaths[(int)struckClass]++;
        state.Sides[1 - struck].Kills[(int)strikerClass]++;
        state.Xtab[1 - struck][XtabIndex(strikeIsMissile, strikerClass, struckClass)]++;
        state.PhaseDeaths[struck]++;
        if (!strikeIsMissile && state.FirstMeleeRound < 0) state.FirstMeleeRound = state.DownsPerRound.Count;
        RecordDown(state, struck);
    }

    internal static void OnArtilleryDown(PhaseState state, MapEventSide victimSide, CharacterObject victim, UniqueTroopDescriptor descriptor)
    {
        int side = (int)victimSide.MissionSide;
        TroopClass cls = EffectiveClass(state, victim);
        state.Sides[side].Deaths[(int)cls]++;
        RecordDown(state, side);
        if (!DebugLog.Enabled) return;
        state.DownTier[side][(int)cls, TierBucket(victim)]++;
        if (state.StrikesOn is null) return;
        // No strike lands here: bucket by strikes taken before (0 = none recorded, like REAL engine kills).
        if (state.StrikesOn[side].TryGetValue(descriptor, out int count)) state.StrikesOn[side].Remove(descriptor);
        state.DownHits[side][count < DownHitBuckets - 1 ? count : DownHitBuckets - 1]++;
    }

    // Every down, strikes and artillery alike: first-kill round, per-round histogram (landmarks), pursuit downs.
    private static void RecordDown(PhaseState state, int side)
    {
        int round = state.DownsPerRound.Count;
        if (round == 0) return;
        if (state.FirstKillRound < 0) state.FirstKillRound = round;
        state.DownsPerRound[round - 1]++;
        if (state.InPursuit) state.PursuitDowns[side]++;
    }

    // First round that ends with a result: engaged and benched troops per side for the SUMMARY balance.
    internal static void CaptureResult(MapEvent mapEvent)
    {
        if (!Globals.Phases.TryGetValue(mapEvent, out PhaseState? state) || state.ResultRound >= 0 || mapEvent.BattleState == BattleState.None) return;
        state.ResultRound = state.TotalRounds;
        for (int s = 0; s < 2; s++)
        {
            MapEventSide side = mapEvent.GetMapEventSide((BattleSideEnum)s);
            bool routed = state.Routed[s] + state.RoutedReserve[s] > 0;
            state.AliveAtResult[s] = routed ? 0 : side.NumRemainingSimulationTroops;
            state.ReserveAtResult[s] = routed ? 0 : ReserveOf(side);
        }
        // Player sims stop at the result; log now, players often reload before the map event closes (FinalizeEventAux).
        if (state.PlayerSimRound >= 0) LogBattleEnd(mapEvent);
    }

    internal static void OnReinforcementWave(MapEventSide side, List<UniqueTroopDescriptor> engaged, int added)
    {
        if (!Globals.Phases.TryGetValue(side.MapEvent, out PhaseState? state)) return;
        SidePhaseData data = state.Sides[(int)side.MissionSide];
        data.WaveRoundsLeft = 1; // REAL reinforcements shoot almost on arrival; 2 mute rounds starved big armies
        for (int i = engaged.Count - added; i < engaged.Count; i++)
        {
            data.ApproachingWave.Add(engaged[i]);
            CharacterObject? troop = side.GetAllocatedTroop(engaged[i]);
            if (troop is null) continue;
            TroopProfile profile = TroopClassifier.Get(troop);
            AddAmmo(data, state.Siege is null ? profile.Class : TroopClassifier.SiegeClass(profile.Class), profile.Ammo);
        }
        if (DebugLog.Enabled) AddFieldedTiers(state, side, engaged, engaged.Count - added);
        int s = (int)side.MissionSide;
        state.Waves[s]++;
        state.Reinforced[s] += added;
        if (DebugLog.ShouldLog(side.MapEvent))
            DebugLog.Line($"SIM {Describe(side.MapEvent)}: wave {state.Waves[s]} {side.MissionSide} +{added} [{WaveTally(state, side, engaged, added)}] engaged={engaged.Count} reserve={ReserveOf(side)} morale={MoraleOf(side)} r{state.TotalRounds}");
    }

    internal static bool HasEligibleStriker(PhaseState state, MapEventSide strikerSide)
    {
        SidePhaseData data = state.Sides[(int)strikerSide.MissionSide];
        if (state.Phase != BattlePhase.Approach) return true;
        if (state.Siege is not null)
            return data.Counts[(int)TroopClass.FootArcher] > 0 && data.ArcherStrikes > 0f;
        return (data.Counts[(int)TroopClass.FootArcher] > 0 && data.ArcherStrikes > 0f)
               || (data.Counts[(int)TroopClass.JavelinCavalry] > 0 && data.JavStrikes > 0f)
               || (data.Counts[(int)TroopClass.HorseArcher] > 0 && data.HaStrikes > 0f);
    }

    internal static bool CanStrike(PhaseState state, MapEventSide side, TroopClass cls, UniqueTroopDescriptor descriptor)
    {
        SidePhaseData data = state.Sides[(int)side.MissionSide];
        if (data.WaveRoundsLeft > 0 && data.ApproachingWave.Contains(descriptor)) return false;
        if (state.Phase != BattlePhase.Approach) return true;
        return cls switch
        {
            TroopClass.FootArcher => data.ArcherStrikes > 0f,
            TroopClass.HorseArcher => data.HaStrikes > 0f,
            TroopClass.JavelinCavalry => data.JavStrikes > 0f,
            _ => false,
        };
    }
    
    private const float WallArcherMeleeShare = 0.10f; // REAL: ~10% of wall-archer kills are melee (attackers cresting the platforms)

    private static bool WallArcherMelee(PhaseState state, MapEventSide side) =>
        state.Siege is not null && state.Phase == BattlePhase.Melee
                                && side.MissionSide == BattleSideEnum.Defender && MBRandom.RandomFloat < WallArcherMeleeShare;

    // A strike is a missile strike while its class still has pool ammo; HA/JavCav who run dry
    // convert to melee cavalry behavior.
    internal static bool IsMissileStrike(PhaseState state, MapEventSide side, TroopClass cls)
    {
        SidePhaseData data = state.Sides[(int)side.MissionSide];
        return cls switch
        {
            TroopClass.FootArcher => data.ArcherStrikes > 0f && !WallArcherMelee(state, side),
            TroopClass.HorseArcher => data.HaStrikes > 0f,
            TroopClass.JavelinInfantry => data.JavStrikes > 0f,
            TroopClass.JavelinCavalry => state.Phase != BattlePhase.Melee && data.JavStrikes > 0f, // javs spent; fight as cavalry
            _ => false,
        };
    }

    // TODO-FS: pools run dry mid-battle while REAL archers shoot all battle; pace spending per round (F31). Modder's note: archers in real battle pickup ammo from the ground which is shot by the enemy.
    internal static void ConsumeAmmo(PhaseState state, MapEventSide side, TroopClass cls)
    {
        SidePhaseData data = state.Sides[(int)side.MissionSide];
        int s = (int)side.MissionSide;
        // Siege defenders' archers shoot from settlement stockpiles (unlimited in REAL);
        // javelins are carried only — REAL throws matched the pool, sim spent 3× it.
        bool stockpile = state.Siege is not null && side.MissionSide == BattleSideEnum.Defender && cls == TroopClass.FootArcher;
        // TODO-FS: a full strike is allowed from a fractional remainder (pool > 0), so pools end slightly negative (log: j=-1).
        if (cls == TroopClass.FootArcher) { if (!stockpile) data.ArcherStrikes -= 1f; state.Spent[s][0]++; }
        else if (cls == TroopClass.HorseArcher) { data.HaStrikes -= 1f; state.Spent[s][1]++; }
        else if (cls is TroopClass.JavelinInfantry or TroopClass.JavelinCavalry) { data.JavStrikes -= 1f; state.Spent[s][2]++; }
    }

    internal static bool MayBeStruck(PhaseState state, MapEventSide struckSide, TroopClass struckClass,
        UniqueTroopDescriptor descriptor, bool strikerIsMissile, TroopClass strikerClass)
    {
        SidePhaseData data = state.Sides[(int)struckSide.MissionSide];
        if (data.WaveRoundsLeft > 0 && data.ApproachingWave.Contains(descriptor)) return strikerIsMissile;
        // Siege assault: attacker archers stand off at range but still eat wall volleys
        // (REAL Pendraic ×3: 105-120 archer deaths of ~100 engaged; 0.5 gave 57-80).
        if (state.Siege is not null && state.Phase != BattlePhase.Approach && strikerIsMissile
            && struckSide.MissionSide == BattleSideEnum.Attacker && struckClass == TroopClass.FootArcher)
            return MBRandom.RandomFloat < 0.65f;
        // Siege march: attacker archers duel the wall archers; other defenders stay in cover.
        if (state.Siege is not null && state.Phase == BattlePhase.Approach
                                    && struckSide.MissionSide == BattleSideEnum.Defender && struckClass != TroopClass.FootArcher
                                    && data.Counts[(int)TroopClass.FootArcher] > 0)
            return MBRandom.RandomFloat < 0.2f;
        // TODO-FS: 'skirmishing' is never used; skirmishing HA/JavCav can be hit by infantry melee.
        // Skirmishing horse archers / jav-cav are only reachable by missiles or enemy cavalry.
        bool skirmishing = (struckClass == TroopClass.HorseArcher && data.HaStrikes > 0f)
                           || (struckClass == TroopClass.JavelinCavalry && state.Phase != BattlePhase.Melee && data.JavStrikes > 0f);
        // Back-line archers are screened from melee while their front line holds; missiles reach them.
        // Siege defenders man the contested wall itself: attackers cresting it reach the platforms.
        if (!strikerIsMissile && struckClass == TroopClass.FootArcher && data.FrontLineCount > 0)
        {
            float screen = state.Siege is not null && struckSide.MissionSide == BattleSideEnum.Defender
                ? 0.65f
                : state.Rbm ? 0.85f : 0.70f;
            return MBRandom.RandomFloat >= screen;
        }
        // TODO-FS: unreachable duplicate of the screening block above.
        // Back-line archers are screened from melee while their front line holds; missiles reach them.
        if (!strikerIsMissile && struckClass == TroopClass.FootArcher && data.FrontLineCount > 0)
            return MBRandom.RandomFloat >= (state.Rbm ? 0.85f : 0.70f);
        return true;
    }

    // One strike = one landed hit (D3): a missile that meets a shield is blocked instead of landing a reduced hit (TUNING #10).
    internal static bool IsMissileBlocked(TroopClass struckClass, bool hasShield) =>
        hasShield && MBRandom.RandomFloat < (TroopClassifier.IsCavalryClass(struckClass) ? MountedMissileBlock : FootMissileBlock);

    internal static float StrikeFactor(PhaseState state, MapEventSide strikerSide, TroopClass strikerClass, bool strikeIsMissile, TroopClass struckClass)
    {
        bool rbm = state.Rbm;
        float factor = 1f;
        if (strikeIsMissile)
        {
            // One strike = one landed hit (D3): the volley ×6, RBM archers ×1.5 and melee javelins ×4.5 bundles are gone (TUNING #8);
            // shields block instead of cutting damage (IsMissileBlocked, TUNING #10).
            if (state.Phase == BattlePhase.Approach && rbm && state.Siege is null && !state.IsRaid)
                factor *= strikerSide.MissionSide == BattleSideEnum.Defender ? DefenderHoldFire
                    : strikerClass is TroopClass.FootArcher or TroopClass.JavelinCavalry ? 1f : AttackerAdvanceFire;
            if (strikerClass == TroopClass.HorseArcher) factor *= rbm ? 1.0f : 0.80f;
            if (strikerClass is TroopClass.JavelinInfantry or TroopClass.JavelinCavalry && !rbm) factor *= 0.60f;
            if (!rbm && state.Phase != BattlePhase.Approach && strikerClass == TroopClass.FootArcher) factor *= 0.50f;
            if (state.IsRaid) factor *= RaidPenalty;
        }
        else if (strikerClass == TroopClass.MeleeCavalry || strikerClass == TroopClass.JavelinCavalry)
        {
            float charge = Settings.Instance?.ChargeBonus ?? 0.30f;
            SidePhaseData struckData = state.Sides[1 - (int)strikerSide.MissionSide];
            int total = struckData.Total;
            float spearFraction = total > 0 ? (float)struckData.Counts[(int)TroopClass.SpearInfantry] / total : 0f;
            if (state.Phase == BattlePhase.Contact) factor *= 1f + charge * (1f - spearFraction);
            else if (state.Phase == BattlePhase.Melee && rbm) factor *= 1f + charge * 0.25f * (1f - spearFraction); // cycle charging
            if (state.IsRaid) factor *= RaidPenalty;
        }
        else if (strikerClass == TroopClass.SpearInfantry) factor *= state.Siege is null ? SpearMeleeFactor : SiegeSpearMeleeFactor;
        // Wall crush: skirmishers' spears brace no better than pikes once javelins are spent.
        else if (strikerClass == TroopClass.JavelinInfantry && state.Siege is not null) factor *= SiegeSpearMeleeFactor;
        if (state.Siege is SiegeData siege)
        {
            bool attacker = strikerSide.MissionSide == BattleSideEnum.Attacker;
            if (state.Phase == BattlePhase.Approach) factor *= attacker ? 2.5f : 0.80f;
            else if (state.Phase == BattlePhase.Contact) factor *= attacker ? siege.AttackerWallFactor : siege.DefenderWallFactor;
            else factor *= attacker ? siege.AttackerMeleeFactor : siege.DefenderMeleeFactor;
            // Courtyard melee by class: REAL Pendraic ×3 def kills Inf 5-11 / Spear 21-33 / JavInf melee ~11 vs sim
            // 22 / 65 / 53, while wall archers in melee (35-61) already match — so no flat cut.
            if (!attacker && !strikeIsMissile && state.Phase == BattlePhase.Melee)
                factor *= strikerClass switch
                {
                    TroopClass.SpearInfantry => 0.45f,
                    TroopClass.MeleeInfantry => 0.40f,
                    TroopClass.JavelinInfantry => 0.25f,
                    _ => 1f,
                };
            if (state.Phase != BattlePhase.Approach && strikeIsMissile)
                factor *= attacker
                    ? strikerClass == TroopClass.FootArcher ? 0.85f : 1f
                    // Wall archers with stockpiles do the killing (REAL Pendraic def Archer/r ~420; 1.10 gave 365);
                    // jav volleys at 0.35 — REAL Pendraic def JavInf/r 31-40 kills vs 252-271 at 0.5 with an unbounded pool.
                    : strikerClass == TroopClass.FootArcher ? 1.25f
                        : strikerClass == TroopClass.JavelinInfantry ? 0.35f : 1f;
        }
        return factor * state.Form[(int)strikerSide.MissionSide];
    }
    
    internal static bool AcceptStrikerMix(PhaseState state, MapEventSide side, TroopClass cls)
    {
        if (!state.Rbm || state.Phase != BattlePhase.Melee || state.Siege is not null) return true;
        return cls switch
        {
            TroopClass.MeleeInfantry => MBRandom.RandomFloat < InfMeleeStrikeShare,
            TroopClass.MeleeCavalry => MBRandom.RandomFloat < CavMeleeStrikeShare,
            // Archers shoot while their pool lasts; the share gates only their melee strikes (TUNING #13).
            TroopClass.FootArcher => IsMissileStrike(state, side, cls) || MBRandom.RandomFloat < ArcherMeleeStrikeShare,
            _ => true,
        };
    }

    internal static void LogBattleEnd(MapEvent mapEvent)
    {
        if (!DebugLog.ShouldLog(mapEvent) || !Globals.Phases.TryGetValue(mapEvent, out PhaseState? state) || state.EndLogged) return;
        state.EndLogged = true;
        float hours = (float)(CampaignTime.Now - state.Start).ToHours;
        string end = EndReason(mapEvent, state);
        DebugLog.Line($"SIM {Describe(mapEvent)}: finished, state={mapEvent.BattleState}, winner={mapEvent.WinningSide}, rounds={state.TotalRounds}, firstKillRound={state.FirstKillRound}, hours={hours:0.0}, end={end}");
        LogSideTallies(mapEvent, state);
        DebugLog.Line($"  final phase {state.Phase} ({state.RoundsInPhase} rounds): {PhaseStats(state)}");
        if (state.Siege is SiegeData siege)
            DebugLog.Line($"  artillery kills atk(cat={siege.CatapultKills[1]} bal={siege.BallistaKills[1]} treb={siege.TrebuchetKills}) def(cat={siege.CatapultKills[0]} bal={siege.BallistaKills[0]})"
                          + $" fired atk(cat={siege.CatapultFired[1]} bal={siege.BallistaFired[1]} treb={siege.TrebuchetFired}) def(cat={siege.CatapultFired[0]} bal={siege.BallistaFired[0]})"
                          + $" towers={siege.TowersAlive}/{siege.TowersTotal} ram={(siege.RamAlive ? 1 : 0)} destroyed={siege.EnginesDestroyed}");
        DebugLog.Line(SummaryLine(mapEvent, state, hours, end));
    }

    private static string SummaryLine(MapEvent mapEvent, PhaseState state, float hours, string end)
    {
        int[] down = [Sum(state.Sides[0].Deaths), Sum(state.Sides[1].Deaths)];
        int[] fielded = [state.Initial[0] + state.Reinforced[0], state.Initial[1] + state.Reinforced[1]];
        string siege = state.Siege is SiegeData se
            ? $" atkKillsEngine={se.CatapultKills[1] + se.BallistaKills[1] + se.TrebuchetKills} defKillsEngine={se.CatapultKills[0] + se.BallistaKills[0]} wall=L{se.WallLevel} breached={se.BreachedWalls}/{se.WallCount}"
            : "";
        return $"SUMMARY v=2 src=SIM key={BattleContext.Key(mapEvent)} id={state.Id} sim={Origin(state)} aiRounds={(state.PlayerSimRound < 0 ? state.TotalRounds : state.PlayerSimRound)}"
               + $" type={mapEvent.EventType} terrain={mapEvent.EventTerrainType} playerSide={mapEvent.PlayerSide} doctrine={(state.Rbm ? "RBM" : "Vanilla")}"
               + $" dmg={SimulationHitRcmPatches.DamageModelName} calib={Settings.Instance?.RcmCalibration ?? 1f:0.00} seed={state.Seed}"
               + $" atkMaxHp={state.MaxHp[1]:0.0} defMaxHp={state.MaxHp[0]:0.0}"
               + $" atk0={state.StartTroops[1]} def0={state.StartTroops[0]} atkInitial={state.Initial[1]} defInitial={state.Initial[0]}"
               + $" atkFielded={fielded[1]} defFielded={fielded[0]} atkUnfielded={state.StartTroops[1] - fielded[1]} defUnfielded={state.StartTroops[0] - fielded[0]}"
               + $" atkKilled={down[1] - state.Wounded[1]} defKilled={down[0] - state.Wounded[0]} atkWnd={state.Wounded[1]} defWnd={state.Wounded[0]}"
               + $" atkFled={state.MoraleRouted[1]} defFled={state.MoraleRouted[0]} atkRouted={state.Routed[1]} defRouted={state.Routed[0]}"
               + $" atkAlive={state.AliveAtResult[1]} defAlive={state.AliveAtResult[0]} atkReserveEnd={state.ReserveAtResult[1]} defReserveEnd={state.ReserveAtResult[0]}"
               + $" atkWaves={state.Waves[1]} defWaves={state.Waves[0]} atkReinforced={state.Reinforced[1]} defReinforced={state.Reinforced[0]}"
               + $" atkHitsTaken={state.Hits[1]} defHitsTaken={state.Hits[0]} atkDmgPerHit={Ratio(state.Applied[1], state.Hits[1]):0.0} defDmgPerHit={Ratio(state.Applied[0], state.Hits[0]):0.0}"
               + $" atkBlockedTaken={state.Blocked[1]} defBlockedTaken={state.Blocked[0]}"
               + $" atkFsDmgPerHit={Ratio(state.Damage[1], state.Hits[1]):0.0} defFsDmgPerHit={Ratio(state.Damage[0], state.Hits[0]):0.0}"
               + $" atkHitsPerDown={Ratio(state.Hits[1], down[1]):0.00} defHitsPerDown={Ratio(state.Hits[0], down[0]):0.00}"
               + $" atkHeavyShare={Ratio(state.Heavy[1], state.Hits[1]):0.000} defHeavyShare={Ratio(state.Heavy[0], state.Hits[0]):0.000}"
               + $" atkFloorShare={Ratio(state.Floor[1], state.Hits[1]):0.000} defFloorShare={Ratio(state.Floor[0], state.Hits[0]):0.000}"
               + $" atkBase={Ratio(state.Base[1], state.Hits[1]):0.0} defBase={Ratio(state.Base[0], state.Hits[0]):0.0}"
               + $" atkForeign={Ratio(state.Foreign[1], state.Hits[1]):0.000} defForeign={Ratio(state.Foreign[0], state.Hits[0]):0.000}"
               + $" atkLeader={Ratio(state.Leader[1], state.Hits[1]):0.000} defLeader={Ratio(state.Leader[0], state.Hits[0]):0.000}"
               + $" atkPhaseF={Ratio(state.PhaseF[1], state.Hits[1]):0.000} defPhaseF={Ratio(state.PhaseF[0], state.Hits[0]):0.000}"
               + $" atkDownHits={DownHitKey(state.DownHits[1])} defDownHits={DownHitKey(state.DownHits[0])}"
               + $" atkKillsMissile={KillsOfType(state.Xtab[1], true)} defKillsMissile={KillsOfType(state.Xtab[0], true)}"
               + $" atkKillsMelee={KillsOfType(state.Xtab[1], false)} defKillsMelee={KillsOfType(state.Xtab[0], false)}"
               + $" atkMorale0={state.Morale0[1]:0.0} defMorale0={state.Morale0[0]:0.0} atkMoraleEnd={MoraleValue(mapEvent.AttackerSide):0.0} defMoraleEnd={MoraleValue(mapEvent.DefenderSide):0.0}"
               + $" winner={mapEvent.WinningSide} end={end} resolved={state.ResultRound >= 0} dur={(state.ResultRound >= 0 ? state.ResultRound : state.TotalRounds)} unit=r hours={hours:0.0}"
               + $" firstKill={state.FirstKillRound} firstMelee={state.FirstMeleeRound} t25={Landmark(state, 0.25f)} t50={Landmark(state, 0.5f)} t75={Landmark(state, 0.75f)}"
               + $" pursuit={state.PursuitRounds} atkPursuitDown={state.PursuitDowns[1]} defPursuitDown={state.PursuitDowns[0]}"
               + $" audit={Audit(mapEvent, state)} siege={state.Siege is not null}{siege}";
    }

    private static void LogSideTallies(MapEvent mapEvent, PhaseState state)
    {
        for (int s = 0; s < 2; s++)
        {
            SidePhaseData data = state.Sides[s];
            MapEventSide side = mapEvent.GetMapEventSide((BattleSideEnum)s);
            int deaths = Sum(data.Deaths);
            DebugLog.Line($"  {(BattleSideEnum)s} casualties={side.TroopCasualties - state.Cas0[s]} kills[{Tally(data.Kills)}] deaths[{Tally(data.Deaths)}] fled[{Tally(state.Fled[s])}]"
                          + $" morale={MoraleOf(side)} waves={state.Waves[s]} reinforced={state.Reinforced[s]} routed={state.Routed[s]}+{state.RoutedReserve[s]}"
                          + $" wounded={state.Wounded[s]} killed={deaths - state.Wounded[s]}"
                          + $" hitsTaken={state.Hits[s]} dmgTaken={state.Applied[s]:0} hits/kill={Ratio(state.Hits[s], deaths):0.0} dmg/hit={Ratio(state.Applied[s], state.Hits[s]):0.0}");
            DebugLog.Line($"  {(BattleSideEnum)s} xtab[{Xtab(state.Xtab[s])}]");
            DebugLog.Line($"  {(BattleSideEnum)s} hitsTaken r[{Tally(state.HitsByClass[1][s])}] m[{Tally(state.HitsByClass[0][s])}]"
                          + $" blocked r[{Tally(state.BlockedByClass[s])}] heavy r[{Tally(state.HeavyByClass[1][s])}] m[{Tally(state.HeavyByClass[0][s])}]");
            DebugLog.Line($"  {(BattleSideEnum)s} dmg/hit r[{RealBattleLog.AvgTally(state.AppliedByClass[1][s], state.HitsByClass[1][s])}] m[{RealBattleLog.AvgTally(state.AppliedByClass[0][s], state.HitsByClass[0][s])}]");
            DebugLog.Line($"  {(BattleSideEnum)s} fielded tiers[{TierHistogram(state.FieldedTier[s])}] down tiers[{TierHistogram(state.DownTier[s])}]");
            DebugLog.Line($"  {(BattleSideEnum)s} downHits[{DownHitTally(state.DownHits[s])}]");
        }
    }

    internal static string Tally(int[] byClass)
    {
        System.Text.StringBuilder sb = new();
        for (int i = 0; i < byClass.Length; i++)
        {
            if (byClass[i] == 0) continue;
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(TroopClassifier.Name((TroopClass)i)).Append(':').Append(byClass[i]);
        }
        return sb.Length > 0 ? sb.ToString() : "-";
    }
    
    internal const int XtabSize = 2 * TroopClassifier.ClassCount * TroopClassifier.ClassCount;

    internal static int XtabIndex(bool missile, TroopClass killer, TroopClass victim) =>
        (missile ? 1 : 0) * TroopClassifier.ClassCount * TroopClassifier.ClassCount + (int)killer * TroopClassifier.ClassCount + (int)victim;

    // "JavInf/r>{Spear:10 Archer:20} JavInf/m>{Inf:3}" — killer class, r=missile m=melee, victims inside.
    internal static string Xtab(int[] table)
    {
        System.Text.StringBuilder sb = new();
        int c = TroopClassifier.ClassCount;
        for (int k = 0; k < c; k++)
        for (int m = 1; m >= 0; m--)
        {
            int start = m * c * c + k * c, total = 0;
            for (int v = 0; v < c; v++) total += table[start + v];
            if (total == 0) continue;
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(TroopClassifier.Name((TroopClass)k)).Append(m == 1 ? "/r>{" : "/m>{");
            bool first = true;
            for (int v = 0; v < c; v++)
            {
                if (table[start + v] == 0) continue;
                if (!first) sb.Append(' ');
                first = false;
                sb.Append(TroopClassifier.Name((TroopClass)v)).Append(':').Append(table[start + v]);
            }
            sb.Append('}');
        }
        return sb.Length > 0 ? sb.ToString() : "-";
    }

    private static string PhaseStats(PhaseState state) =>
        $"pools atk(a={state.Sides[1].ArcherStrikes:0} h={state.Sides[1].HaStrikes:0} j={state.Sides[1].JavStrikes:0}) def(a={state.Sides[0].ArcherStrikes:0} h={state.Sides[0].HaStrikes:0} j={state.Sides[0].JavStrikes:0})"
        + $", spent atk(a={state.Spent[1][0]} h={state.Spent[1][1]} j={state.Spent[1][2]}) def(a={state.Spent[0][0]} h={state.Spent[0][1]} j={state.Spent[0][2]})"
        + $", phase hits/kills atk->def {state.PhaseHits[0]}/{state.PhaseDeaths[0]} def->atk {state.PhaseHits[1]}/{state.PhaseDeaths[1]}";
    
    // Full campaign roster per side (healthy men, per class): the engaged cap hides most of a
    // siege army, and mixed lord/garrison/militia compositions make totals meaningless alone.
    internal static string RosterLine(MapEventSide side, bool siege)
    {
        int[] counts = new int[TroopClassifier.ClassCount];
        float[] tierSums = new float[TroopClassifier.ClassCount];
        MBReadOnlyList<MapEventParty> parties = side.Parties;
        for (int p = 0; p < parties.Count; p++)
        {
            TroopRoster? roster = parties[p].Party?.MemberRoster;
            if (roster is null) continue;
            for (int i = 0; i < roster.Count; i++)
            {
                CharacterObject? troop = roster.GetCharacterAtIndex(i);
                if (troop is null) continue;
                int healthy = roster.GetElementNumber(i) - roster.GetElementWoundedNumber(i);
                if (healthy <= 0) continue;
                TroopClass cls = TroopClassifier.Get(troop).Class;
                int index = (int)(siege ? TroopClassifier.SiegeClass(cls) : cls);
                counts[index] += healthy;
                tierSums[index] += troop.Tier * healthy;
            }
        }
        return $"roster({parties.Count} parties)[{TierTally(counts, tierSums)}]";
    }
    
    // Diagnostic: mean damage of one landed hit per engaged troop pair (active model × HitQuality; before leader bonus, other mods,
    // phase and pacing): engaged-weighted mean plus the extreme matchups; averages hide the pairs that break pacing.
    private static string HitDamageStats(MapEvent mapEvent, BattleSideEnum strikerSide)
    {
        MapEventSide striker = mapEvent.GetMapEventSide(strikerSide);
        Dictionary<CharacterObject, int> strikers = EngagedTypes(striker);
        Dictionary<CharacterObject, int> targets = EngagedTypes(striker.OtherSide);
        float sum = 0f, min = float.MaxValue, max = float.MinValue;
        long weight = 0;
        CharacterObject? minS = null, minT = null, maxS = null, maxT = null;
        foreach (KeyValuePair<CharacterObject, int> s in strikers)
        foreach (KeyValuePair<CharacterObject, int> t in targets)
        {
            float f = SimulationHitRcmPatches.ZoneTableFor(s.Key, t.Key)?.Mean * SimulationHitRcmPatches.HitQuality ?? 0f;
            sum += f * (s.Value * t.Value);
            weight += (long)s.Value * t.Value;
            if (f < min) { min = f; minS = s.Key; minT = t.Key; }
            if (f > max) { max = f; maxS = s.Key; maxT = t.Key; }
        }
        return weight > 0
            ? $"avg={sum / weight:0.0} min={min:0.0}({minS?.Name}->{minT?.Name}) max={max:0.0}({maxS?.Name}->{maxT?.Name})"
            : "-";
    }
    
    // Average mission max HP of the engaged non-hero troops (D9; log only).
    private static float AverageMaxHp(MapEventSide side)
    {
        List<UniqueTroopDescriptor>? list = Globals.SimulationTroopList(side);
        if (list is null) return -1f;
        long sum = 0;
        int count = 0;
        for (int i = 0; i < list.Count; i++)
        {
            CharacterObject? troop = side.GetAllocatedTroop(list[i]);
            if (troop is null || troop.IsHero) continue;
            sum += SimulationHealthPatches.MaxHpOf(side, troop, side.GetAllocatedTroopParty(list[i]));
            count++;
        }
        return count > 0 ? (float)sum / count : -1f;
    }

    private static Dictionary<CharacterObject, int> EngagedTypes(MapEventSide side)
    {
        Dictionary<CharacterObject, int> types = [];
        List<UniqueTroopDescriptor>? list = Globals.SimulationTroopList(side);
        for (int i = 0; list is not null && i < list.Count; i++)
        {
            CharacterObject? troop = side.GetAllocatedTroop(list[i]);
            if (troop is null) continue;
            types.TryGetValue(troop, out int n);
            types[troop] = n + 1;
        }
        return types;
    }
    
    // One-shot engaged tally with tiers, log-gated only; Counts stays plain for game logic.
    private static string EngagedTierTally(MapEvent mapEvent, PhaseState state, BattleSideEnum s)
    {
        int[] counts = new int[TroopClassifier.ClassCount];
        float[] tierSums = new float[TroopClassifier.ClassCount];
        MapEventSide side = mapEvent.GetMapEventSide(s);
        List<UniqueTroopDescriptor>? list = Globals.SimulationTroopList(side);
        for (int i = 0; list is not null && i < list.Count; i++)
        {
            CharacterObject? troop = side.GetAllocatedTroop(list[i]);
            if (troop is null) continue;
            int index = (int)EffectiveClass(state, troop);
            counts[index]++;
            tierSums[index] += troop.Tier;
        }
        return TierTally(counts, tierSums);
    }
    
        internal const int TierBuckets = 8;

    internal static int TierBucket(CharacterObject troop) =>
        troop.Tier < 0 ? 0 : troop.Tier > TierBuckets - 1 ? TierBuckets - 1 : troop.Tier;
    
    internal const int DownHitBuckets = 6; // hits a troop took before going down: 0 (none recorded), 1..4, 5+

    // Log form "1:40 2:180 5+:12"; SUMMARY uses DownHitKey.
    internal static string DownHitTally(int[] buckets)
    {
        System.Text.StringBuilder sb = new();
        for (int i = 0; i < buckets.Length; i++)
        {
            if (buckets[i] == 0) continue;
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(i).Append(i == buckets.Length - 1 ? "+:" : ":").Append(buckets[i]);
        }
        return sb.Length > 0 ? sb.ToString() : "-";
    }

    // Fixed positions "0/1/2/3/4/5+".
    internal static string DownHitKey(int[] buckets)
    {
        System.Text.StringBuilder sb = new();
        for (int i = 0; i < buckets.Length; i++) sb.Append(i > 0 ? "/" : "").Append(buckets[i]);
        return sb.ToString();
    }

    // Diagnostic: per-class tier histogram, e.g. "Archer:T4=60/T5=126" — shows where the engaged cut falls.
    internal static string TierHistogram(int[,] counts)
    {
        System.Text.StringBuilder sb = new();
        for (int c = 0; c < TroopClassifier.ClassCount; c++)
        {
            bool any = false;
            for (int t = 0; t < TierBuckets; t++)
            {
                if (counts[c, t] == 0) continue;
                if (!any) sb.Append(sb.Length > 0 ? " " : "").Append(TroopClassifier.Name((TroopClass)c)).Append(':');
                else sb.Append('/');
                sb.Append('T').Append(t == TierBuckets - 1 ? "7+" : t.ToString()).Append('=').Append(counts[c, t]);
                any = true;
            }
        }
        return sb.Length > 0 ? sb.ToString() : "-";
    }

    private static string EngagedTierHistogram(MapEvent mapEvent, PhaseState state, BattleSideEnum s)
    {
        int[,] counts = new int[TroopClassifier.ClassCount, TierBuckets];
        MapEventSide side = mapEvent.GetMapEventSide(s);
        List<UniqueTroopDescriptor>? list = Globals.SimulationTroopList(side);
        for (int i = 0; list is not null && i < list.Count; i++)
        {
            CharacterObject? troop = side.GetAllocatedTroop(list[i]);
            if (troop is not null) counts[(int)EffectiveClass(state, troop), TierBucket(troop)]++;
        }
        return TierHistogram(counts);
    }

    private static string RosterTierHistogram(MapEventSide side, bool siege)
    {
        int[,] counts = new int[TroopClassifier.ClassCount, TierBuckets];
        MBReadOnlyList<MapEventParty> parties = side.Parties;
        for (int p = 0; p < parties.Count; p++)
        {
            TroopRoster? roster = parties[p].Party?.MemberRoster;
            if (roster is null) continue;
            for (int i = 0; i < roster.Count; i++)
            {
                CharacterObject? troop = roster.GetCharacterAtIndex(i);
                if (troop is null) continue;
                int healthy = roster.GetElementNumber(i) - roster.GetElementWoundedNumber(i);
                if (healthy <= 0) continue;
                TroopClass cls = TroopClassifier.Get(troop).Class;
                counts[(int)(siege ? TroopClassifier.SiegeClass(cls) : cls), TierBucket(troop)] += healthy;
            }
        }
        return TierHistogram(counts);
    }

    // Tally with per-class average tier: "Arc:80@4.2" — t3 militia and t6 elites fight nothing alike.
    internal static string TierTally(int[] counts, float[] tierSums)
    {
        System.Text.StringBuilder sb = new();
        for (int i = 0; i < counts.Length; i++)
        {
            if (counts[i] == 0) continue;
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(TroopClassifier.Name((TroopClass)i)).Append(':').Append(counts[i])
                .Append('@').Append((tierSums[i] / counts[i]).ToString("0.0"));
        }
        return sb.Length > 0 ? sb.ToString() : "-";
    }

    private static PhaseState CreateState(MapEvent mapEvent)
    {
        PhaseState state = new() { Rbm = DoctrineRbm, IsRaid = mapEvent.IsRaid };
        state.Id = DebugLog.NextBattleId();
        Globals.Phases[mapEvent] = state; // registered before the start line so Describe() prints the id
        if (DebugLog.ShouldLog(mapEvent))
        {
            // Save reloads restore the global RNG stream; reseed so repeated runs are independent samples,
            // and log the pair so a run can be replayed with MBRandom.SetSeed. Log-gated on purpose.
            uint s1 = (uint)MBRandom.NondeterministicRandomInt, s2 = (uint)MBRandom.NondeterministicRandomInt;
            MBRandom.SetSeed(s1, s2);
            state.Seed = $"{s1}/{s2}";
            state.StrikesOn = [new(1024), new(1024)]; // strikes taken per troop (xDownHits); logged battles only
        }
        state.Start = CampaignTime.Now;
        state.StartTroops[0] = mapEvent.DefenderSide.TroopCount;
        state.StartTroops[1] = mapEvent.AttackerSide.TroopCount;
        if (!mapEvent.IsSiegeAssault)
            for (int i = 0; i < 2; i++) state.Form[i] = 0.9f + 0.2f * MBRandom.RandomFloat;
        if (mapEvent.IsSiegeAssault) state.Siege = SiegeAssault.CreateData(mapEvent);
        Recount(mapEvent, state);
        InitAmmo(mapEvent, state);
        state.ApproachRounds = state.Siege is null ? ComputeApproachRounds(mapEvent, state) : 3; // ~3-minute march
        if (state.ApproachRounds <= 0) state.Phase = BattlePhase.Contact;
        InitLedger(mapEvent, state);
        if (DebugLog.ShouldLog(mapEvent))
        {
            for (int s = 0; s < 2; s++) state.MaxHp[s] = AverageMaxHp(mapEvent.GetMapEventSide((BattleSideEnum)s));
            DebugLog.Line($"SIM {Describe(mapEvent)}: start, doctrine={(state.Rbm ? "RBM" : "Vanilla")}, seed={state.Seed}, terrain={mapEvent.EventTerrainType}, approachRounds={state.ApproachRounds}, form atk={state.Form[1]:0.00} def={state.Form[0]:0.00}"
                          + $", morale atk={MoraleOf(mapEvent.AttackerSide)} def={MoraleOf(mapEvent.DefenderSide)}, reserve atk={ReserveOf(mapEvent.AttackerSide)} def={ReserveOf(mapEvent.DefenderSide)}"
                          + $", dmg={SimulationHitRcmPatches.DamageModelName} calib={Settings.Instance?.RcmCalibration ?? 1f:0.00} horseShare={Settings.Instance?.HorseHitShare ?? 25}% maxHp atk={state.MaxHp[1]:0.0} def={state.MaxHp[0]:0.0}");
            DebugLog.Line($"  ctx {BattleContext.Line(mapEvent)}");
            DebugLog.Line($"  {BattleContext.PatchOwnersLine()}"); // at battle time: the session header can predate late patchers (Mettle)
            if (state.Siege is SiegeData siege)
                DebugLog.Line($"  siege engines: def(cat={siege.Catapults[0]} bal={siege.Ballistas[0]}) atk(cat={siege.Catapults[1]} bal={siege.Ballistas[1]} treb={siege.Trebuchets}) towers={siege.TowersTotal} ram={(siege.RamAlive ? 1 : 0)} wall=L{siege.WallLevel} breached={siege.BreachedWalls}/{siege.WallCount}");
            for (int s = 0; s < 2; s++)
                DebugLog.Line($"  {(BattleSideEnum)s} engaged[{EngagedTierTally(mapEvent, state, (BattleSideEnum)s)}] ammo(archer={state.Sides[s].ArcherStrikes:0} ha={state.Sides[s].HaStrikes:0} jav={state.Sides[s].JavStrikes:0})");
            for (int s = 0; s < 2; s++)
                DebugLog.Line($"  {(BattleSideEnum)s} {RosterLine(mapEvent.GetMapEventSide((BattleSideEnum)s), state.Siege is not null)}");
            for (int s = 0; s < 2; s++)
                DebugLog.Line($"  {(BattleSideEnum)s} engaged tiers[{EngagedTierHistogram(mapEvent, state, (BattleSideEnum)s)}]");
            for (int s = 0; s < 2; s++)
                DebugLog.Line($"  {(BattleSideEnum)s} roster tiers[{RosterTierHistogram(mapEvent.GetMapEventSide((BattleSideEnum)s), state.Siege is not null)}]");
            DebugLog.Line($"  hit damage atk->def: {HitDamageStats(mapEvent, BattleSideEnum.Attacker)}");
            DebugLog.Line($"  hit damage def->atk: {HitDamageStats(mapEvent, BattleSideEnum.Defender)}");
        }
        return state;
    }

    private static void Recount(MapEvent mapEvent, PhaseState state)
    {
        for (int s = 0; s < 2; s++)
        {
            SidePhaseData data = state.Sides[s];
            for (int i = 0; i < data.Counts.Length; i++) data.Counts[i] = 0;
            MapEventSide side = mapEvent.GetMapEventSide((BattleSideEnum)s);
            List<UniqueTroopDescriptor>? list = Globals.SimulationTroopList(side);
            if (list is null) continue;
            for (int i = 0; i < list.Count; i++)
            {
                CharacterObject? troop = side.GetAllocatedTroop(list[i]);
                if (troop is not null) data.Counts[(int)EffectiveClass(state, troop)]++;
            }
        }
    }

    private static void InitAmmo(MapEvent mapEvent, PhaseState state)
    {
        for (int s = 0; s < 2; s++)
        {
            SidePhaseData data = state.Sides[s];
            MapEventSide side = mapEvent.GetMapEventSide((BattleSideEnum)s);
            List<UniqueTroopDescriptor>? list = Globals.SimulationTroopList(side);
            if (list is null) continue;
            for (int i = 0; i < list.Count; i++)
            {
                CharacterObject? troop = side.GetAllocatedTroop(list[i]);
                if (troop is null) continue;
                TroopProfile profile = TroopClassifier.Get(troop);
                AddAmmo(data, state.Siege is null ? profile.Class : TroopClassifier.SiegeClass(profile.Class), profile.Ammo);
            }
        }
    }

    private static void AddAmmo(SidePhaseData data, TroopClass cls, int ammo)
    {
        switch (cls)
        {
            case TroopClass.FootArcher: data.ArcherStrikes += ammo * StrikesPerArcherAmmo; break;
            case TroopClass.HorseArcher: data.HaStrikes += ammo * StrikesPerHaAmmo; break;
            case TroopClass.JavelinInfantry:
            case TroopClass.JavelinCavalry: data.JavStrikes += ammo * StrikesPerJavAmmo; break;
        }
    }

    private static int ComputeApproachRounds(MapEvent mapEvent, PhaseState state)
    {
        SidePhaseData attacker = state.Sides[(int)BattleSideEnum.Attacker];
        SidePhaseData defender = state.Sides[(int)BattleSideEnum.Defender];
        int attackerTotal = attacker.Total, defenderTotal = defender.Total;
        if (attacker.MissileCount == 0 && defender.MissileCount == 0) return 0;

        float rounds = Settings.Instance?.ApproachRounds ?? 4;
        // The side with the smaller missile fraction closes the distance, but either side's
        // cavalry forces contact early (sally anchor: cav-heavy defender ended the fight in <5 min).
        float attackerMissileFrac = attackerTotal > 0 ? (float)attacker.MissileCount / attackerTotal : 0f;
        float defenderMissileFrac = defenderTotal > 0 ? (float)defender.MissileCount / defenderTotal : 0f;
        SidePhaseData closing = attackerMissileFrac <= defenderMissileFrac ? attacker : defender;
        float cavFrac = MathF.Max(CavalryFraction(attacker), CavalryFraction(defender));
        if (cavFrac >= 0.5f) rounds *= 0.4f;
        else if (cavFrac >= 0.25f) rounds *= 0.7f;

        TerrainType terrain = mapEvent.EventTerrainType;
        if (terrain is TerrainType.Forest or TerrainType.Snow) rounds *= 0.6f;
        else if (terrain is TerrainType.Plain or TerrainType.Steppe or TerrainType.Desert) rounds *= 1.2f;

        if (!state.Rbm)
        {
            // Vanilla AI blob-charges unless the closing side's leader actually knows tactics.
            MapEventSide closingSide = closing == attacker ? mapEvent.AttackerSide : mapEvent.DefenderSide;
            int tactics = closingSide.LeaderParty?.LeaderHero?.GetSkillValue(DefaultSkills.Tactics) ?? 0;
            rounds *= 0.3f + 0.7f * MathF.Min(tactics, 150) / 150f;
        }
        if (mapEvent.IsNavalMapEvent) rounds = 1f; // ships close fast; brief volley exchange
        return MBMath.ClampInt(MathF.Round(rounds), 1, 8);
    }
    
    private static float CavalryFraction(SidePhaseData side)
    {
        int total = side.Total;
        return total > 0
            ? (float)(side.Counts[(int)TroopClass.MeleeCavalry] + side.Counts[(int)TroopClass.JavelinCavalry]) / total
            : 0f;
    }

    private static bool BothSidesOutOfApproachAmmo(PhaseState state)
    {
        for (int s = 0; s < 2; s++)
        {
            SidePhaseData d = state.Sides[s];
            if (d.ArcherStrikes > 0f || d.JavStrikes > 0f || d.HaStrikes > 0f) return false;
        }
        return true;
    }

    private static bool IsBelowRetreatStrength(MapEventSide side)
    {
        int remaining = side.NumRemainingSimulationTroops;
        if (Globals.Reserves.TryGetValue(side, out SimulationReserve? reserve)) remaining += reserve.Troops.Count;
        int initial = side.HealthyTroopCountAtMapEventStart;
        return initial > 20 && remaining > 0 && remaining < initial * RetreatStrengthRatio;
    }

    private static void Transition(MapEvent mapEvent, PhaseState state, BattlePhase next)
    {
        state.Phase = next;
        state.RoundsInPhase = 1;
        if (DebugLog.ShouldLog(mapEvent))
        {
            string extra = state.Siege is SiegeData siege && next == BattlePhase.Contact
                ? $", wallFactors(atk={siege.AttackerWallFactor:0.00} def={siege.DefenderWallFactor:0.00}) towers={siege.TowersAlive}/{siege.TowersTotal}"
                : "";
            string pools = $", pools atk(a={state.Sides[1].ArcherStrikes:0} h={state.Sides[1].HaStrikes:0} j={state.Sides[1].JavStrikes:0}) def(a={state.Sides[0].ArcherStrikes:0} h={state.Sides[0].HaStrikes:0} j={state.Sides[0].JavStrikes:0})";
            string spent = $", spent atk(a={state.Spent[1][0]} h={state.Spent[1][1]} j={state.Spent[1][2]}) def(a={state.Spent[0][0]} h={state.Spent[0][1]} j={state.Spent[0][2]})";
            string hpk = $", phase hits/kills atk->def {state.PhaseHits[0]}/{state.PhaseDeaths[0]} def->atk {state.PhaseHits[1]}/{state.PhaseDeaths[1]}";
            DebugLog.Line($"SIM {Describe(mapEvent)}: phase -> {next} r{state.TotalRounds} (A:{mapEvent.AttackerSide.TroopCasualties} D:{mapEvent.DefenderSide.TroopCasualties} casualties so far){extra}, {PhaseStats(state)}");
        }
        for (int i = 0; i < 2; i++)
        {
            state.PhaseHits[i] = 0;
            state.PhaseDeaths[i] = 0;
            state.Spent[i][0] = state.Spent[i][1] = state.Spent[i][2] = 0;
        }
    }
    
    private static readonly int[] DeltaBuffer = new int[TroopClassifier.ClassCount];

    // Per-class delta since previous snapshot; rebaselines `last` in place.
    private static string DeltaTally(int[] current, int[] last)
    {
        for (int i = 0; i < TroopClassifier.ClassCount; i++)
        {
            DeltaBuffer[i] = current[i] - last[i];
            last[i] = current[i];
        }
        return Tally(DeltaBuffer);
    }

    private static string Describe(MapEvent mapEvent) =>
        $"#{(Globals.Phases.TryGetValue(mapEvent, out PhaseState? s) ? s.Id : 0)} {mapEvent.EventType} atk={mapEvent.AttackerSide.LeaderParty?.Name}({mapEvent.AttackerSide.TroopCount}) def={mapEvent.DefenderSide.LeaderParty?.Name}({mapEvent.DefenderSide.TroopCount})";
    
    // FS side of a strike (SimulateHit Last postfix): final FS damage and its parts (raw = before the 1 … cap clamp).
    internal static void OnHit(PhaseState state, MapEventSide struckSide, float damage, TroopClass struckClass, bool missile,
        float hit, float leader, float foreign, float phase, bool heavy, bool floor)
    {
        int s = (int)struckSide.MissionSide, m = missile ? 1 : 0;
        state.Hits[s]++;
        state.PhaseHits[s]++;
        state.Damage[s] += damage;
        state.HitsByClass[m][s][(int)struckClass]++;
        state.Base[s] += hit;
        state.Leader[s] += leader;
        state.Foreign[s] += foreign;
        state.PhaseF[s] += phase;
        if (heavy)
        {
            state.Heavy[s]++;
            state.HeavyByClass[m][s][(int)struckClass]++;
        }
        if (floor) state.Floor[s]++;
    }
    
    // A missile strike stopped by a shield (SimulateHit Last postfix): no damage, not a landed hit.
    internal static void OnBlocked(PhaseState state, MapEventSide struckSide, TroopClass struckClass)
    {
        int s = (int)struckSide.MissionSide;
        state.Blocked[s]++;
        state.BlockedByClass[s][(int)struckClass]++;
    }

    // Applied side of a strike (ApplySimulationDamageToSelectedTroop postfix): damage after Mettle and the int cast;
    // strikes taken per troop, bucketed when it goes down (the downing strike counts, as REAL counts the killing hit).
    internal static void OnStrikeApplied(PhaseState state, MapEventSide struckSide, int damage, bool down, bool missile,
        TroopClass struckClass, UniqueTroopDescriptor struck, CharacterObject? troop)
    {
        int s = (int)struckSide.MissionSide;
        state.Applied[s] += damage;
        state.AppliedByClass[missile ? 1 : 0][s][(int)struckClass] += damage;
        if (down && troop is not null) state.DownTier[s][(int)struckClass, TierBucket(troop)]++;
        if (state.StrikesOn is null) return;
        Dictionary<UniqueTroopDescriptor, int> taken = state.StrikesOn[s];
        taken.TryGetValue(struck, out int count);
        if (!down)
        {
            taken[struck] = count + 1;
            return;
        }
        taken.Remove(struck);
        state.DownHits[s][count + 1 < DownHitBuckets - 1 ? count + 1 : DownHitBuckets - 1]++;
    }

    internal static void OnMoraleRout(MapEventSide side, CharacterObject troop)
    {
        if (!Globals.Phases.TryGetValue(side.MapEvent, out PhaseState? state)) return;
        int s = (int)side.MissionSide;
        state.MoraleRouted[s]++;
        state.Fled[s][(int)EffectiveClass(state, troop)]++;
    }

    // Called before vanilla routs the side: engaged and benched troops it is about to rout.
    internal static void OnSideRout(MapEventSide side, int engaged, int reserve)
    {
        if (!Globals.Phases.TryGetValue(side.MapEvent, out PhaseState? state)) return;
        int s = (int)side.MissionSide;
        state.Routed[s] += engaged;
        state.RoutedReserve[s] += reserve;
        if (!DebugLog.ShouldLog(side.MapEvent)) return;
        string reason = state.RetreatBroken ? "rbm15"
            : Globals.Morale.TryGetValue(side, out SimulationMorale? m) && m.Current <= 0f ? "morale0"
            : "vanilla";
        state.RoutReason = $"{side.MissionSide}:{reason}";
        DebugLog.Line($"SIM {Describe(side.MapEvent)}: ROUT {side.MissionSide} reason={reason} morale={MoraleOf(side)} engaged={engaged} reserve={reserve} initial={side.HealthyTroopCountAtMapEventStart} r{state.TotalRounds}");
    }

    internal static int Sum(int[] a)
    {
        int total = 0;
        for (int i = 0; i < a.Length; i++) total += a[i];
        return total;
    }

    private static float Ratio(float num, float den) => den > 0f ? num / den : -1f;
    private static float MoraleValue(MapEventSide side) => Globals.Morale.TryGetValue(side, out SimulationMorale? m) ? m.Current : -1f;

    // player = began in Send Troops (pairable), ai = AI battle, joined = Send Troops on a battle the AI had simulated this session.
    private static string Origin(PhaseState state) => state.PlayerSimRound < 0 ? "ai" : state.PlayerSimRound == 0 ? "player" : "joined";

    // SUMMARY v=2 baselines at state start; vanilla TroopCasualties counts from map-event start.
    private static void InitLedger(MapEvent mapEvent, PhaseState state)
    {
        for (int s = 0; s < 2; s++)
        {
            MapEventSide side = mapEvent.GetMapEventSide((BattleSideEnum)s);
            state.Cas0[s] = side.TroopCasualties;
            state.Initial[s] = side.NumRemainingSimulationTroops;
            state.Morale0[s] = MoraleValue(side);
            if (DebugLog.Enabled) AddFieldedTiers(state, side, Globals.SimulationTroopList(side), 0);
        }
    }
    
    private static void AddFieldedTiers(PhaseState state, MapEventSide side, List<UniqueTroopDescriptor>? list, int from)
    {
        for (int i = from; list is not null && i < list.Count; i++)
        {
            CharacterObject? troop = side.GetAllocatedTroop(list[i]);
            if (troop is not null) state.FieldedTier[(int)side.MissionSide][(int)EffectiveClass(state, troop), TierBucket(troop)]++;
        }
    }

    // Missile or melee strike kills by one side since the previous snapshot; rebaselines.
    private static int KillDelta(PhaseState state, int side, bool missile)
    {
        int total = KillsOfType(state.Xtab[side], missile);
        int[] last = state.LastKillsByType[side];
        int index = missile ? 1 : 0;
        int delta = total - last[index];
        last[index] = total;
        return delta;
    }

    private static int KillsOfType(int[] xtab, bool missile)
    {
        int half = TroopClassifier.ClassCount * TroopClassifier.ClassCount, total = 0;
        for (int i = missile ? half : 0, end = i + half; i < end; i++) total += xtab[i];
        return total;
    }

    // Round by which this fraction of all downs (both sides) had fallen; pairs with REAL t25/t50/t75 seconds.
    private static int Landmark(PhaseState state, float fraction)
    {
        List<int> downs = state.DownsPerRound;
        int total = 0;
        for (int i = 0; i < downs.Count; i++) total += downs[i];
        if (total == 0) return -1;
        int target = MathF.Ceiling(fraction * total), seen = 0;
        for (int i = 0; i < downs.Count; i++)
        {
            seen += downs[i];
            if (seen >= target) return i + 1;
        }
        return downs.Count;
    }

    // <side>:rbm15|morale0|vanilla (side rout), <side>:runaway (vanilla pursuit), <loser>:wipe; unresolved = no result.
    private static string EndReason(MapEvent mapEvent, PhaseState state)
    {
        if (state.RoutReason != "-") return state.RoutReason;
        if (state.ResultRound < 0) return "unresolved";
        if (state.PursuitRounds > 0 && mapEvent.RetreatingSide != BattleSideEnum.None) return $"{mapEvent.RetreatingSide}:runaway";
        return mapEvent.WinningSide switch
        {
            BattleSideEnum.Attacker => "Defender:wipe",
            BattleSideEnum.Defender => "Attacker:wipe",
            _ => "none",
        };
    }

    // TroopCasualties since start = downs + fled + routed (engaged + benched); player sims also balance
    // fielded = downs + fled + routed + alive at the result.
    private static string Audit(MapEvent mapEvent, PhaseState state)
    {
        System.Text.StringBuilder sb = new();
        for (int s = 1; s >= 0; s--)
        {
            string tag = s == 1 ? "atk:" : "def:";
            int down = Sum(state.Sides[s].Deaths);
            int cas = mapEvent.GetMapEventSide((BattleSideEnum)s).TroopCasualties - state.Cas0[s];
            int tracked = down + state.MoraleRouted[s] + state.Routed[s] + state.RoutedReserve[s];
            if (cas != tracked) sb.Append(sb.Length > 0 ? "," : "").Append(tag).Append("cas").Append(cas).Append('/').Append(tracked);
            if (state.PlayerSimRound != 0 || state.ResultRound < 0) continue;
            int fielded = state.Initial[s] + state.Reinforced[s];
            int accounted = down + state.MoraleRouted[s] + state.Routed[s] + state.AliveAtResult[s];
            if (fielded != accounted) sb.Append(sb.Length > 0 ? "," : "").Append(tag).Append("field").Append(fielded).Append('/').Append(accounted);
        }
        return sb.Length > 0 ? sb.ToString() : "ok";
    }
    
    private static string MoraleOf(MapEventSide side) => Globals.Morale.TryGetValue(side, out SimulationMorale? m) ? m.Current.ToString("0") : "-";
    private static int ReserveOf(MapEventSide side) => Globals.Reserves.TryGetValue(side, out SimulationReserve? r) ? r.Troops.Count : 0;

    // Log-gated one-shot: class tally of the troops appended by this wave.
    private static string WaveTally(PhaseState state, MapEventSide side, List<UniqueTroopDescriptor> engaged, int added)
    {
        int[] counts = new int[TroopClassifier.ClassCount];
        for (int i = engaged.Count - added; i < engaged.Count; i++)
        {
            CharacterObject? troop = side.GetAllocatedTroop(engaged[i]);
            if (troop is not null) counts[(int)EffectiveClass(state, troop)]++;
        }
        return Tally(counts);
    }
}