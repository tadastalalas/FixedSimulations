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
            _harmony = new Harmony(Globals.HarmonyId);
            _harmony.PatchAll(typeof(SubModule).Assembly);
        }
        
        protected override void OnBeforeInitialModuleScreenSetAsRoot()
        {
            base.OnBeforeInitialModuleScreenSetAsRoot();
            ModCompat.DisableAutoResolveRebalanced("after load"); // every module's OnSubModuleLoad has run
        }
        
        public override void OnGameInitializationFinished(Game game)
        {
            base.OnGameInitializationFinished(game);
            if (game.GameType is not Campaign) return;
            ModCompat.DisableAutoResolveRebalanced("game start"); // catches patches added while the game started
            ModCompat.ShowArrResult();
            ModCompat.WarnIfConflicting();
        }
        
        public override void OnMissionBehaviorInitialize(Mission mission)
        {
            base.OnMissionBehaviorInitialize(mission);
            if (DebugLog.Enabled && Campaign.Current is not null && MapEvent.PlayerMapEvent is not null
                && mission.CombatType == Mission.MissionCombatType.Combat)
                mission.AddMissionBehavior(new RealBattleLog());
        }

        protected override void OnSubModuleUnloaded()
        {
            base.OnSubModuleUnloaded();
            _harmony?.UnpatchAll(Globals.HarmonyId);
        }
        
        public override void OnGameEnd(Game game)
        {
            base.OnGameEnd(game);
            RcmSimulationModel.Clear();
            RbmSimulationModel.Clear();
            VanillaSimulationModel.Clear();
            TournamentArmor.Clear();
            TroopClassifier.Clear();
            Globals.Phases.Clear();
            Globals.Health.Clear();
            // TODO-FS: Globals.Reserves and Globals.Morale are not cleared here; battles still running at game end keep the old campaign in memory.
        }
    }
}