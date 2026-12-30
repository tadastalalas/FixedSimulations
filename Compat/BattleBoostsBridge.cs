using System;

namespace FixedSimulations.Compat;

// FS-FEATURE: Captains as with the mod Battle Boosts | gate: that mod loaded and its options on
internal static class BattleBoostsBridge
{
    private const string ModuleId = "BattleBoosts";
    private const string SettingsType = "BattleBoosts.Core.ModSettings";
    private const string ImmersiveBattlefieldsType = "Immersive_Battlefields.IB_Core";
    private static bool _resolved;
    private static bool _immersiveBattlefields;
    private static Func<bool> _enabled = null!;
    private static Func<bool> _adoptCaptains = null!;
    private static Func<bool> _assignCaptains = null!;

    // The general is the leading hero (kingdom leader, army leader, then rank), not the one whose party started the battle.
    internal static bool PicksLeadingHero
    {
        get
        {
            Resolve();
            return _enabled();
        }
    }

    // A formation without a captain gets the first hero who stands in it, also after its captain fell. Immersive Battlefields picks the same way.
    internal static bool ReplacesCaptains
    {
        get
        {
            Resolve();
            return _enabled() && (_assignCaptains() || (_immersiveBattlefields && _adoptCaptains()));
        }
    }

    private static void Resolve()
    {
        if (_resolved) return;
        _resolved = true;
        Type? settings = OptionalMod.FindType(ModuleId, SettingsType);
        _enabled = OptionalMod.Switch(settings, "EnableThisModification");
        _adoptCaptains = OptionalMod.Switch(settings, "AdoptIBFormationCaptains");
        _assignCaptains = OptionalMod.Switch(settings, "AssignFallbackFormationCaptains");
        _immersiveBattlefields = settings is not null && OptionalMod.FindType(null, ImmersiveBattlefieldsType) is not null;
    }
}
