namespace FixedSimulations.Compat;

// Another mod that calculates simulated battles itself. Its Harmony patches are found by their owner id or by the assembly of their code.
internal sealed class SimulationMod(string name, string assembly, string harmonyId)
{
    internal readonly string Name = name;
    internal readonly string Assembly = assembly;
    internal readonly string HarmonyId = harmonyId;

    internal bool Found;
    internal bool Shown;
    internal int PatchesLeft;
}
