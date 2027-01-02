using System;
using System.Reflection;
using FixedSimulations.Diagnostics;
using HarmonyLib;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.ComponentInterfaces;

namespace FixedSimulations.Compat;

// FS-FEATURE: Perks of captains and heroes in simulated battles, with War Sails | gate: only while no mission runs | Prefix: skips code that needs a mission
// The damage model of War Sails reads Mission.Current.IsNavalBattle unchecked in both steps that Simulation\PerkDamage.cs asks for, and on the map there is no mission.
// Then the model below it answers. Its own perks are left out: most of them ask for the ships of the mission.
internal static class WarSailsBridge
{
    private const string ModuleId = "NavalDLC";
    private const string DamageModelType = "NavalDLC.GameComponents.NavalAgentApplyDamageModel";
    private static Func<MBGameModel<AgentApplyDamageModel>, AgentApplyDamageModel?>? _baseModel;

    // Called at the main menu: patching some game classes before it breaks animations (Docs\LessonsLearned\Harmony.md, first point). This class is not one of them.
    internal static void TryApply(Harmony harmony)
    {
        if (_baseModel is not null) return; // patched already
        if (OptionalMod.FindType(ModuleId, DamageModelType) is not { } model) return;
        Type[] parameters = [typeof(AttackInformation).MakeByRefType(), typeof(AttackCollisionData).MakeByRefType(), typeof(float)];
        MethodInfo? dealt = OptionalMod.FindMethod(model, nameof(AgentApplyDamageModel.ApplyDamageAmplifications), parameters);
        MethodInfo? taken = OptionalMod.FindMethod(model, nameof(AgentApplyDamageModel.ApplyDamageReductions), parameters);
        MethodInfo? baseModel = AccessTools.PropertyGetter(typeof(MBGameModel<AgentApplyDamageModel>), "BaseModel");
        if (dealt is null || taken is null || baseModel is null) return;
        try // interop boundary: a changed War Sails must not stop the game at launch
        {
            _baseModel = AccessTools.MethodDelegate<Func<MBGameModel<AgentApplyDamageModel>, AgentApplyDamageModel?>>(baseModel);
            harmony.Patch(dealt, prefix: new HarmonyMethod(typeof(WarSailsBridge), nameof(DealtPrefix)));
            harmony.Patch(taken, prefix: new HarmonyMethod(typeof(WarSailsBridge), nameof(TakenPrefix)));
        }
        catch (Exception e)
        {
            FsLog.Warn($"War Sails: its damage model could not be prepared for simulated battles. {e}");
        }
    }

    private static bool DealtPrefix(AgentApplyDamageModel __instance, in AttackInformation attackInformation, in AttackCollisionData collisionData, float baseDamage, ref float __result)
    {
        if (Mission.Current is not null || _baseModel is null) return true;
        __result = _baseModel(__instance)?.ApplyDamageAmplifications(in attackInformation, in collisionData, baseDamage) ?? baseDamage;
        return false;
    }

    private static bool TakenPrefix(AgentApplyDamageModel __instance, in AttackInformation attackInformation, in AttackCollisionData collisionData, float baseDamage, ref float __result)
    {
        if (Mission.Current is not null || _baseModel is null) return true;
        __result = _baseModel(__instance)?.ApplyDamageReductions(in attackInformation, in collisionData, baseDamage) ?? baseDamage;
        return false;
    }
}
