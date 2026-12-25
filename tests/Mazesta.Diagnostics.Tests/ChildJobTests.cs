using System.Diagnostics; using Xunit; using Mazesta.Diagnostics.Windows;
namespace Mazesta.Diagnostics.Tests;

public class ChildJobTests
{
    [Fact] public void A_child_ends_when_the_job_is_closed()
    {
        using var child = Process.Start(new ProcessStartInfo("ping.exe", "-n 60 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true })!;
        try
        {
            using (var job = new ChildJob()) { Assert.True(job.Add(child)); Assert.False(child.WaitForExit(300)); }
            Assert.True(child.WaitForExit(5000));
        }
        finally { if (!child.HasExited) child.Kill(); }
    }
}
