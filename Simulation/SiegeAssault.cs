using System.Collections.Generic;
using FixedSimulations.Core;
using FixedSimulations.Data;
using FixedSimulations.Diagnostics;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.CampaignSystem.Siege;
using TaleWorlds.Core;
using TaleWorlds.Library;

namespace FixedSimulations.Simulation;

// Reads the live SiegeEvent (engine counts, breach state) and converts artillery into
// per-round simulated casualties: engine-priority targeting during the march, anti-archer
// fire at the walls, scattered low-yield fire against reinforcement waves.
internal static class SiegeAssault
{
    internal static SiegeData CreateData(MapEvent mapEvent)
    {
        SiegeData data = new();
        data.LogLines = BattleContext.ShouldLog(mapEvent);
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

        float density = MBMath.ClampFloat(attackerSide.TroopCount / Balance.NormalDensityTroops, Balance.MinDensityFactor, Balance.MaxDensityFactor);

        int shots = TakeShots(siege.CatapultShots, 0, siege.Catapults[0] * Balance.CatapultRate);
        siege.CatapultFired[0] += shots;
        for (int i = 0; i < shots; i++)
        {
            if (march)
            {
                if (AttackerArtilleryAlive(siege) && MBRandom.RandomFloat < Balance.CounterBatteryShare)
                {
                    HitAttackerArtillery(siege);
                    continue;
                }
                // Tower race only inside the dock window, and only when no attacker battery ever
                // distracted the crews (REAL: 0/13 towers lost with a decoy present, ~1/4 without).
                if (state.RoundsInPhase <= Balance.TowerRaceRounds && !siege.AttackerHadArtillery
                    && (siege.TowersAlive > 0
                        ? MBRandom.RandomFloat < Balance.EngineTargetShare
                        : siege.RamAlive && MBRandom.RandomFloat < Balance.RamTargetShare))
                {
                    HitEngine(siege);
                    continue;
                }
            }
            int kills = ScaleKills(attackerWave && !march ? MBRandom.RandomInt(Balance.MaxKillsOnRunners + 1)
                : march ? 1 + MBRandom.RandomInt(Balance.MaxKillsOnMarch)
                : 1 + MBRandom.RandomInt(Balance.MaxKillsAtWall), density);
            siege.CatapultKills[0] += ApplyKills(attackerSide, defenderSide, kills, state);
        }
        // Defender ballistas: double rate, one sure target per bolt.
        shots = TakeShots(siege.BallistaShots, 0, siege.Ballistas[0] * Balance.BallistaRate);
        siege.BallistaFired[0] += shots;
        for (int i = 0; i < shots; i++)
            siege.BallistaKills[0] += ApplyKills(attackerSide, defenderSide, ScaleKills(1, density), state);

        if (!march && !wallFight) return;
        // Attacker artillery vs battlement cover: mostly chips stone, rarely a man (REAL 0.1-0.35 K/S).
        shots = TakeShots(siege.CatapultShots, 1, siege.Catapults[1] * Balance.CatapultRate);
        siege.CatapultFired[1] += shots;
        for (int i = 0; i < shots; i++)
            if (MBRandom.RandomFloat < Balance.AttackerCatKillChance)
                siege.CatapultKills[1] += ApplyKills(defenderSide, attackerSide, 1, state);
        shots = TakeShots(siege.BallistaShots, 1, siege.Ballistas[1] * Balance.BallistaRate);
        siege.BallistaFired[1] += shots;
        for (int i = 0; i < shots; i++)
            if (MBRandom.RandomFloat < Balance.AttackerBalKillChance)
                siege.BallistaKills[1] += ApplyKills(defenderSide, attackerSide, 1, state);
        shots = MathF.Min(siege.Trebuchets * Balance.TrebuchetRate, (int)siege.TrebuchetShots);
        siege.TrebuchetShots -= shots;
        siege.TrebuchetFired += shots;
        for (int i = 0; i < shots; i++)
            if (MBRandom.RandomFloat < Balance.AttackerTrebKillChance)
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
            FsLog.Debug($"SIM siege: artillery disabled for this battle, third-party model threw: {e.GetType().Name}: {e.Message}\n{e.StackTrace}");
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
                data.BallistaShots[index] += Balance.BallistaAmmo;
            }
            else if (type == DefaultSiegeEngineTypes.Trebuchet || type == DefaultSiegeEngineTypes.FireTrebuchet)
            {
                if (index != 1) continue;
                data.Trebuchets++;
                data.TrebuchetShots += Balance.TrebuchetAmmo;
            }
            else // Catapult, FireCatapult, Onager, FireOnager, Bricole
            {
                data.Catapults[index]++;
                data.CatapultShots[index] += Balance.CatapultAmmo;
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
            if (++siege.TowerHits < Balance.HitsToFellEngine) return;
            siege.TowerHits = 0;
            siege.TowersAlive--;
            siege.EnginesDestroyed++;
            if (siege.LogLines) FsLog.Debug($"SIM siege: defender artillery destroys a siege tower ({siege.TowersAlive}/{siege.TowersTotal} left)");
        }
        else if (siege.RamAlive && ++siege.RamHits >= Balance.RamHitsToFell)
        {
            siege.RamAlive = false;
            siege.EnginesDestroyed++;
            if (siege.LogLines) FsLog.Debug("SIM siege: defender artillery destroys the ram");
        }
    }

    private static bool AttackerArtilleryAlive(SiegeData siege) =>
        siege.Ballistas[1] + siege.Catapults[1] + siege.Trebuchets > 0;

    private static void HitAttackerArtillery(SiegeData siege)
    {
        if (++siege.CounterBatteryHits < Balance.CounterBatteryHitsToKill) return;
        siege.CounterBatteryHits = 0;
        siege.EnginesDestroyed++;
        string piece = siege.Ballistas[1] > 0 ? "ballista" : siege.Catapults[1] > 0 ? "catapult" : "trebuchet";
        if (siege.Ballistas[1] > 0) siege.Ballistas[1]--;
        else if (siege.Catapults[1] > 0) siege.Catapults[1]--;
        else siege.Trebuchets--;
        if (siege.LogLines) FsLog.Debug($"SIM siege: defender artillery destroys an attacker {piece}");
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
                int damage = victim.MaxHitPoints() * (victim.IsHero ? 1 : Balance.EngineKillHitPointFactor);
                // TODO-FS: Blunt never kills; decide with the siege check whether engines should.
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
