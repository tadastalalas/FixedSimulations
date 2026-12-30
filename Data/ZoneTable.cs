namespace FixedSimulations.Data;

// One landed hit of a striker troop on a struck troop: absolute damage per body zone (rider) and on the horse.
// Sample draws a zone by hit weight; Mean is the expected damage (logs). Built once per troop pair by a damage model.
internal sealed class ZoneTable
{
    internal float[] Damage = [];      // per rider zone, HP
    internal float[] Cumulative = [];  // cumulative rider zone weights; the last entry is 1
    internal float HorseDamage;
    internal float HorseShare;         // share of hits on the horse; 0 for troops on foot
    internal float RiderMean;          // expected damage of a hit on the rider
    internal float Mean;
    internal DamageModel Model;
    internal bool IsMissile;           // the model gives the striker a missile weapon

    internal float Sample(float roll)
    {
        if (roll < HorseShare) return HorseDamage;
        float u = (roll - HorseShare) / (1f - HorseShare);
        for (int i = 0; i < Cumulative.Length; i++)
            if (u < Cumulative[i]) return Damage[i];
        return Damage[Damage.Length - 1];
    }

    internal static ZoneTable Build(DamageModel model, bool isMissile, float[] damage, float[] weights, float horseDamage, float horseShare)
    {
        ZoneTable table = new() { Damage = damage, Cumulative = new float[weights.Length], HorseDamage = horseDamage, HorseShare = horseShare, Model = model, IsMissile = isMissile };
        float total = 0f, sum = 0f, rider = 0f;
        for (int i = 0; i < weights.Length; i++) total += weights[i];
        for (int i = 0; i < weights.Length; i++)
        {
            sum += weights[i];
            table.Cumulative[i] = sum / total;
            rider += damage[i] * weights[i] / total;
        }
        table.RiderMean = rider;
        table.Mean = rider * (1f - horseShare) + horseDamage * horseShare;
        return table;
    }
}
