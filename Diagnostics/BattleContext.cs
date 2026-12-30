using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using FixedSimulations.Core;
using FixedSimulations.Patches;
using FixedSimulations.Simulation;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.GameComponents;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.Core;
using TaleWorlds.ModuleManager;
using TaleWorlds.MountAndBlade;

namespace FixedSimulations.Diagnostics;

// Calibration context shared by SIM and REAL log lines: pairing key, per-battle config, mod stack.
internal static class BattleContext
{
    private static readonly string ModVersion = typeof(BattleContext).Assembly.GetName().Version?.ToString() ?? "?";

    private static int _nextBattleId;

    internal static int NextBattleId() => ++_nextBattleId;

    internal static bool ShouldLog(MapEvent? mapEvent) =>
        FsLog.Enabled && (!ModSettings.LogPlayerBattlesOnly || (mapEvent?.IsPlayerMapEvent ?? false));

    // Written once per game run, before the first debug line. Mission patch owners are logged at each REAL census: RBM AI patches its
    // mission classes per mission.
    internal static string SessionHeader() =>
        "===== Session =====" + Environment.NewLine + SettingsLine() + Environment.NewLine + ModulesLine() + Environment.NewLine + PatchOwnersLine();

    // types = Field, Siege, sally-Out, Raid, Hideout, Naval cap toggles (1/0).
    internal static string SettingsLine() =>
        $"settings: cap={ModSettings.Enabled} types={B(ModSettings.CapField)}{B(ModSettings.CapSiege)}{B(ModSettings.CapSallyOut)}{B(ModSettings.CapRaid)}{B(ModSettings.CapHideout)}{B(ModSettings.CapNaval)}"
        + $" refill={ModSettings.RefillThresholdPercent}% manualCap={ModSettings.ManualTotalCap} split={ModSettings.SplitMode} spawnPrio={ModSettings.UseSpawnPrioritization} morale={ModSettings.ReplicateMorale}"
        + $" phases={ModSettings.PhasesEnabled} doctrine={ModSettings.Doctrine} approach={ModSettings.ApproachRounds} charge={ModSettings.ChargeBonus:0.00}"
        + $" rcm={ModSettings.RcmSimulationDamage} rbmDmg={ModSettings.RbmSimulationDamage} calib={ModSettings.DamageCalibration:0.00} horseShare={ModSettings.HorseHitShare}% leaderBonus={ModSettings.SimLeaderBonuses} captains={ModSettings.CaptainBonuses} {BattleLearning.Line()} | mods: RBM={Globals.IsRbmLoaded}";

    private static char B(bool on) => on ? '1' : '0';

    // Identical for SIM and REAL runs of one map event when the save was made after the encounter started.
    internal static string Key(MapEvent mapEvent) =>
        $"{mapEvent.BattleStartTime.ToHours:0.000}:{mapEvent.AttackerSide.LeaderParty?.Id ?? "-"}:{mapEvent.DefenderSide.LeaderParty?.Id ?? "-"}";

    internal static string Line(MapEvent mapEvent)
    {
        int waves = BannerlordConfig.GetReinforcementWaveCount();
        float diff = Campaign.Current?.Models.DifficultyModel?.GetPlayerTroopsReceivedDamageMultiplier() ?? 1f;
        return $"key={Key(mapEvent)} fs={ModVersion} type={mapEvent.EventType} terrain={mapEvent.EventTerrainType} playerSim={mapEvent.IsPlayerSimulation} playerSide={mapEvent.PlayerSide}"
               + $" str={mapEvent.StrengthOfSide[1]:0}/{mapEvent.StrengthOfSide[0]:0} tactics={Tactics(mapEvent.AttackerSide)}/{Tactics(mapEvent.DefenderSide)}"
               + $" dmg={SimulationHitRcmPatches.DamageModelName} rbmLoaded={Globals.IsRbmLoaded}"
               + $" sizes={BannerlordConfig.GetRealBattleSize()}/{BannerlordConfig.GetRealBattleSizeForSiege()}/{BannerlordConfig.GetRealBattleSizeForSallyOut()}/{BannerlordConfig.GetRealBattleSizeForNaval()}"
               + $" waves={(waves > 0 ? waves.ToString() : "unlim")} diff={diff:0.00} spawnPrio={Game.Current?.UnitSpawnPrioritization} | {SettingsLine()}";
    }

    // Session header: full load order with versions.
    internal static string ModulesLine()
    {
        StringBuilder sb = new("modules:");
        List<ModuleInfo> modules = ModuleHelper.GetActiveModules();
        for (int i = 0; i < modules.Count; i++) sb.Append(' ').Append(modules[i].Id).Append('=').Append(modules[i].Version);
        return sb.ToString();
    }

