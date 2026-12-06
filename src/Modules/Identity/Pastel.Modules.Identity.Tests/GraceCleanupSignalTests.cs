using Pastel.Modules.Identity.Security;
using Xunit;

namespace Pastel.Modules.Identity.Tests;

/// <summary>El aviso de vencimientos de gracia: sin vencimientos no hay trabajo, y ninguno se pierde ni se adelanta.</summary>
public sealed class GraceCleanupSignalTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void WithoutScheduledDueDatesThereIsNothingToDo()
    {
        var signal = new GraceCleanupSignal();

        Assert.Null(signal.NextDue);
        Assert.Equal(0, signal.Consume(Now));
    }

    [Fact]
    public void TheNearestDueDateIsReportedWhateverTheSchedulingOrder()
    {
        var signal = new GraceCleanupSignal();
        signal.Schedule(Now.AddSeconds(30));
        signal.Schedule(Now.AddSeconds(10));
        signal.Schedule(Now.AddSeconds(20));

        Assert.Equal(Now.AddSeconds(10), signal.NextDue);
    }

    [Fact]
    public void ConsumingDropsOnlyTheDueDatesAlreadyReachedAndKeepsTheLaterOnes()
    {
        var signal = new GraceCleanupSignal();
        signal.Schedule(Now.AddSeconds(10));
        signal.Schedule(Now.AddSeconds(20));
        signal.Schedule(Now.AddSeconds(60));

        Assert.Equal(2, signal.Consume(Now.AddSeconds(20)));
        Assert.Equal(Now.AddSeconds(60), signal.NextDue);
    }

    [Fact]
    public async Task SchedulingWakesTheWaiterAndTheWaitTimesOutWithoutNotice()
    {
        var signal = new GraceCleanupSignal();

        Assert.False(await signal.WaitAsync(TimeSpan.FromMilliseconds(20), CancellationToken.None));
        signal.Schedule(Now);
        Assert.True(await signal.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None));
    }
}
