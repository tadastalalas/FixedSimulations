namespace FixedSimulations.Data;

// What the banner of a formation changes in a simulated battle, as shares (0.1 = 10 % more). Speed, accuracy, charge and shield bonuses have no place there.
internal sealed class BannerBonus
{
    internal float MeleeDamage;
    internal float MeleeDamageAgainstMounted;
    internal float MissileDamage;
    internal float MeleeDamageTaken;
    internal float MissileDamageTaken;
    internal float MoraleShock;
    internal float MoraleGain;

    internal float Dealt(bool missile, bool struckMounted) =>
        missile ? MissileDamage : struckMounted ? MeleeDamage + MeleeDamageAgainstMounted : MeleeDamage;

    internal float Taken(bool missile) => missile ? MissileDamageTaken : MeleeDamageTaken;
}
