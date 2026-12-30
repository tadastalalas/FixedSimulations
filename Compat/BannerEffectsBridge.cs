using System;

namespace FixedSimulations.Compat;

// FS-FEATURE: War banners as with the mod Banner Effects Actually Work | gate: that mod loaded and its option on
internal static class BannerEffectsBridge
{
    private const string ModuleId = "BannerEffectsActuallyWork";
    private const string SettingsType = "BannerEffectsActuallyWork.Core.ModSettings";
    private static Func<bool>? _lordsRaiseBanners;

    // A formation without a banner raises the one of the lord with the most men in it.
    internal static bool LordsRaiseBanners => (_lordsRaiseBanners ??= OptionalMod.Switch(OptionalMod.FindType(ModuleId, SettingsType), "AiFormationsCarryBanners"))();
}
