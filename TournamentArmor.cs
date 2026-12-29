using System.Collections.Generic;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace FixedSimulations;

// Fraction of a blunt practice-weapon hit reaching the body (1 = unarmored), zone-weighted like
// RcmSimulationModel. Priority: RCM pipeline > RBM Combat pipeline > vanilla curve.
internal static class TournamentArmor
{
    internal const float RefMagnitude = 50f;
    internal const int RefSkill = 150;
    internal const float PracticeWeight = 2f;
    private const string PracticeType = "Mace";

    private static readonly (BoneBodyPartType Part, float Weight, bool Face)[] Zones =
    [
        (BoneBodyPartType.Head, 0.06f, false), (BoneBodyPartType.Head, 0.04f, true), (BoneBodyPartType.Neck, 0.05f, false),
        (BoneBodyPartType.Chest, 0.20f, false), (BoneBodyPartType.Abdomen, 0.15f, false), (BoneBodyPartType.ShoulderLeft, 0.15f, false),
        (BoneBodyPartType.ArmLeft, 0.15f, false), (BoneBodyPartType.Legs, 0.20f, false),
    ];

    private static readonly Dictionary<CharacterObject, float> Cache = new();

    internal static void Clear() => Cache.Clear();

    internal static float BluntThrough(CharacterObject c)
    {
        if (Cache.TryGetValue(c, out float cached)) return cached;
        float through = RcmBridge.IsActive ? RcmSimulationModel.GetBluntDamageThrough(c)
            : RbmBridge.IsCombatActive ? RbmThrough(c.Equipment)
            : VanillaThrough(c.Equipment);
        Cache[c] = through;
        return through;
    }

    private static float RbmThrough(Equipment e)
    {
        float magnitude = RbmBridge.SkillMagnitude(RefMagnitude, PracticeType, DamageTypes.Blunt, RefSkill, StrikeType.Swing, PracticeWeight);
        float armored = 0f, naked = 0f;
        for (int i = 0; i < Zones.Length; i++)
        {
            (BoneBodyPartType part, float weight, bool face) = Zones[i];
            float share = weight * RbmBridge.BodyPartMultiplier(part, DamageTypes.Blunt);
            float armor = face ? RbmBridge.FaceArmor(e) : RbmBridge.ZoneArmor(e, part);
            armored += share * RbmBridge.ComputeDamage(PracticeType, DamageTypes.Blunt, magnitude, armor, 1f, RbmBridge.ZoneMaterial(e, part));
            naked += share * RbmBridge.ComputeDamage(PracticeType, DamageTypes.Blunt, magnitude, 0f, 1f, ArmorComponent.ArmorMaterialTypes.None);
        }
        return MBMath.ClampFloat(armored / MathF.Max(naked, 0.01f), 0.05f, 1f);
    }

    // Vanilla blunt: magnitude * 100 / (100 + armor).
    private static float VanillaThrough(Equipment e)
    {
        float body = e.GetHumanBodyArmorSum();
        return 0.10f * Curve(e.GetHeadArmorSum()) + 0.05f * Curve(body * 0.35f) + 0.35f * Curve(body)
             + 0.30f * Curve(e.GetArmArmorSum()) + 0.20f * Curve(e.GetLegArmorSum());
    }

    private static float Curve(float armor) => 100f / (100f + armor);
}