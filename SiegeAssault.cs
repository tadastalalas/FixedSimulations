using System.Collections.Generic;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.CampaignSystem.Siege;
using TaleWorlds.Core;
using TaleWorlds.Library;

namespace FixedSimulations;

internal sealed class SiegeData
{
    internal int WallLevel = 1;
    internal int CounterBatteryHits;
    internal bool AttackerHadArtillery;

    private float LevelAttackerBase => WallLevel switch { <= 1 => 0.85f, 2 => 0.70f, _ => 0.60f };
    private float LevelDefenderBase => WallLevel switch { <= 1 => 1.15f, 2 => 1.30f, _ => 1.40f };
    internal readonly int[] Catapults = new int[2];   // [0]=Defender, [1]=Attacker
    internal readonly int[] Ballistas = new int[2];
    internal int Trebuchets;                          // attacker only
    internal readonly float[] CatapultShots = new float[2];
    internal readonly float[] BallistaShots = new float[2];
    internal float TrebuchetShots;
    internal int TowersTotal;
    internal int TowersAlive;
    internal int TowerHits;
    internal bool RamAlive;
    internal int RamHits;
    internal bool Breached;
    internal readonly int[] CatapultKills = new int[2];
    internal readonly int[] BallistaKills = new int[2];
    internal int TrebuchetKills;
    internal int EnginesDestroyed;
    internal bool ArtilleryFailed;
    internal bool LogLines;
    internal readonly int[] CatapultFired = new int[2];
    internal readonly int[] BallistaFired = new int[2];
    internal int TrebuchetFired;
    internal int WallCount;
    internal int BreachedWalls;
    
    internal readonly int[] LastEngineKillTotals = new int[2];

    internal int EngineKillDelta(int side)
    {
        int total = side == 1 ? CatapultKills[1] + BallistaKills[1] + TrebuchetKills : CatapultKills[0] + BallistaKills[0];
        int delta = total - LastEngineKillTotals[side];
        LastEngineKillTotals[side] = total;
        return delta;
    }

    // Anchors: L1 sieges ran attacker-favored (R 0.44-0.75), L2 defender-favored (R 1.25-3.7),
    // breach ≈ L1 (Drapand 0.84). Tower loss is a mild choke, not a cliff (Diathma: tower died,
    // attacker still won at 0.75:1).
    internal float AttackerWallFactor
    {
        get
        {
            if (Breached) return 0.95f;
            float factor = LevelAttackerBase;
            if (TowersTotal == 0 || TowersAlive == 0) return factor * 0.85f;
            for (int i = TowersAlive; i < TowersTotal; i++) factor *= 0.92f;
            return factor;
        }
    }

    internal float DefenderWallFactor => Breached ? 1.05f
        : LevelDefenderBase + (TowersTotal > 0 && TowersAlive == 0 ? 0.10f : 0f);

    // The wall advantage persists through the long melee grind, reduced but level-dependent.
    internal float AttackerMeleeFactor => Breached ? 1f : WallLevel switch { <= 1 => 1.00f, 2 => 0.90f, _ => 0.85f };
    // Breach: fight spills into the courtyard; REAL Pendraic ×3 had def Spear/Inf melee kills at ¼ of sim's 1.0.
    internal float DefenderMeleeFactor => Breached ? 0.6f : WallLevel switch { <= 1 => 1.05f, 2 => 1.20f, _ => 1.30f };
}

