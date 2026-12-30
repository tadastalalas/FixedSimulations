using System;
using System.IO;
using System.Reflection;
using FixedSimulations.Data;
using FixedSimulations.Diagnostics;
using TaleWorlds.ModuleManager;

namespace FixedSimulations.Core;

// The way to the settings in Mod Configuration Menu (MCM), which is optional.
// No type of this DLL may be built on an MCM type (base class, field, property, signature): the game reads all types of it at launch and stops
// when MCM is not installed. MCMSettings is therefore in FixedSimulations.MCM.dll (folder Mcm), which is loaded only when MCM is active.
internal abstract class McmBridge
{
    private const string McmModuleId = "Bannerlord.MBOptionScreen";
    private const string SettingsDllName = ModInfo.ModuleId + ".MCM.dll";
    private const string ReaderTypeName = "FixedSimulations.Mcm.McmSettingsReader";

    // null = MCM is not there, ModConfiguration.xml is used.
    internal static McmBridge? Current { get; private set; }

    // False when MCM knows no settings of this mod.
    internal abstract bool HasSettings();

    internal abstract bool Enabled();

    internal abstract int RefillThresholdPercent();

    internal abstract int ManualTotalCap();

    internal abstract TroopSplitRule SplitMode();

    internal abstract bool UseSpawnPrioritization();

    internal abstract bool ReplicateMorale();

    internal abstract bool CapField();

    internal abstract bool CapSiege();

    internal abstract bool CapSallyOut();

    internal abstract bool CapRaid();

    internal abstract bool CapHideout();

    internal abstract bool CapNaval();

    internal abstract bool RcmSimulationDamage();

    internal abstract bool RbmSimulationDamage();

    internal abstract float DamageCalibration();

    internal abstract int HorseHitShare();

    internal abstract bool SimLeaderBonuses();

    internal abstract bool LearnFromBattles();

    internal abstract bool CaptainBonuses();

    internal abstract bool PhasesEnabled();

    internal abstract BattleDoctrine Doctrine();

    internal abstract int ApproachRounds();

    internal abstract float ChargeBonus();

    internal abstract bool TournamentBrackets();

    internal abstract float TournamentDecisiveness();

    internal abstract int TournamentTroopStrength();

    internal abstract bool LogPlayerBattlesOnly();

    internal abstract bool LoggingEnabled();

    // Called in SubModule.OnSubModuleLoad: MCM looks for settings classes only once, right before the main menu.
    internal static void Load()
    {
        if (Current != null || !ModuleHelper.IsModuleActive(McmModuleId)) return;

        try
        {
            string folder = Path.GetDirectoryName(typeof(McmBridge).Assembly.Location) ?? string.Empty;
            Type reader = Assembly.LoadFrom(Path.Combine(folder, SettingsDllName)).GetType(ReaderTypeName, throwOnError: true)!;
            Current = (McmBridge)Activator.CreateInstance(reader, nonPublic: true)!;
        }
        catch (Exception ex)
        {
            FsLog.Warn(SettingsDllName + " could not be loaded. Using " + ModInfo.ConfigurationFileName + " instead. Reason: " + ex.GetType().Name + ": " + ex.Message);
        }
    }
}
