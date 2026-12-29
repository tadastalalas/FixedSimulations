namespace FixedSimulations.Data;

internal readonly struct TroopProfile(TroopClass cls, int ammo, bool hasShield)
{
    internal readonly TroopClass Class = cls;
    internal readonly int Ammo = ammo;
    internal readonly bool HasShield = hasShield;
}