// Reads the live SiegeEvent (engine counts, breach state) and converts artillery into
// per-round simulated casualties: engine-priority targeting during the march, anti-archer
// fire at the walls, scattered low-yield fire against reinforcement waves.
internal static class SiegeAssault
{
    private const int CatapultRate = 3;   // shots per simulated round (~1 minute of mission time)
    private const int BallistaRate = 6;
    private const int TrebuchetRate = 2;
    private const int CatapultAmmo = 24;
    private const int BallistaAmmo = 40;
    private const int TrebuchetAmmo = 16;
    private const int HitsToFellEngine = 6;
    private const int RamHitsToFell = 6;          // low, armored, hard to hit: REAL rams reached the wall 3/3
    private const float EngineTargetShare = 0.4f;
    private const float RamTargetShare = 0.15f;   // once towers are down, most shots go back to troops
    private const float CounterBatteryShare = 0.5f;
    private const int CounterBatteryHitsToKill = 3;
    private const int TowerRaceRounds = 2;            // towers dock ~2 approach rounds in (REAL 115-220s)
    private const float AttackerCatKillChance = 0.15f; // REAL: onager 1/28, 3/27 vs battlement cover
    private const float AttackerBalKillChance = 0.25f; // REAL: ballista 18/52
    private const float AttackerTrebKillChance = 0.15f;

    internal static SiegeData CreateData(MapEvent mapEvent)
    {
        SiegeData data = new();
        data.LogLines = DebugLog.ShouldLog(mapEvent);
        Settlement? settlement = mapEvent.MapEventSettlement;
        data.WallLevel = settlement?.Town?.GetWallLevel() ?? 1;
        SiegeEvent? siegeEvent = settlement?.SiegeEvent;
        if (siegeEvent is null) return data;
        CountRanged(siegeEvent.GetSiegeEventSide(BattleSideEnum.Defender), data, 0);
        ISiegeEventSide attacker = siegeEvent.GetSiegeEventSide(BattleSideEnum.Attacker);
        CountRanged(attacker, data, 1);
        data.AttackerHadArtillery = data.Catapults[1] + data.Ballistas[1] + data.Trebuchets > 0;
        SiegeEvent.SiegeEngineConstructionProgress[] melee = attacker.SiegeEngines.DeployedMeleeSiegeEngines;
        for (int i = 0; i < melee.Length; i++)
        {
            SiegeEvent.SiegeEngineConstructionProgress? engine = melee[i];
            if (engine is null || !engine.IsActive) continue;
            SiegeEngineType type = engine.SiegeEngine;
            if (type == DefaultSiegeEngineTypes.SiegeTower || type == DefaultSiegeEngineTypes.HeavySiegeTower) data.TowersTotal++;
            else if (type == DefaultSiegeEngineTypes.Ram || type == DefaultSiegeEngineTypes.ImprovedRam) data.RamAlive = true;
        }
        data.TowersAlive = data.TowersTotal;
        if (settlement is not null)
        {
            MBReadOnlyList<float> walls = settlement.SettlementWallSectionHitPointsRatioList;
            data.WallCount = walls.Count;
            for (int i = 0; i < walls.Count; i++) if (walls[i] <= 0f) data.BreachedWalls++;
            data.Breached = data.BreachedWalls > 0;
        }
        return data;
    }

