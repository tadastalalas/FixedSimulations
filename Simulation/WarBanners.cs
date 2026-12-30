using System.Collections.Generic;
using FixedSimulations.Data;
using Helpers;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;

namespace FixedSimulations.Simulation;

// The bonuses of war banners, read from the game's banner effects.
internal static class WarBanners
{
    private static readonly Dictionary<BannerComponent, BannerBonus> Cache = new();

    internal static void Clear() => Cache.Clear();

    internal static BannerComponent? Of(CharacterObject? hero) => hero?.HeroObject?.BannerItem.Item?.BannerComponent;

    internal static BannerBonus? Bonus(BannerComponent? banner)
    {
        if (banner?.BannerEffect is null) return null;
        if (Cache.TryGetValue(banner, out BannerBonus? cached)) return cached;
        BannerBonus bonus = new()
        {
            MeleeDamage = Share(DefaultBannerEffects.IncreasedMeleeDamage, banner),
            MeleeDamageAgainstMounted = Share(DefaultBannerEffects.IncreasedMeleeDamageAgainstMountedTroops, banner),
            MissileDamage = Share(DefaultBannerEffects.IncreasedRangedDamage, banner),
            MeleeDamageTaken = Share(DefaultBannerEffects.DecreasedMeleeAttackDamage, banner),
            MissileDamageTaken = Share(DefaultBannerEffects.DecreasedRangedAttackDamage, banner),
            MoraleShock = Share(DefaultBannerEffects.DecreasedMoraleShock, banner),
            MoraleGain = Share(DefaultBannerEffects.IncreasedMoraleShockByMeleeTroops, banner),
        };
        Cache[banner] = bonus;
        return bonus;
    }

    // Banner Effects Actually Work, BannerFit.IsUseful: nobody raises a banner that does nothing for the men under it.
    internal static bool IsUseful(BannerComponent banner, FormationKind formation)
    {
        BannerEffect effect = banner.BannerEffect;
        bool mounted = formation >= FormationKind.Cavalry;
        bool ranged = formation is FormationKind.Archers or FormationKind.HorseArchers;
        if (effect == DefaultBannerEffects.IncreasedRangedDamage || effect == DefaultBannerEffects.DecreasedRangedAccuracyPenalty) return ranged;
        if (effect == DefaultBannerEffects.IncreasedMeleeDamage || effect == DefaultBannerEffects.IncreasedMeleeDamageAgainstMountedTroops
            || effect == DefaultBannerEffects.IncreasedMoraleShockByMeleeTroops || effect == DefaultBannerEffects.DecreasedShieldDamage) return !ranged;
        if (effect == DefaultBannerEffects.IncreasedChargeDamage || effect == DefaultBannerEffects.IncreasedMountMovementSpeed) return mounted;
        if (effect == DefaultBannerEffects.IncreasedTroopMovementSpeed || effect == DefaultBannerEffects.DecreasedChargeDamage) return !mounted;
        return true;
    }

    private static float Share(BannerEffect effect, BannerComponent banner)
    {
        ExplainedNumber number = new(1f);
        BannerHelper.AddBannerBonusForBanner(effect, banner, ref number);
        return number.ResultNumber - 1f;
    }
}
