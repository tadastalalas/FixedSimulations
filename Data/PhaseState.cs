using System.Collections.Generic;
using FixedSimulations.Simulation;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;

namespace FixedSimulations.Data;

// Phase state and log ledger of one simulated battle.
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
    // SUMMARY v=2 ledger (log only; schema in Docs/CALIBRATION.md). Side index as above.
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
    internal readonly float[] Captain = new float[2];    //   captains, war banners and the perks of heroes,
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
