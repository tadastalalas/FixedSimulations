using System.Diagnostics;
using System.Text;
using FixedSimulations.Diagnostics;
using HarmonyLib;
using TaleWorlds.MountAndBlade;

namespace FixedSimulations.Patches;

// FS-FEATURE: REAL log names the code that initialises mission spawning and the DefenderAdvantageFactor it passes | gate: setting:LoggingEnabled | Postfix: read-only, after the initial split is computed
[HarmonyPatch(typeof(DefaultBattleMissionAgentSpawnLogic), nameof(DefaultBattleMissionAgentSpawnLogic.InitWithSinglePhase))]
internal static class DefaultBattleMissionAgentSpawnLogicPatch
{
    private const int CallerFrames = 6; // enough to pass Harmony wrappers and reach the behavior that called

    private static void Postfix(DefaultBattleMissionAgentSpawnLogic __instance, int defenderTotalSpawn, int attackerTotalSpawn, int defenderInitialSpawn, int attackerInitialSpawn)
    {
        if (__instance is null || !FsLog.Enabled) return;
        MissionSpawnSettings settings = __instance.SpawnSettings;
        FsLog.Debug($"REAL spawn init def(total={defenderTotalSpawn} asked={defenderInitialSpawn}) atk(total={attackerTotalSpawn} asked={attackerInitialSpawn})"
                      + $" defAdv={settings.DefenderAdvantageFactor:0.0000} maxSide={settings.MaximumBattleSideRatio:0.00} callers[{Callers()}]");
    }

    // Frames above Callers and this postfix; Harmony's dynamic wrapper has no declaring type and is skipped.
    private static string Callers()
    {
        StringBuilder sb = new();
        StackFrame[] frames = new StackTrace(2, false).GetFrames() ?? [];
        for (int i = 0, n = 0; i < frames.Length && n < CallerFrames; i++)
        {
            System.Reflection.MethodBase? method = frames[i].GetMethod();
            if (method?.DeclaringType is not { } type) continue;
            if (sb.Length > 0) sb.Append(' ');
            sb.Append(type.FullName).Append('.').Append(method.Name);
            n++;
        }
        return sb.ToString();
    }
}