    // Session header: every Harmony owner on the simulation hot spots (any mod touching them).
    internal static string PatchOwnersLine()
    {
        StringBuilder sb = new("sim patch owners:");
        AppendOwners(sb, "SimulateHit", AccessTools.Method(typeof(DefaultCombatSimulationModel), nameof(DefaultCombatSimulationModel.SimulateHit),
            [typeof(CharacterObject), typeof(CharacterObject), typeof(PartyBase), typeof(PartyBase), typeof(float), typeof(MapEvent), typeof(BattleEnvironment), typeof(float), typeof(float)]));
        AppendOwners(sb, "SimulateSingleTroopHit", AccessTools.Method(typeof(MapEvent), "SimulateSingleTroopHit"));
        AppendOwners(sb, "ApplySimulationDamageToSelectedTroop", AccessTools.Method(typeof(MapEventSide), "ApplySimulationDamageToSelectedTroop"));
        AppendOwners(sb, "MakeReadyForSimulation", AccessTools.Method(typeof(MapEventSide), nameof(MapEventSide.MakeReadyForSimulation)));
        AppendOwners(sb, "GetSideMorale", AccessTools.Method(typeof(MapEventSide), nameof(MapEventSide.GetSideMorale)));
        AppendOwners(sb, "AllocateTroops", AccessTools.Method(typeof(MapEventSide), nameof(MapEventSide.AllocateTroops)));
        AppendOwners(sb, "EndSimulation", AccessTools.Method(typeof(MapEventSide), nameof(MapEventSide.EndSimulation)));
        AppendOwners(sb, "GetSimulationTicksForBattleRound", AccessTools.Method(typeof(DefaultCombatSimulationModel), nameof(DefaultCombatSimulationModel.GetSimulationTicksForBattleRound)));
        AppendOwners(sb, "SimulateBattleRound", AccessTools.Method(typeof(MapEvent), nameof(MapEvent.SimulateBattleRound)));
        return sb.ToString();
    }

    // REAL census line (RBM AI patches these classes per mission, after mission start): Harmony patches on the mission systems that shape REAL battles (spawn settings, deployment, player role, command, team AI, banners, panic/morale, battle end).
    internal static string MissionPatchOwnersLine()
    {
        HashSet<Type> types =
        [
            typeof(DefaultBattleMissionAgentSpawnLogic), typeof(MissionBattleSideSpawnContext), typeof(BannerBearerLogic),
            typeof(MissionAgentPanicHandler), typeof(CommonAIComponent), typeof(BattleEndLogic),
            typeof(TaleWorlds.MountAndBlade.Source.Missions.Handlers.Logic.AgentMoraleInteractionLogic),
            typeof(SandBox.Missions.MissionLogics.SandBoxMissionSpawnHandler),
            typeof(SandBox.Missions.MissionLogics.SandBoxBattleMissionSpawnHandler),
            typeof(SandBox.Missions.MissionLogics.SandBoxSiegeMissionSpawnHandler),
            typeof(SandBox.GameComponents.SandboxBattleMoraleModel),
            typeof(SandBox.GameComponents.SandboxAgentStatCalculateModel),
            typeof(MissionSpawnSettings), typeof(AssignPlayerRoleInTeamMissionController),
            typeof(TaleWorlds.MountAndBlade.Missions.Handlers.BattleDeploymentHandler), typeof(SandBox.SandBoxMissions),
            typeof(Team), typeof(OrderController), typeof(Formation), typeof(TeamAIComponent), typeof(TeamAIGeneral)
        ];
        StringBuilder sb = new("mission patch owners:");
        foreach (MethodBase method in Harmony.GetAllPatchedMethods())
            if (method.DeclaringType is { } type && types.Contains(type))
                AppendOwners(sb, $"{type.Name}.{method.Name}", method);
        return sb.ToString();
    }

    // kind:owner@priority per patch; Harmony runs higher priority first (First = 800, Normal = 400, Last = 0).
    private static void AppendOwners(StringBuilder sb, string label, MethodBase? method)
    {
        HarmonyLib.Patches? info = method is null ? null : Harmony.GetPatchInfo(method);
        sb.Append(' ').Append(label).Append('[');
        int start = sb.Length;
        if (info is not null)
        {
            AppendPatches(sb, start, "pre", info.Prefixes);
            AppendPatches(sb, start, "post", info.Postfixes);
            AppendPatches(sb, start, "trans", info.Transpilers);
            AppendPatches(sb, start, "fin", info.Finalizers);
        }
        sb.Append(']');
    }

    private static void AppendPatches(StringBuilder sb, int start, string kind, IReadOnlyList<HarmonyLib.Patch> patches)
    {
        for (int i = 0; i < patches.Count; i++)
        {
            if (sb.Length > start) sb.Append(' ');
            sb.Append(kind).Append(':').Append(patches[i].owner).Append('@').Append(patches[i].priority);
        }
    }

    private static int Tactics(MapEventSide side) => side.LeaderParty?.LeaderHero?.GetSkillValue(DefaultSkills.Tactics) ?? 0;
}
