using FixedSimulations.Compat;
using FixedSimulations.Core;
using FixedSimulations.Diagnostics;
using FixedSimulations.Missions;
using FixedSimulations.Models;
using FixedSimulations.Simulation;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace FixedSimulations
{
    public class SubModule : MBSubModuleBase
    {
        private Harmony? _harmony;

        protected override void OnSubModuleLoad()
        {
            base.OnSubModuleLoad();
            McmBridge.Load();
            _harmony = new Harmony(ModInfo.HarmonyId);
            _harmony.PatchAll(typeof(SubModule).Assembly);
        }

        protected override void OnBeforeInitialModuleScreenSetAsRoot()
        {
            base.OnBeforeInitialModuleScreenSetAsRoot();
            ModCompat.SwitchOffSimulationMods("after load"); // every module's OnSubModuleLoad has run
            if (_harmony is not null) WarSailsBridge.TryApply(_harmony);
        }

        protected override void OnGameStart(Game game, IGameStarter gameStarterObject)
        {
            base.OnGameStart(game, gameStarterObject);
            ModSettings.Reload();
            BattleLearning.Load();
            if (gameStarterObject is CampaignGameStarter campaignStarter) campaignStarter.AddModel(new FsCombatSimulationModel());
        }

        public override void OnGameInitializationFinished(Game game)
        {
            base.OnGameInitializationFinished(game);
            if (game.GameType is not Campaign) return;
            ModCompat.SwitchOffSimulationMods("game start"); // RBM patches again at every game start
            ModCompat.ShowSwitchedOff();
            ModCompat.WarnAboutOtherSimulationMods();
            ModCompat.WarnIfConflicting();
        }

        public override void OnMissionBehaviorInitialize(Mission mission)
        {
            base.OnMissionBehaviorInitialize(mission);
            if (Campaign.Current is null || MapEvent.PlayerMapEvent is not { } mapEvent || mission.CombatType != Mission.MissionCombatType.Combat) return;
            if (FsLog.Enabled) mission.AddMissionBehavior(new RealBattleLog());
            if (ModSettings.LearnFromBattles && !mapEvent.IsNavalMapEvent) mission.AddMissionBehavior(new BattleRecorder(mapEvent));
        }

        protected override void OnSubModuleUnloaded()
        {
            base.OnSubModuleUnloaded();
            _harmony?.UnpatchAll(ModInfo.HarmonyId);
        }

        public override void OnGameEnd(Game game)
        {
            base.OnGameEnd(game);
            RcmSimulationModel.Clear();
            RbmSimulationModel.Clear();
            VanillaSimulationModel.Clear();
            TournamentArmor.Clear();
            TroopClassifier.Clear();
            WarBanners.Clear();
            PerkDamage.Clear();
            Globals.Phases.Clear();
            Globals.Health.Clear();
            Globals.Leaders.Clear();
            // TODO-FS: Globals.Reserves and Globals.Morale are not cleared here; battles still running at game end keep the old campaign in memory.
        }
    }
}
