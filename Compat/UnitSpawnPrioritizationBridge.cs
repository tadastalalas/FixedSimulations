using System;
using FixedSimulations.Diagnostics;
using HarmonyLib;
using TaleWorlds.Core;
using TaleWorlds.ModuleManager;

namespace FixedSimulations.Compat;

// FS-FEATURE: AI sides use the spawn order of the mod Unit Spawn Prioritization For AI | gate: that mod loaded and its option on
// Reads its settings class (it answers with MCM and without). Both members are read live: players change them in the middle of a game.
internal static class UnitSpawnPrioritizationBridge
{
    private const string ModuleId = "UnitSpawnPrioritizationForAI";
    private const string SettingsType = "UnitSpawnPrioritizationForAI.Core.ModSettings";
    private static bool _resolved;
    private static Func<bool>? _enabled;
    private static Func<UnitSpawnPrioritizations>? _mode;

    // Null when the mod is missing or its option is off: AI sides then follow the game's own option.
    internal static UnitSpawnPrioritizations? AiMode
    {
        get
        {
            Resolve();
            return _enabled is not null && _mode is not null && _enabled() ? _mode() : null;
        }
    }

    private static void Resolve()
    {
        if (_resolved) return;
        _resolved = true;
        // The mod is optional and not referenced at build time.
#pragma warning disable BHA0003
        Type? settings = AccessTools.TypeByName(SettingsType);
#pragma warning restore BHA0003
        if (settings is null)
        {
            if (ModuleHelper.IsModuleActive(ModuleId))
                FsLog.Warn("Unit Spawn Prioritization For AI: " + SettingsType + " was not found, AI sides use the game's own option.");
            return;
        }
        try // mod-interop boundary: a changed member must not break the simulation
        {
            _enabled = AccessTools.MethodDelegate<Func<bool>>(AccessTools.PropertyGetter(settings, "EnableAISpawnPrioritization"));
            _mode = AccessTools.MethodDelegate<Func<UnitSpawnPrioritizations>>(AccessTools.PropertyGetter(settings, "AIMode"));
        }
        catch (Exception e)
        {
            _enabled = null;
            _mode = null;
            FsLog.Warn($"Unit Spawn Prioritization For AI: its settings were not found, AI sides use the game's own option. {e.GetType().Name}: {e.Message}");
        }
    }
}
