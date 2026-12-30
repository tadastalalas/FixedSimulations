using System.Xml.Serialization;

namespace FixedSimulations.Data;

// One number the simulation learns from the player's real battles, and how much evidence is behind it.
public class LearnedValue
{
    [XmlAttribute]
    public float Value { get; set; }

    // Hits counted so far, limited to Balance.LearningMaxHits so that old battles fade.
    [XmlAttribute]
    public int Hits { get; set; }

    public LearnedValue()
    {
    }

    internal LearnedValue(float value, int hits)
    {
        Value = value;
        Hits = hits;
    }
}
