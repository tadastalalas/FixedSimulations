namespace FixedSimulations.Data;

// What one real battle showed, as sums: real ÷ predicted, blocked ÷ all missiles.
internal sealed class BattleTally
{
    internal double MeleeReal;
    internal double MeleePredicted;
    internal int MeleeHits;

    internal double MissileReal;
    internal double MissilePredicted;
    internal int MissileHits;

    internal int FootBlocked;
    internal int FootMissiles;
    internal int MountedBlocked;
    internal int MountedMissiles;

    internal double HealthReal;
    internal double HealthPredicted;
    internal int HealthHits;
}
