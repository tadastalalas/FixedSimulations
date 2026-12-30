using TaleWorlds.CampaignSystem;

namespace FixedSimulations.Data;

// Captain and banner of one formation in a simulated battle.
internal sealed class FormationLead
{
    internal int Men;
    internal CharacterObject? Captain;
    internal bool IsCaptainFighting; // false while he waits in the reserve
    internal CharacterObject? BannerOwner;
    internal BannerBonus? Banner;
    internal float BannerShare;      // share of the battle in which somebody carries it

    // Nobody is his own captain, as in real battles.
    internal CharacterObject? CaptainOf(CharacterObject troop) => IsCaptainFighting && Captain != troop ? Captain : null;
}
