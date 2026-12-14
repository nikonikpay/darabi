namespace Mazesta.Core.Hardware;

public sealed record SensorDefinition(SensorId Id, HardwareId Hardware, string Name, SensorKind Kind, Unit Unit, SensorRole Role, int Ordinal)
{
    /// <summary>The driver hides this one by default: a chip input it has no name for, often with nothing wired to it. Listed for completeness, never given a role or put in a report.</summary>
    public bool Hidden { get; init; }
}
