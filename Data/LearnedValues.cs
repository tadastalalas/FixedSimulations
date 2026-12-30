using FixedSimulations.Core;

namespace FixedSimulations.Data;

// The numbers the simulation learns. A new instance holds the start values of Core\Balance.cs.
public class LearnedValues
{
    // One landed hit in a real battle ÷ the damage model's ideal hit.
    public LearnedValue MeleeHit { get; set; } = new(Balance.HitQuality, 0);

    public LearnedValue MissileHit { get; set; } = new(Balance.HitQuality, 0);

    // Share of the missiles that a shield stops.
    public LearnedValue FootMissileBlock { get; set; } = new(Balance.FootMissileBlock, 0);

    public LearnedValue MountedMissileBlock { get; set; } = new(Balance.MountedMissileBlock, 0);

    // Max HP in real battles ÷ the max HP this mod calculates.
    public LearnedValue TroopHealth { get; set; } = new(Balance.LearningStartHealth, 0);

    internal LearnedValues Copy() => new()
    {
        MeleeHit = Copy(MeleeHit),
        MissileHit = Copy(MissileHit),
        FootMissileBlock = Copy(FootMissileBlock),
        MountedMissileBlock = Copy(MountedMissileBlock),
        TroopHealth = Copy(TroopHealth),
    };

    private static LearnedValue Copy(LearnedValue value) => new(value.Value, value.Hits);
}
