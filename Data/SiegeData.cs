using FixedSimulations.Core;

namespace FixedSimulations.Data;

// Walls and engines of one simulated siege assault.
internal sealed class SiegeData
{
    internal int WallLevel = 1;
    internal int CounterBatteryHits;
    internal bool AttackerHadArtillery;

    private float LevelAttackerBase => WallLevel switch { <= 1 => Balance.AttackerWallLevel1, 2 => Balance.AttackerWallLevel2, _ => Balance.AttackerWallLevel3 };
    private float LevelDefenderBase => WallLevel switch { <= 1 => Balance.DefenderWallLevel1, 2 => Balance.DefenderWallLevel2, _ => Balance.DefenderWallLevel3 };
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

    internal float AttackerWallFactor
    {
        get
        {
            if (Breached) return Balance.BreachedAttackerWall;
            float factor = LevelAttackerBase;
            if (TowersTotal == 0 || TowersAlive == 0) return factor * Balance.NoTowerAttackerFactor;
            for (int i = TowersAlive; i < TowersTotal; i++) factor *= Balance.LostTowerAttackerFactor;
            return factor;
        }
    }

    internal float DefenderWallFactor => Breached ? Balance.BreachedDefenderWall
        : LevelDefenderBase + (TowersTotal > 0 && TowersAlive == 0 ? Balance.NoTowerDefenderBonus : 0f);

    // The wall advantage persists through the long melee grind, reduced but level-dependent.
    internal float AttackerMeleeFactor => Breached ? 1f : WallLevel switch { <= 1 => Balance.AttackerMeleeLevel1, 2 => Balance.AttackerMeleeLevel2, _ => Balance.AttackerMeleeLevel3 };
    internal float DefenderMeleeFactor => Breached ? Balance.BreachedDefenderMelee : WallLevel switch { <= 1 => Balance.DefenderMeleeLevel1, 2 => Balance.DefenderMeleeLevel2, _ => Balance.DefenderMeleeLevel3 };
}
