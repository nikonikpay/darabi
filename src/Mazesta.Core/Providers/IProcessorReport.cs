namespace Mazesta.Core.Providers;
/// <summary>A sensor provider that can dump the processor's raw registers and tables, for finding why a model lacks a reading.</summary>
public interface IProcessorReport { string ProcessorReport(); }
