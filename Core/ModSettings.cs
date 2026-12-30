using System;
using System.IO;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Serialization;
using FixedSimulations.Data;
using FixedSimulations.Diagnostics;

namespace FixedSimulations.Core;

// The only place mod code reads settings from. MCM loaded -> MCM. MCM not loaded -> ModConfiguration.xml.
internal static class ModSettings
{
    private static ModConfiguration _xml = new();
    private static XmlSerializer? _serializer;
    private static McmBridge? _mcm;

    #region GeneralSettings
    internal static bool Enabled => _mcm != null ? _mcm.Enabled() : _xml.GeneralSettings.Enabled;
    internal static int RefillThresholdPercent => _mcm != null ? _mcm.RefillThresholdPercent() : _xml.GeneralSettings.RefillThresholdPercent;
    internal static int ManualTotalCap => _mcm != null ? _mcm.ManualTotalCap() : _xml.GeneralSettings.ManualTotalCap;
    internal static TroopSplitRule SplitMode => _mcm != null ? _mcm.SplitMode() : _xml.GeneralSettings.SplitMode;
    internal static bool UseSpawnPrioritization => _mcm != null ? _mcm.UseSpawnPrioritization() : _xml.GeneralSettings.UseSpawnPrioritization;
    internal static bool ReplicateMorale => _mcm != null ? _mcm.ReplicateMorale() : _xml.GeneralSettings.ReplicateMorale;
    #endregion

    #region BattleTypeSettings
    internal static bool CapField => _mcm != null ? _mcm.CapField() : _xml.BattleTypeSettings.CapField;
    internal static bool CapSiege => _mcm != null ? _mcm.CapSiege() : _xml.BattleTypeSettings.CapSiege;
    internal static bool CapSallyOut => _mcm != null ? _mcm.CapSallyOut() : _xml.BattleTypeSettings.CapSallyOut;
    internal static bool CapRaid => _mcm != null ? _mcm.CapRaid() : _xml.BattleTypeSettings.CapRaid;
    internal static bool CapHideout => _mcm != null ? _mcm.CapHideout() : _xml.BattleTypeSettings.CapHideout;
    internal static bool CapNaval => _mcm != null ? _mcm.CapNaval() : _xml.BattleTypeSettings.CapNaval;
    #endregion

    #region CombatModSettings
    internal static bool RcmSimulationDamage => _mcm != null ? _mcm.RcmSimulationDamage() : _xml.CombatModSettings.RcmSimulationDamage;
    internal static bool RbmSimulationDamage => _mcm != null ? _mcm.RbmSimulationDamage() : _xml.CombatModSettings.RbmSimulationDamage;
    internal static float DamageCalibration => _mcm != null ? _mcm.DamageCalibration() : _xml.CombatModSettings.DamageCalibration;
    internal static int HorseHitShare => _mcm != null ? _mcm.HorseHitShare() : _xml.CombatModSettings.HorseHitShare;
    internal static bool SimLeaderBonuses => _mcm != null ? _mcm.SimLeaderBonuses() : _xml.CombatModSettings.SimLeaderBonuses;
    internal static bool LearnFromBattles => _mcm != null ? _mcm.LearnFromBattles() : _xml.CombatModSettings.LearnFromBattles;
    internal static bool CaptainBonuses => _mcm != null ? _mcm.CaptainBonuses() : _xml.CombatModSettings.CaptainBonuses;
    #endregion

    #region BattlePhaseSettings
    internal static bool PhasesEnabled => _mcm != null ? _mcm.PhasesEnabled() : _xml.BattlePhaseSettings.PhasesEnabled;
    internal static BattleDoctrine Doctrine => _mcm != null ? _mcm.Doctrine() : _xml.BattlePhaseSettings.Doctrine;
    internal static int ApproachRounds => _mcm != null ? _mcm.ApproachRounds() : _xml.BattlePhaseSettings.ApproachRounds;
    internal static float ChargeBonus => _mcm != null ? _mcm.ChargeBonus() : _xml.BattlePhaseSettings.ChargeBonus;
    #endregion

