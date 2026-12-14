using LibreHardwareMonitor.Hardware;
namespace Mazesta.Hardware.Tests.Fakes;
public sealed class FakeControl(Identifier id) : IControl
{
    public Identifier Identifier { get; } = id;
    public ControlMode ControlMode => ControlMode.Default;
    public ISensor Sensor => null!;
    public float MaxSoftwareValue => 100; public float MinSoftwareValue => 0; public float SoftwareValue => 0;
    public void SetDefault() { } public void SetSoftware(float value) { }
}