    internal static void FireRoundInternal(MapEvent mapEvent, PhaseState state)
    {
        SiegeData siege = state.Siege!;
        bool march = state.Phase == BattlePhase.Approach;
        bool wallFight = state.Phase == BattlePhase.Contact;
        bool attackerWave = state.Sides[(int)BattleSideEnum.Attacker].WaveRoundsLeft > 0;
        // Once the walls are contested, engines only harass reinforcement waves still crossing.
        if (!march && !wallFight && !attackerWave) return;
        MapEventSide attackerSide = mapEvent.AttackerSide;
        MapEventSide defenderSide = mapEvent.DefenderSide;
        
        // Splash lethality scales with target packing (REAL kills/shot: ~4.5 vs 3534 attackers
        // at Lageta, ~1.3 vs 513 at Gersegos; flat rates death-spiral small armies).
        float density = MBMath.ClampFloat(attackerSide.TroopCount / 2000f, 0.33f, 1.75f);

        int shots = TakeShots(siege.CatapultShots, 0, siege.Catapults[0] * CatapultRate);
        siege.CatapultFired[0] += shots;
        for (int i = 0; i < shots; i++)
        {
            if (march)
            {
                if (AttackerArtilleryAlive(siege) && MBRandom.RandomFloat < CounterBatteryShare)
                {
                    HitAttackerArtillery(siege);
                    continue;
                }
                // Tower race only inside the dock window, and only when no attacker battery ever
                // distracted the crews (REAL: 0/13 towers lost with a decoy present, ~1/4 without).
                if (state.RoundsInPhase <= TowerRaceRounds && !siege.AttackerHadArtillery
                    && (siege.TowersAlive > 0
                        ? MBRandom.RandomFloat < EngineTargetShare
                        : siege.RamAlive && MBRandom.RandomFloat < RamTargetShare))
                {
                    HitEngine(siege);
                    continue;
                }
            }
            int kills = ScaleKills(attackerWave && !march ? MBRandom.RandomInt(4)      // scattered runners: 0-3
                : march ? 1 + MBRandom.RandomInt(3)                                    // spread column: 1-3
                : 1 + MBRandom.RandomInt(4), density);                                 // packed assault at walls: 1-4
            siege.CatapultKills[0] += ApplyKills(attackerSide, defenderSide, kills, state);
        }
        // Defender ballistas: double rate, one sure target per bolt.
        shots = TakeShots(siege.BallistaShots, 0, siege.Ballistas[0] * BallistaRate);
        siege.BallistaFired[0] += shots;
        for (int i = 0; i < shots; i++)
            siege.BallistaKills[0] += ApplyKills(attackerSide, defenderSide, ScaleKills(1, density), state);

        if (!march && !wallFight) return;
        // Attacker artillery vs battlement cover: mostly chips stone, rarely a man (REAL 0.1-0.35 K/S).
        shots = TakeShots(siege.CatapultShots, 1, siege.Catapults[1] * CatapultRate);
        siege.CatapultFired[1] += shots;
        for (int i = 0; i < shots; i++)
            if (MBRandom.RandomFloat < AttackerCatKillChance)
                siege.CatapultKills[1] += ApplyKills(defenderSide, attackerSide, 1, state);
        shots = TakeShots(siege.BallistaShots, 1, siege.Ballistas[1] * BallistaRate);
        siege.BallistaFired[1] += shots;
        for (int i = 0; i < shots; i++)
            if (MBRandom.RandomFloat < AttackerBalKillChance)
                siege.BallistaKills[1] += ApplyKills(defenderSide, attackerSide, 1, state);
        shots = MathF.Min(siege.Trebuchets * TrebuchetRate, (int)siege.TrebuchetShots);
        siege.TrebuchetShots -= shots;
        siege.TrebuchetFired += shots;
        for (int i = 0; i < shots; i++)
            if (MBRandom.RandomFloat < AttackerTrebKillChance)
                siege.TrebuchetKills += ApplyKills(defenderSide, attackerSide, 1, state);
    }
    
    internal static void FireRound(MapEvent mapEvent, PhaseState state)
    {
        if (state.Siege!.ArtilleryFailed) return;
        try
        {
            FireRoundInternal(mapEvent, state);
        }
        catch (System.Exception e) // interop boundary: third-party healing-model patches run inside our damage calls
        {
            state.Siege.ArtilleryFailed = true;
            DebugLog.Line($"SIM siege: artillery disabled for this battle, third-party model threw: {e.GetType().Name}: {e.Message}\n{e.StackTrace}");
        }
    }

    private static void CountRanged(ISiegeEventSide side, SiegeData data, int index)
    {
        SiegeEvent.SiegeEngineConstructionProgress[] ranged = side.SiegeEngines.DeployedRangedSiegeEngines;
        for (int i = 0; i < ranged.Length; i++)
        {
            SiegeEvent.SiegeEngineConstructionProgress? engine = ranged[i];
            if (engine is null || !engine.IsActive) continue;
            SiegeEngineType type = engine.SiegeEngine;
            if (type == DefaultSiegeEngineTypes.Ballista || type == DefaultSiegeEngineTypes.FireBallista)
            {
                data.Ballistas[index]++;
                data.BallistaShots[index] += BallistaAmmo;
            }
            else if (type == DefaultSiegeEngineTypes.Trebuchet || type == DefaultSiegeEngineTypes.FireTrebuchet)
            {
                if (index != 1) continue;
                data.Trebuchets++;
                data.TrebuchetShots += TrebuchetAmmo;
            }
            else // Catapult, FireCatapult, Onager, FireOnager, Bricole
            {
                data.Catapults[index]++;
                data.CatapultShots[index] += CatapultAmmo;
            }
        }
    }

