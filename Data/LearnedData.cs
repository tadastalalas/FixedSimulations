namespace FixedSimulations.Data;

// Shape of the file with the learned values (Simulation\BattleLearning.cs). It is not part of a save.
public class LearnedData
{
    // The combat setup the values were learned with (Compat\CombatSetup.cs). Another setup starts from the beginning.
    public string Setup { get; set; } = "";

    public DamageModel Model { get; set; }

    public int Battles { get; set; }

    public string LastBattle { get; set; } = "";

    public LearnedValues Values { get; set; } = new();

    // The values before the last battle: the same battle fought again after a reload replaces it.
    public LearnedValues BeforeLastBattle { get; set; } = new();
}
