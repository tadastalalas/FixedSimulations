using System;
using System.Xml;
using System.Xml.Serialization;
using FixedSimulations.Core;
using FixedSimulations.Data;
using FixedSimulations.Diagnostics;
using FixedSimulations.Patches;
using TaleWorlds.Engine;
using TaleWorlds.Library;

namespace FixedSimulations.Simulation;

// FS-FEATURE: the simulation learns from the player's real battles | gate: setting:LearnFromBattles
// Missions\BattleRecorder.cs counts a real battle, this class turns it into five slowly moving numbers that replace their start values in
// Core\Balance.cs. The numbers are kept in one small file in the game's Configs folder, never in a save. Who wins a battle is never used.
internal static class BattleLearning
{
    internal const string FileName = ModInfo.ModuleId + "_Learned.xml";

    private static LearnedData _data = new();
    private static XmlSerializer? _serializer;

    private static XmlSerializer Serializer => _serializer ??= new XmlSerializer(typeof(LearnedData));

    private static PlatformFilePath FilePath => new(EngineFilePaths.ConfigsPath, FileName);

    // A combat mod that was removed or switched off since the last real battle: its values do not fit any more.
    private static bool Fits => ModSettings.LearnFromBattles && _data.Model == SimulationHitRcmPatches.ActiveModel;

    // The factor for a hit of this table. The table's own kind counts, because that is what the real hits were compared with. Values that
    // were learned with another damage model do not fit and are left out.
    internal static float HitFactor(ZoneTable table)
    {
        if (_data.Model != table.Model || !ModSettings.LearnFromBattles) return Balance.HitQuality;
        return table.IsMissile ? _data.Values.MissileHit.Value : _data.Values.MeleeHit.Value;
    }

    internal static float FootMissileBlock => Fits ? _data.Values.FootMissileBlock.Value : Balance.FootMissileBlock;

    internal static float MountedMissileBlock => Fits ? _data.Values.MountedMissileBlock.Value : Balance.MountedMissileBlock;

    internal static float TroopHealth => Fits ? _data.Values.TroopHealth.Value : Balance.LearningStartHealth;

    // For the log: the values in use.
    internal static string Line()
    {
        if (!ModSettings.LearnFromBattles) return "learn=off";
        LearnedValues v = _data.Values;
        return $"learn={_data.Model}/{_data.Battles} melee={Text(v.MeleeHit)} missile={Text(v.MissileHit)} blockFoot={Text(v.FootMissileBlock)} blockMounted={Text(v.MountedMissileBlock)} hp={Text(v.TroopHealth)}";
    }

    // Called on every game start.
    internal static void Load()
    {
        _data = new LearnedData();
        if (!FileHelper.FileExists(FilePath)) return;
        try
        {
            using System.IO.StringReader text = new(FileHelper.GetFileContentString(FilePath) ?? "");
            using XmlReader reader = XmlReader.Create(text);
            if (Serializer.Deserialize(reader) is not LearnedData data) return;
            Limit(data.Values);
            Limit(data.BeforeLastBattle);
            _data = data;
        }
        catch (Exception ex) when (ex is InvalidOperationException or XmlException)
        {
            FsLog.Warn(FileName + " was broken, learning starts from the beginning. Reason: " + (ex.InnerException?.Message ?? ex.Message));
        }
    }

    // Called once at the start of a real battle. Another combat setup makes the old values worthless.
    internal static void UseSetup(string setup, DamageModel model)
    {
        if (_data.Setup == setup) return;
        if (_data.Battles > 0) FsLog.Debug($"LEARN new combat setup, starting from the beginning. Old: {_data.Setup}. New: {setup}");
        _data = new LearnedData { Setup = setup, Model = model };
    }