    private static int TakeShots(float[] pool, int index, int rate)
    {
        int shots = MathF.Min(rate, (int)pool[index]);
        pool[index] -= shots;
        return shots;
    }
    
    // Scales a kill count by density; the fractional remainder resolves probabilistically.
    private static int ScaleKills(int baseKills, float factor)
    {
        float scaled = baseKills * factor;
        int whole = (int)scaled;
        if (MBRandom.RandomFloat < scaled - whole) whole++;
        return whole;
    }

    private static void HitEngine(SiegeData siege)
    {
        if (siege.TowersAlive > 0)
        {
            if (++siege.TowerHits < HitsToFellEngine) return;
            siege.TowerHits = 0;
            siege.TowersAlive--;
            siege.EnginesDestroyed++;
            if (siege.LogLines) DebugLog.Line($"SIM siege: defender artillery destroys a siege tower ({siege.TowersAlive}/{siege.TowersTotal} left)");
        }
        else if (siege.RamAlive && ++siege.RamHits >= RamHitsToFell)
        {
            siege.RamAlive = false;
            siege.EnginesDestroyed++;
            if (siege.LogLines) DebugLog.Line("SIM siege: defender artillery destroys the ram");
        }
    }
    
    private static bool AttackerArtilleryAlive(SiegeData siege) =>
        siege.Ballistas[1] + siege.Catapults[1] + siege.Trebuchets > 0;

    private static void HitAttackerArtillery(SiegeData siege)
    {
        if (++siege.CounterBatteryHits < CounterBatteryHitsToKill) return;
        siege.CounterBatteryHits = 0;
        siege.EnginesDestroyed++;
        string piece = siege.Ballistas[1] > 0 ? "ballista" : siege.Catapults[1] > 0 ? "catapult" : "trebuchet";
        if (siege.Ballistas[1] > 0) siege.Ballistas[1]--;
        else if (siege.Catapults[1] > 0) siege.Catapults[1]--;
        else siege.Trebuchets--;
        if (siege.LogLines) DebugLog.Line($"SIM siege: defender artillery destroys an attacker {piece}");
    }

    private static int ApplyKills(MapEventSide victimSide, MapEventSide strikerSide, int kills, PhaseState state)
    {
        int applied = 0;
        Globals.ArtilleryVictim = victimSide;
        try
        {
            for (int i = 0; i < kills; i++)
            {
                List<UniqueTroopDescriptor>? list = Globals.SimulationTroopList(victimSide);
                if (list is null || list.Count == 0) return applied;
                UniqueTroopDescriptor descriptor = victimSide.SelectRandomSimulationTroop();
                CharacterObject? victim = victimSide.GetAllocatedTroop(descriptor);
                if (victim is null) return applied;
                // Pass a real striking troop's party exactly like vanilla strikes do; some mods'
                // healing-model patches assume it is never a bare/leaderless side reference.
                List<UniqueTroopDescriptor>? strikers = Globals.SimulationTroopList(strikerSide);
                PartyBase? strikerParty = strikers is { Count: > 0 }
                    ? strikerSide.GetAllocatedTroopParty(strikers[MBRandom.RandomInt(strikers.Count)])
                    : strikerSide.LeaderParty;
                int damage = victim.MaxHitPoints() * (victim.IsHero ? 1 : 2);
                bool down = Globals.ApplySimulationDamage(victimSide, damage, DamageTypes.Blunt, strikerParty);
                if (!down) continue;
                applied++;
                BattlePhases.OnArtilleryDown(state, victimSide, victim, descriptor);
            }
            return applied;
        }
        finally
        {
            Globals.ArtilleryVictim = null;
        }
    }
}