    #region TournamentSettings
    internal static bool TournamentBrackets => _mcm != null ? _mcm.TournamentBrackets() : _xml.TournamentSettings.TournamentBrackets;
    internal static float TournamentDecisiveness => _mcm != null ? _mcm.TournamentDecisiveness() : _xml.TournamentSettings.TournamentDecisiveness;
    internal static int TournamentTroopStrength => _mcm != null ? _mcm.TournamentTroopStrength() : _xml.TournamentSettings.TournamentTroopStrength;
    #endregion

    #region TechnicalSettings
    internal static bool LogPlayerBattlesOnly => _mcm != null ? _mcm.LogPlayerBattlesOnly() : _xml.TechnicalSettings.LogPlayerBattlesOnly;
    internal static bool LoggingEnabled => _mcm != null ? _mcm.LoggingEnabled() : _xml.TechnicalSettings.LoggingEnabled;
    #endregion

    private static XmlSerializer Serializer => _serializer ??= new XmlSerializer(typeof(ModConfiguration));

    // Called on every game start.
    internal static void Reload()
    {
        _mcm = null;
        _xml = new ModConfiguration();

        if (McmBridge.Current is { } mcm)
        {
            if (mcm.HasSettings())
            {
                _mcm = mcm;
                return;
            }

            FsLog.Warn("MCM is loaded but returned no settings for this mod. Using " + ModInfo.ConfigurationFileName + " instead.");
        }

        _xml = LoadFromFile();
    }

    private static ModConfiguration LoadFromFile()
    {
        string path = Path.Combine(ModInfo.ModuleRoot, ModInfo.ConfigurationFileName);
        ModConfiguration configuration = new();

        if (!File.Exists(path))
        {
            FsLog.Warn(ModInfo.ConfigurationFileName + " was missing. Created it with the default settings.");
            TryWrite(path, configuration);
            return configuration;
        }

        try
        {
            configuration = Read(path);
            if (!HasEverySetting(path, configuration))
            {
                FsLog.Warn(ModInfo.ConfigurationFileName + " had missing settings. Added them with their default values.");
                TryWrite(path, configuration);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or XmlException)
        {
            FsLog.Warn(ModInfo.ConfigurationFileName + " was broken and was replaced with the default settings. Reason: " + (ex.InnerException?.Message ?? ex.Message));
            configuration = new ModConfiguration();
            TryWrite(path, configuration);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            FsLog.Warn(ModInfo.ConfigurationFileName + " could not be opened. Using the default settings. Reason: " + ex.Message);
            configuration = new ModConfiguration();
        }

        // Out-of-range values are corrected in memory only; the file keeps what the player typed.
        configuration.Clamp();
        return configuration;
    }

    private static ModConfiguration Read(string path)
    {
        using FileStream stream = File.OpenRead(path);
        return Serializer.Deserialize(stream) as ModConfiguration ?? new ModConfiguration();
    }

    private static void TryWrite(string path, ModConfiguration configuration)
    {
        try
        {
            XmlWriterSettings writerSettings = new() { Indent = true, Encoding = Encoding.UTF8 };
            using XmlWriter writer = XmlWriter.Create(path, writerSettings);
            Serializer.Serialize(writer, configuration, NoNamespaces());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            FsLog.Warn(ModInfo.ConfigurationFileName + " could not be written. The settings are kept in memory for this session. Reason: " + ex.Message);
        }
    }

    private static bool HasEverySetting(string path, ModConfiguration configuration)
    {
        XDocument complete = new();
        using (XmlWriter writer = complete.CreateWriter())
        {
            Serializer.Serialize(writer, configuration, NoNamespaces());
        }

        XElement? fileRoot = XDocument.Load(path).Root;
        return fileRoot != null && complete.Root != null && ContainsEveryElement(fileRoot, complete.Root);
    }

    private static bool ContainsEveryElement(XElement actual, XElement expected)
    {
        foreach (XElement expectedChild in expected.Elements())
        {
            XElement? actualChild = actual.Element(expectedChild.Name);
            if (actualChild == null || !ContainsEveryElement(actualChild, expectedChild)) return false;
        }

        return true;
    }

    private static XmlSerializerNamespaces NoNamespaces()
    {
        XmlSerializerNamespaces namespaces = new();
        namespaces.Add(string.Empty, string.Empty);
        return namespaces;
    }
}
