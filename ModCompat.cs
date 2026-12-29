using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using TaleWorlds.Core;
using TaleWorlds.Library;

namespace FixedSimulations;

// FS-FEATURE: RCM + RBM Combat conflict warning | gate: always
// FS-FEATURE: Auto Resolve Rebalanced switched off (FS runs the whole simulation) | gate: always
internal static class ModCompat
{
    private const string ArrAssembly = "AutoResolveRebalanced";
    private const string ArrHarmonyId = "CIMO.AutoResolveRebalanced";
    private static readonly Harmony Unpatcher = new(Globals.HarmonyId);

    private static bool _warned;
    private static bool _arrFound;
    private static bool _arrShown;
    private static int _arrLeft;

    // RCM and RBM Combat both replace the armor/damage pipeline; only one can own it.
    internal static void WarnIfConflicting()
    {
        if (_warned || !RcmBridge.IsActive || !RbmBridge.IsCombatActive) return;
        _warned = true;
        InformationManager.DisplayMessage(new InformationMessage(
            "[FixedSimulations] Realistic Combat Mod and RBM's Combat module are both enabled — they overwrite each other's armor/damage patches. Disable 'Combat' in RBM settings (RBM AI is fine). Simulations follow RCM until then.",
            Colors.Red));
    }

    // Removes every Harmony patch owned by ARR or whose code lives in ARR's assembly, on any method.
    internal static void DisableAutoResolveRebalanced(string when)
    {
        int removed = 0;
        try
        {
            List<(MethodBase Original, MethodInfo Patch)> found = FindArrPatches();
            for (int i = 0; i < found.Count; i++)
            {
                Unpatcher.Unpatch(found[i].Original, found[i].Patch);
                removed++;
            }
            _arrLeft = FindArrPatches().Count;
        }
        catch (Exception e) // interop boundary: another mod's patches
        {
            _arrLeft = Math.Max(_arrLeft, 1);
            TaleWorlds.Library.Debug.Print($"[FixedSimulations] Auto Resolve Rebalanced: unpatch failed: {e.GetType().Name}: {e.Message}");
        }
        if (removed == 0 && _arrLeft == 0) return;
        _arrFound = true;
        string line = $"Auto Resolve Rebalanced ({when}): removed {removed} patches, {_arrLeft} left";
        TaleWorlds.Library.Debug.Print($"[FixedSimulations] {line}");
        DebugLog.Always(line);
    }

    // Shown once per game run, at the first campaign start after ARR was found.
    internal static void ShowArrResult()
    {
        if (!_arrFound || _arrShown) return;
        _arrShown = true;
        InformationManager.DisplayMessage(new InformationMessage(_arrLeft == 0
                ? "[FixedSimulations] Auto Resolve Rebalanced switched off: FixedSimulations runs battle simulations itself."
                : $"[FixedSimulations] Could not switch off Auto Resolve Rebalanced ({_arrLeft} patches left). Simulated battles will be wrong: remove it from the load order.",
            Colors.Red));
    }

    private static List<(MethodBase Original, MethodInfo Patch)> FindArrPatches()
    {
        List<(MethodBase Original, MethodInfo Patch)> found = [];
        List<MethodBase> methods = [.. Harmony.GetAllPatchedMethods()];
        for (int i = 0; i < methods.Count; i++)
        {
            HarmonyLib.Patches? info = Harmony.GetPatchInfo(methods[i]);
            if (info is null) continue;
            AddArrPatches(found, methods[i], info.Prefixes);
            AddArrPatches(found, methods[i], info.Postfixes);
            AddArrPatches(found, methods[i], info.Transpilers);
            AddArrPatches(found, methods[i], info.Finalizers);
        }
        return found;
    }

    private static void AddArrPatches(List<(MethodBase Original, MethodInfo Patch)> found, MethodBase original, IReadOnlyList<HarmonyLib.Patch> patches)
    {
        for (int i = 0; i < patches.Count; i++)
        {
            HarmonyLib.Patch patch = patches[i];
            if (patch.owner == ArrHarmonyId || patch.PatchMethod?.DeclaringType?.Assembly.GetName().Name == ArrAssembly)
                found.Add((original, patch.PatchMethod!));
        }
    }
}