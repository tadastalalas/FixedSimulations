using System.Collections.Generic;
using FixedSimulations.Compat;
using FixedSimulations.Core;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace FixedSimulations.Simulation;

// Fraction of a blunt practice-weapon hit reaching the body (1 = unarmored), zone-weighted like
// RcmSimulationModel. Priority: RCM pipeline > RBM Combat pipeline > vanilla curve.
internal static class TournamentArmor
{
    private const string PracticeType = "Mace";

    private static readonly (BoneBodyPartType Part, float Weight, bool Face)[] Zones =
    [
        (BoneBodyPartType.Head, Balance.HeadHitShare, false), (BoneBodyPartType.Head, Balance.FaceHitShare, true), (BoneBodyPartType.Neck, Balance.NeckHitShare, false),
        (BoneBodyPartType.Chest, Balance.ChestHitShare, false), (BoneBodyPartType.Abdomen, Balance.AbdomenHitShare, false), (BoneBodyPartType.ShoulderLeft, Balance.ShoulderHitShare, false),
        (BoneBodyPartType.ArmLeft, Balance.ArmHitShare, false), (BoneBodyPartType.Legs, Balance.LegHitShare, false),
    ];

    private static readonly Dictionary<CharacterObject, float> Cache = new();

    internal static void Clear() => Cache.Clear();

    internal static float BluntThrough(CharacterObject c)
    {
        if (Cache.TryGetValue(c, out float cached)) return cached;
        float? rcm = RcmBridge.IsActive ? RcmSimulationModel.GetBluntDamageThrough(c) : null;
        float through = rcm ?? (RbmBridge.IsCombatActive ? RbmThrough(c.Equipment) : VanillaThrough(c.Equipment));
        Cache[c] = through;
        return through;
    }

    private static float RbmThrough(Equipment e)
    {
        float magnitude = RbmBridge.SkillMagnitude(Balance.PracticeMagnitude, PracticeType, DamageTypes.Blunt, Balance.PracticeSkill, StrikeType.Swing, Balance.PracticeWeight);
        float armored = 0f, naked = 0f;
        for (int i = 0; i < Zones.Length; i++)
        {
            (BoneBodyPartType part, float weight, bool face) = Zones[i];
            float share = weight * RbmBridge.BodyPartMultiplier(part, DamageTypes.Blunt);
            float armor = face ? RbmBridge.FaceArmor(e) : RbmBridge.ZoneArmor(e, part);
            armored += share * RbmBridge.ComputeDamage(PracticeType, DamageTypes.Blunt, magnitude, armor, 1f, RbmBridge.ZoneMaterial(e, part));
            naked += share * RbmBridge.ComputeDamage(PracticeType, DamageTypes.Blunt, magnitude, 0f, 1f, ArmorComponent.ArmorMaterialTypes.None);
        }
        return MBMath.ClampFloat(armored / MathF.Max(naked, Balance.MinPracticeHit), Balance.MinArmorThrough, 1f);
    }

    // Vanilla blunt: magnitude * 100 / (100 + armor).
    private static float VanillaThrough(Equipment e)
    {
        float body = e.GetHumanBodyArmorSum();
        return Balance.HeadAndFaceHitShare * Curve(e.GetHeadArmorSum()) + Balance.NeckHitShare * Curve(body * Balance.NeckArmorFromBody) + Balance.TorsoHitShare * Curve(body)
             + Balance.ShoulderAndArmHitShare * Curve(e.GetArmArmorSum()) + Balance.LegHitShare * Curve(e.GetLegArmorSum());
    }

    private static float Curve(float armor) => Balance.VanillaBluntArmorBase / (Balance.VanillaBluntArmorBase + armor);
}
