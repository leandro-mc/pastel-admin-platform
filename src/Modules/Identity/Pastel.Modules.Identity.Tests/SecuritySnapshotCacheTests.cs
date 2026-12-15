using Xunit;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Pastel.Modules.Identity.Security;

namespace Pastel.Modules.Identity.Tests;

public sealed class SecuritySnapshotCacheTests
{
    private static SecuritySnapshotCache NewCache() => new(new MemoryCache(Options.Create(new MemoryCacheOptions())));

    [Fact]
    public async Task SecondReadWithinTheTtlDoesNotRecompute()
    {
        var cache = NewCache();
        var calls = 0;

        var first = await cache.GetAsync("k", () => Task.FromResult(++calls));
        var second = await cache.GetAsync("k", () => Task.FromResult(++calls));

        Assert.Equal(1, first);
        Assert.Equal(1, second);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task InvalidateDropsEveryKey()
    {
        var cache = NewCache();
        var calls = 0;
        await cache.GetAsync("a", () => Task.FromResult(++calls));
        await cache.GetAsync("b", () => Task.FromResult(++calls));

        cache.Invalidate();
        var a = await cache.GetAsync("a", () => Task.FromResult(++calls));
        var b = await cache.GetAsync("b", () => Task.FromResult(++calls));

        Assert.Equal(3, a);
        Assert.Equal(4, b);
    }

    [Fact]
    public async Task AFailedComputationIsNotCached()
    {
        var cache = NewCache();

        await Assert.ThrowsAsync<InvalidOperationException>(() => cache.GetAsync<int>("k", () => throw new InvalidOperationException()));
        var value = await cache.GetAsync("k", () => Task.FromResult(7));

        Assert.Equal(7, value);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("Local-Only-Test-Owner-2026!", true)]
    [InlineData("CHANGE_THIS_VALUE", true)]
    [InlineData("k9$Zr2!vQe8-Wm4#Lp7TxYb3nHs6", false)]
    public void ExampleSecretsAreRecognized(string? value, bool isExample) =>
        Assert.Equal(isExample, ExampleSecrets.IsExample(value));
}
