using System;
using System.IO;
using TaleWorlds.CampaignSystem.MapEvents;

namespace FixedSimulations;

// Plain-text log in <module>\Logs\FixedSimulations.log. Battle-level summaries only,
// never per-hit lines. Files over 2 MB are archived with a timestamp at session start, never deleted.
internal static class DebugLog
{
    private static readonly object Sync = new();
    private static string? _path;
    private static bool _failed;

    internal static bool Enabled => Settings.Instance?.DebugLogs ?? false;
    private static int _nextBattleId;
    internal static int NextBattleId() => ++_nextBattleId;
    
    internal static bool ShouldLog(MapEvent? mapEvent) =>
        Enabled && (!(Settings.Instance?.LogPlayerBattlesOnly ?? false) || (mapEvent?.IsPlayerMapEvent ?? false));

    internal static void Line(string text)
    {
        if (Enabled) Always(text);
    }

    // Written even with Debug Logs off (Auto Resolve Rebalanced switch-off notice).
    internal static void Always(string text)
    {
        if (_failed) return;
        lock (Sync)
        {
            try
            {
                _path ??= Init();
                File.AppendAllText(_path, $"[{DateTime.Now:HH:mm:ss}] {text}{Environment.NewLine}");
            }
            catch (Exception e) // logging must never break the campaign
            {
                _failed = true;
                TaleWorlds.Library.Debug.Print($"[FixedSimulations] debug log disabled for this session: {e.GetType().Name}: {e.Message}");
            }
        }
    }

    private static string Init()
    {
        string binDir = Path.GetDirectoryName(typeof(DebugLog).Assembly.Location)!;
        string moduleDir = Path.GetDirectoryName(Path.GetDirectoryName(binDir)!)!;
        string dir = Path.Combine(moduleDir, "Logs");
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "FixedSimulations.log");
        // Archive instead of delete: paired REAL/SIM runs are calibration evidence.
        if (File.Exists(path) && new FileInfo(path).Length > 2_000_000)
            File.Move(path, Path.Combine(dir, $"FixedSimulations_{DateTime.Now:yyyyMMdd_HHmmss}.log"));
        // Mission patch owners are logged at each REAL census: RBM AI patches its mission classes per mission.
        File.AppendAllText(path, $"{Environment.NewLine}===== Session {DateTime.Now:yyyy-MM-dd HH:mm:ss} ====={Environment.NewLine}{SettingsLine()}{Environment.NewLine}"
                                 + $"{BattleContext.ModulesLine()}{Environment.NewLine}{BattleContext.PatchOwnersLine()}{Environment.NewLine}");
        return path;
    }

    // types = Field, Siege, sally-Out, Raid, Hideout, Naval cap toggles (1/0).
    internal static string SettingsLine()
    {
        Settings? s = Settings.Instance;
        return s is null ? "settings: n/a"
            : $"settings: cap={s.Enabled} types={B(s.CapField)}{B(s.CapSiege)}{B(s.CapSallyOut)}{B(s.CapRaid)}{B(s.CapHideout)}{B(s.CapNaval)}"
              + $" refill={s.RefillThresholdPercent}% manualCap={s.ManualTotalCap} split={s.SplitMode.SelectedValue} spawnPrio={s.UseSpawnPrioritization} morale={s.ReplicateMorale}"
              + $" phases={s.PhasesEnabled} doctrine={s.Doctrine.SelectedValue} approach={s.ApproachRounds} charge={s.ChargeBonus:0.00}"
              + $" rcm={s.RcmSimulationDamage} rbmDmg={s.RbmSimulationDamage} calib={s.RcmCalibration:0.00} horseShare={s.HorseHitShare}% leaderBonus={s.SimLeaderBonuses} | mods: RBM={Globals.IsRbmLoaded}";
    }

    private static char B(bool on) => on ? '1' : '0';
}