    // Called once after a real battle with a result.
    internal static void Learn(string battle, BattleTally tally)
    {
        bool again = _data.LastBattle == battle;
        LearnedValues before = again ? _data.BeforeLastBattle : _data.Values;
        LearnedValues after = before.Copy();
        bool learned = Move(after.MeleeHit, tally.MeleeReal, tally.MeleePredicted, tally.MeleeHits, Balance.HitQuality);
        learned |= Move(after.MissileHit, tally.MissileReal, tally.MissilePredicted, tally.MissileHits, Balance.HitQuality);
        learned |= Move(after.FootMissileBlock, tally.FootBlocked, tally.FootMissiles, tally.FootMissiles, Balance.FootMissileBlock);
        learned |= Move(after.MountedMissileBlock, tally.MountedBlocked, tally.MountedMissiles, tally.MountedMissiles, Balance.MountedMissileBlock);
        learned |= Move(after.TroopHealth, tally.HealthReal, tally.HealthPredicted, tally.HealthHits, Balance.LearningStartHealth);
        if (learned)
        {
            Limit(after);
            _data.BeforeLastBattle = before;
            _data.Values = after;
            _data.LastBattle = battle;
            if (!again) _data.Battles++;
            Save();
        }

        if (FsLog.Enabled)
            FsLog.Debug($"LEARN key={battle} learned={learned} again={again} measured: melee={Text(tally.MeleeReal, tally.MeleePredicted, tally.MeleeHits)}"
                        + $" missile={Text(tally.MissileReal, tally.MissilePredicted, tally.MissileHits)} blockFoot={Text(tally.FootBlocked, tally.FootMissiles, tally.FootMissiles)}"
                        + $" blockMounted={Text(tally.MountedBlocked, tally.MountedMissiles, tally.MountedMissiles)} hp={Text(tally.HealthReal, tally.HealthPredicted, tally.HealthHits)} | now: {Line()}");
    }

    // The start value counts as much as LearningStartHits hits, so the first battles move it only a little.
    private static bool Move(LearnedValue value, double real, double predicted, int hits, float start)
    {
        if (hits < Balance.LearningMinHits || predicted <= 0d) return false;
        int counted = Math.Min(hits, Balance.LearningMaxHitsPerBattle);
        float measured = (float)(real / predicted);
        float step = (measured - value.Value) * counted / (Balance.LearningStartHits + value.Hits + counted);
        float limit = start * Balance.LearningMaxStep;
        value.Value += MathF.Clamp(step, -limit, limit);
        value.Hits = Math.Min(value.Hits + counted, Balance.LearningMaxHits);
        return true;
    }

    private static void Limit(LearnedValues values)
    {
        Limit(values.MeleeHit, Balance.LearningMinHitFactor, Balance.LearningMaxHitFactor, Balance.HitQuality);
        Limit(values.MissileHit, Balance.LearningMinHitFactor, Balance.LearningMaxHitFactor, Balance.HitQuality);
        Limit(values.FootMissileBlock, Balance.LearningMinBlock, Balance.LearningMaxBlock, Balance.FootMissileBlock);
        Limit(values.MountedMissileBlock, Balance.LearningMinBlock, Balance.LearningMaxBlock, Balance.MountedMissileBlock);
        Limit(values.TroopHealth, Balance.LearningMinHealth, Balance.LearningMaxHealth, Balance.LearningStartHealth);
    }

    private static void Limit(LearnedValue value, float min, float max, float start)
    {
        value.Value = float.IsNaN(value.Value) ? start : MathF.Clamp(value.Value, min, max);
        value.Hits = Math.Min(Math.Max(value.Hits, 0), Balance.LearningMaxHits);
    }

    private static void Save()
    {
        using System.IO.StringWriter text = new();
        using (XmlWriter writer = XmlWriter.Create(text, new XmlWriterSettings { Indent = true, OmitXmlDeclaration = true }))
        {
            XmlSerializerNamespaces namespaces = new();
            namespaces.Add(string.Empty, string.Empty);
            Serializer.Serialize(writer, _data, namespaces);
        }

        if (FileHelper.SaveFileString(FilePath, text.ToString()) != SaveResult.Success)
            FsLog.Warn(FileName + " could not be written, the learned values are kept until the game is closed. Reason: " + FileHelper.GetError());
    }

    private static string Text(LearnedValue value) => $"{value.Value:0.000}({value.Hits})";

    private static string Text(double real, double predicted, int hits) => predicted > 0d ? $"{real / predicted:0.000}({hits})" : "-";
}
