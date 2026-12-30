using System;
using System.Collections.Generic;
using System.Reflection;
using FixedSimulations.Core;
using FixedSimulations.Data;
using HarmonyLib;
using TaleWorlds.MountAndBlade;

namespace FixedSimulations.Compat;

// Describes what decides the damage of a hit in real battles: the game's damage code, damage model, patches on the damage methods, active mission
// models. The learned values are only valid for the setup they were learned with. Other mods are left out on purpose: a new banner
// or sound mod must not throw the learned values away.
internal static class CombatSetup
{
    // Raise it when the meaning or the start of a learned value changes: everybody starts from the beginning then.
    private const string Format = "2"; // 2: hits without the bonuses of captains and banners (1.5.8.0)

    // The game version that last changed the damage of a hit. A new game version alone must not throw the learned values away: raise it only
    // when the damage, armor, shield or hit point code differs. 1.5.8: compared with 1.5.7, no difference.
    private const string DamageCodeSince = "1.5.7";

    private static readonly string[] DamageMethods = ["GetAttackCollisionResults", "ComputeBlowDamage", "ComputeBlowMagnitude"];

    // Call it only when a mission is running: some mods patch at the start of each mission.
    internal static string Describe(DamageModel model)
    {
        string build = model switch
        {
            DamageModel.Rcm => RcmBridge.Build,
            DamageModel.Rbm => RbmBridge.Build,
            _ => "",
        };
        return $"{Format}|{DamageCodeSince}|{model} {build}|{PatchOwners()}|{Models()}";
    }

    private static string PatchOwners()
    {
        SortedSet<string> owners = new(StringComparer.Ordinal);
        for (int i = 0; i < DamageMethods.Length; i++) AddOwners(owners, AccessTools.Method(typeof(MissionCombatMechanicsHelper), DamageMethods[i]));
        AddOwners(owners, AccessTools.Method(typeof(Agent), nameof(Agent.GetBaseArmorEffectivenessForBodyPart)));
        return string.Join(" ", owners);
    }

    private static void AddOwners(SortedSet<string> owners, MethodBase? method)
    {
        HarmonyLib.Patches? patches = method is null ? null : Harmony.GetPatchInfo(method);
        if (patches is null) return;
        foreach (string owner in patches.Owners)
            if (owner != ModInfo.HarmonyId) owners.Add(owner);
    }

    private static string Models()
    {
        if (MissionGameModels.Current is not { } models) return "";
        return $"{Name(models.StrikeMagnitudeModel)} {Name(models.AgentApplyDamageModel)} {Name(models.AgentStatCalculateModel)}";
    }

    private static string Name(object? model) => model?.GetType().FullName ?? "-";
}
