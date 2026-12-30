using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;

namespace FixedSimulations.Data;

// One participant of a simulated tournament. Gear and everything below it change with every match.
internal sealed class TournamentFighter(CharacterObject character, Equipment armor)
{
    internal readonly CharacterObject Character = character;
    internal readonly Equipment Armor = armor;
    internal float MaxHealth;
    internal float DamageFactor;  // troops: setting Troop Strength

    internal int Team;            // stays from round to round when there is room, as in the game
    internal Equipment Gear = armor;
    internal float Health;
    internal float Melee;         // skill with the weapons of this match, 1 = 300 points
    internal float Aim;
    internal float Form;          // luck of this match, 1 = none
    internal int Missiles;
    internal bool HasShield;

    internal bool IsMounted => !Gear.Horse.IsEmpty;
}
