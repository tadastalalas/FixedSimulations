using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using FixedSimulations.Core;
using FixedSimulations.Diagnostics;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.GameComponents;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.ModuleManager;

namespace FixedSimulations.Compat;

// FS-FEATURE: RCM + RBM Combat conflict warning | gate: always
// FS-FEATURE: Auto Resolve Rebalanced and RBM's own Auto Resolve switched off (FS runs the whole simulation) | gate: always
// FS-FEATURE: warning about any other mod that calculates simulated hits itself | gate: always
internal static class ModCompat
{
    // Policy (Docs/SIM_MODEL.md): a mod that replaces the simulation is switched off, a mod that adds a bonus stays.
    // RBM: only its Auto Resolve DLL (simulated damage, morale, its battle panel); Combat, AI and the rest of RBM stay.
    private static readonly SimulationMod RbmAutoResolve = new("RBM Auto Resolve", "RBMAutoResolve", "com.rbmautoresolve");
    private static readonly SimulationMod[] SimulationMods = [new("Auto Resolve Rebalanced", "AutoResolveRebalanced", "CIMO.AutoResolveRebalanced"), RbmAutoResolve];

    // The methods that calculate a simulated hit and the number of hits. Not SimulateBattleRound: mods stop whole rounds there for other reasons (surrender).
    private static readonly MethodBase?[] HitMethods =
    [
        AccessTools.Method(typeof(DefaultCombatSimulationModel), nameof(DefaultCombatSimulationModel.SimulateHit),
            [typeof(CharacterObject), typeof(CharacterObject), typeof(PartyBase), typeof(PartyBase), typeof(float), typeof(MapEvent), typeof(BattleEnvironment), typeof(float), typeof(float)]),
        AccessTools.Method(typeof(DefaultCombatSimulationModel), nameof(DefaultCombatSimulationModel.GetSimulationTicksForBattleRound)),
        AccessTools.Method(typeof(MapEvent), "SimulateSingleTroopHit"),
    ];

    private static readonly Harmony Unpatcher = new(ModInfo.HarmonyId);
    private static readonly HashSet<string> OthersShown = [];
    private static bool _warned;

    // RCM and RBM Combat both replace the armor/damage pipeline; only one can own it.
    internal static void WarnIfConflicting()
    {
        if (_warned || !RcmBridge.IsActive || !RbmBridge.IsCombatActive) return;
        _warned = true;
        Show(Texts.CombatModConflict, Colors.Red);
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
            if (mod.PatchesLeft > 0) Show(Texts.SimulationModNotSwitchedOff(mod.Name), Colors.Red);
            else if (mod == RbmAutoResolve) Show(Texts.RbmAutoResolveSwitchedOff(), Colors.White); // on by default in RBM and handled: only a note
            else Show(Texts.SimulationModSwitchedOff(mod.Name), Colors.Red);
        }
    }

    // A mod of unknown name counts as an auto resolve mod when a prefix of it can skip the game's own hit calculation. Mods that add a
    // bonus change the result afterwards and are not named. Shown once per game run and mod; its patches stay.
    internal static void WarnAboutOtherSimulationMods()
    {
        for (int i = 0; i < HitMethods.Length; i++)
        {
            HarmonyLib.Patches? info = HitMethods[i] is { } method ? Harmony.GetPatchInfo(method) : null;
            if (info is null) continue;
            for (int j = 0; j < info.Prefixes.Count; j++)
            {
                MethodInfo? patch = info.Prefixes[j].PatchMethod;
                Assembly? assembly = patch?.DeclaringType?.Assembly;
                if (patch?.ReturnType != typeof(bool) || assembly is null || assembly == typeof(ModCompat).Assembly || IsKnown(info.Prefixes[j])) continue;
                string name = ModuleNameOf(assembly);
                if (!OthersShown.Add(name)) continue;
                FsLog.Warn($"{name}: {patch.DeclaringType!.FullName}.{patch.Name} can replace {HitMethods[i]!.Name}");
                Show(Texts.OtherSimulationMod(name), Colors.Red);
            }
        }
    }

    private static bool IsKnown(HarmonyLib.Patch patch)
    {
        for (int i = 0; i < SimulationMods.Length; i++)
            if (IsFrom(SimulationMods[i], patch)) return true;
        return false;
    }

    // Name in the launcher of the mod whose folder holds the DLL.
    private static string ModuleNameOf(Assembly assembly)
    {
        string fallback = assembly.GetName().Name;
        if (assembly.IsDynamic || string.IsNullOrEmpty(assembly.Location)) return fallback;
        string file = Path.GetFullPath(assembly.Location);
        List<ModuleInfo> modules = ModuleHelper.GetActiveModules();
        for (int i = 0; i < modules.Count; i++)
        {
            string folder = Path.GetFullPath(modules[i].FolderPath).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (file.StartsWith(folder, StringComparison.OrdinalIgnoreCase)) return modules[i].Name;
        }
        return fallback;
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

    private static void Show(TextObject text, Color color) => InformationManager.DisplayMessage(new InformationMessage(text.ToString(), color));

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
            if (IsFrom(mod, patch)) found.Add((original, patch.PatchMethod!));
        }
    }

    private static bool IsFrom(SimulationMod mod, HarmonyLib.Patch patch) =>
        patch.owner == mod.HarmonyId || patch.PatchMethod?.DeclaringType?.Assembly.GetName().Name == mod.Assembly;
}
