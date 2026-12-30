using System;
using System.Reflection;
using FixedSimulations.Diagnostics;
using HarmonyLib;

namespace FixedSimulations.Compat;

// FS-FEATURE: Simulated tournaments use the armor rule of the mod Balanced Tournament Armor | gate: that mod loaded and its option on
// Only its settings are read, live. Its TournamentModel.GetParticipantArmor must never be called without a mission: it reads
// Mission.Current.Mode unchecked and would crash on the campaign map.
internal static class BalancedTournamentArmorBridge
{
    private const string SettingsType = "BalancedTournamentArmor.BalancedTournamentArmorSettings";
    private static bool _resolved;
    private static PropertyInfo? _instance, _changeArmor, _tier, _ownCulture;

    // False when the mod is missing or off: everybody fights in his own armor.
    internal static bool TryRead(out int troopTier, out bool ownCulture)
    {
        troopTier = 0;
        ownCulture = false;
        if (!_resolved) Resolve();
        if (_instance is null || _changeArmor is null || _tier is null || _ownCulture is null) return false;
        try // mod-interop boundary
        {
            object? settings = _instance.GetValue(null);
            if (settings is null || !(bool)_changeArmor.GetValue(settings)) return false;
            troopTier = (int)_tier.GetValue(settings);
            ownCulture = (bool)_ownCulture.GetValue(settings);
            return true;
        }
        catch (Exception e)
        {
            _instance = null;
            FsLog.Error("Balanced Tournament Armor could not be read, simulated tournaments use the fighters' own armor.", e);
            return false;
        }
    }

    private static void Resolve()
    {
        _resolved = true;
        // The mod is optional and not referenced at build time.
#pragma warning disable BHA0003
        Type? settings = AccessTools.TypeByName(SettingsType);
#pragma warning restore BHA0003
        if (settings is null) return;
        _instance = AccessTools.Property(settings, "Instance");
        _changeArmor = AccessTools.Property(settings, "ShouldChangeArmor");
        _tier = AccessTools.Property(settings, "TroopTier");
        _ownCulture = AccessTools.Property(settings, "ShouldWearArmorOfOwnCulture");
        if (_instance is null || _changeArmor is null || _tier is null || _ownCulture is null)
            FsLog.Warn("Balanced Tournament Armor: its settings were not found, simulated tournaments use the fighters' own armor.");
    }
}
