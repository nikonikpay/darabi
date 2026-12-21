using Xunit; using Mazesta.Diagnostics.Gpu.Benchmarks;
namespace Mazesta.Diagnostics.Gpu.Tests;

public class GpuFaultTests
{
    [Fact] public void Only_a_lost_device_or_a_wrong_result_is_the_cards_fault()
    {
        Assert.Equal(GpuFault.Kind.Lost, GpuFault.Of(new GpuLostException("removed")));
        Assert.Equal(GpuFault.Kind.Wrong, GpuFault.Of(new GpuWrongResultException("differs")));
        Assert.Equal(GpuFault.Kind.Lost, GpuFault.Of(new SharpGen.Runtime.SharpGenException(new SharpGen.Runtime.Result(unchecked((int)0x887A0005)))));
        Assert.Equal(GpuFault.Kind.Unsupported, GpuFault.Of(new SharpGen.Runtime.SharpGenException(new SharpGen.Runtime.Result(unchecked((int)0x887A0004)))));   // DXGI_ERROR_UNSUPPORTED
        Assert.Equal(GpuFault.Kind.Internal, GpuFault.Of(new InvalidOperationException("The test readout bitmap could not be created.")));
        Assert.Equal(GpuFault.Kind.Internal, GpuFault.Of(new FileNotFoundException("shader")));
        Assert.Equal(GpuFault.Kind.Cancelled, GpuFault.Of(new OperationCanceledException()));
        Assert.Equal(GpuFault.Kind.Unsupported, GpuFault.Of(new GpuUnsupportedException("no DXR")));
        Assert.Equal(GpuFault.Kind.Lost, GpuFault.Of(new System.ComponentModel.Win32Exception(unchecked((int)0x887A0006))));   // as the compute library throws a hung device
        Assert.Equal(GpuFault.Kind.Lost, GpuFault.Of(new InvalidOperationException("The device \"X\" has been lost and can no longer be used.")));
        Assert.Equal(GpuFault.Kind.Internal, GpuFault.Of(new System.ComponentModel.Win32Exception(unchecked((int)0x8007000E))));   // out of memory
    }

    // What the compute library itself throws for a failed call, not what this test thinks it does.
    [Theory, InlineData(0x887A0005, true), InlineData(0x887A0006, true), InlineData(0x887A0007, true), InlineData(0x887A0020, true), InlineData(0x8007000E, false)]
    public void The_compute_library_s_own_exception_for_a_lost_device_is_known(uint code, bool lost)
    {
        var assert = typeof(ComputeSharp.GraphicsDevice).Assembly.GetType("ComputeSharp.Core.Extensions.HRESULTExtensions", true)!
            .GetMethod("Assert", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public, [typeof(int)])!;
        var thrown = Assert.Throws<System.Reflection.TargetInvocationException>(() => assert.Invoke(null, [unchecked((int)code)])).InnerException!;
        Assert.Equal(lost ? GpuFault.Kind.Lost : GpuFault.Kind.Internal, GpuFault.Of(thrown));
    }

    [Fact] public void A_compute_test_blames_the_card_only_for_a_lost_device_or_after_wrong_results()
    {
        TestOutcome After(Exception e, long errors) => GpuFault.Result(new TestId("gpu.steady"), default, default, errors, e, "the run").Outcome;
        Assert.Equal(TestOutcome.Failed, After(new System.ComponentModel.Win32Exception(unchecked((int)0x887A0005)), 0));
        Assert.Equal(TestOutcome.Error, After(new System.ComponentModel.Win32Exception(unchecked((int)0x8007000E)), 0));
        Assert.Equal(TestOutcome.Failed, After(new FileNotFoundException("shader"), 3));
    }
}
