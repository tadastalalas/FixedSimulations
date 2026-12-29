using System;
using System.Collections.Generic;
using System.Reflection;
using FixedSimulations.Core;
using FixedSimulations.Diagnostics;
using HarmonyLib;
using TaleWorlds.Library;
using TaleWorlds.Localization;

namespace FixedSimulations.Compat;

// FS-FEATURE: RCM + RBM Combat conflict warning | gate: always
// FS-FEATURE: Auto Resolve Rebalanced and RBM's own Auto Resolve switched off (FS runs the whole simulation) | gate: always
internal static class ModCompat
{
    // Policy (docs/SIM_MODEL.md): a mod that replaces the simulation is switched off, a mod that adds a bonus stays.
    // RBM: only its Auto Resolve DLL (simulated damage, morale, its battle panel); Combat, AI and the rest of RBM stay.
    private static readonly SimulationMod[] SimulationMods =
    [
        new("Auto Resolve Rebalanced", "AutoResolveRebalanced", "CIMO.AutoResolveRebalanced"),
        new("RBM Auto Resolve", "RBMAutoResolve", "com.rbmautoresolve"),
    ];

    private static readonly Harmony Unpatcher = new(ModInfo.HarmonyId);
    private static bool _warned;

    // RCM and RBM Combat both replace the armor/damage pipeline; only one can own it.
    internal static void WarnIfConflicting()
    {
        if (_warned || !RcmBridge.IsActive || !RbmBridge.IsCombatActive) return;
        _warned = true;
        Show(Texts.CombatModConflict);
    }

    internal static void SwitchOffSimulationMods(string when)
    {
        for (int i = 0; i < SimulationMods.Length; i++) SwitchOff(SimulationMods[i], when);
    }

    // Shown once per game run and mod, at the first campaign start after the mod was found.
    internal static void ShowSwitchedOff()
    {
        for (int i = 0; i < SimulationMods.Length; i++)
        {
            SimulationMod mod = SimulationMods[i];
            if (!mod.Found || mod.Shown) continue;
            mod.Shown = true;
            Show(mod.PatchesLeft == 0 ? Texts.SimulationModSwitchedOff(mod.Name) : Texts.SimulationModNotSwitchedOff(mod.Name));
        }
    }

    // Removes every Harmony patch owned by the mod or whose code lives in its assembly, on any method.
    private static void SwitchOff(SimulationMod mod, string when)
    {
        int removed = 0;
        try
        {
            List<(MethodBase Original, MethodInfo Patch)> found = FindPatches(mod);
            for (int i = 0; i < found.Count; i++)
            {
                Unpatcher.Unpatch(found[i].Original, found[i].Patch);
                removed++;
            }
            mod.PatchesLeft = FindPatches(mod).Count;
        }
        catch (Exception e) // interop boundary: another mod's patches
        {
            mod.PatchesLeft = Math.Max(mod.PatchesLeft, 1);
            FsLog.Error($"{mod.Name}: unpatch failed", e);
        }
        if (removed == 0 && mod.PatchesLeft == 0) return;
        mod.Found = true;
        FsLog.Warn($"{mod.Name} ({when}): removed {removed} patches, {mod.PatchesLeft} left");
    }

    private static void Show(TextObject text) => InformationManager.DisplayMessage(new InformationMessage(text.ToString(), Colors.Red));

    private static List<(MethodBase Original, MethodInfo Patch)> FindPatches(SimulationMod mod)
    {
        List<(MethodBase Original, MethodInfo Patch)> found = [];
        List<MethodBase> methods = [.. Harmony.GetAllPatchedMethods()];
        for (int i = 0; i < methods.Count; i++)
        {
            HarmonyLib.Patches? info = Harmony.GetPatchInfo(methods[i]);
            if (info is null) continue;
            AddPatches(mod, found, methods[i], info.Prefixes);
            AddPatches(mod, found, methods[i], info.Postfixes);
            AddPatches(mod, found, methods[i], info.Transpilers);
            AddPatches(mod, found, methods[i], info.Finalizers);
        }
        return found;
    }

    private static void AddPatches(SimulationMod mod, List<(MethodBase Original, MethodInfo Patch)> found, MethodBase original, IReadOnlyList<HarmonyLib.Patch> patches)
    {
        for (int i = 0; i < patches.Count; i++)
        {
            HarmonyLib.Patch patch = patches[i];
            if (patch.owner == mod.HarmonyId || patch.PatchMethod?.DeclaringType?.Assembly.GetName().Name == mod.Assembly)
                found.Add((original, patch.PatchMethod!));
        }
    }
}
