using System;
using System.Runtime.Serialization;
using CoreRemoting.RemoteDelegates.EventFilters;
using CoreRemoting.Serialization.NeoBinary;
using Xunit;

namespace CoreRemoting.Tests.RemoteDelegates.EventFilters;

public class CyclicFilterTests
{
    private static CombinedEventFilter MakeCyclic()
    {
        var f = new CombinedEventFilter();
        f.EventFilters = [f];
        return f;
    }

    [Fact]
    public void Contains_throws_on_cyclic_filter()
    {
        var cyclic = MakeCyclic();
        Assert.Throws<SerializationException>(() => cyclic.Contains<SessionEventFilter>());
    }

    [Fact]
    public void EnsureRegistered_throws_on_cyclic_filter()
    {
        var cyclic = MakeCyclic();
        Assert.Throws<SerializationException>(cyclic.EnsureRegistered);
    }

    [Fact]
    public void ResolveAutoSessionFilter_throws_on_cyclic_filter()
    {
        var cyclic = MakeCyclic();
        Assert.Throws<SerializationException>(() => cyclic.ResolveAutoSessionFilter(Guid.NewGuid()));
    }

    [Fact]
    public void AllowInvocation_returns_false_for_cyclic_filter()
    {
        var cyclic = MakeCyclic();
        // should not throw or stack overflow
        Assert.False(cyclic.AllowInvocation(null, EventArgs.Empty));
    }

    [Fact]
    public void Cyclic_filter_round_trips_through_neo_binary_and_is_caught_by_all_gates()
    {
        // NeoBinary preserves reference cycles, so a malicious client (or a buggy one)
        // can deliver a cyclic filter to the server
        var cyclic = MakeCyclic();

        var serializer = new NeoBinarySerializerAdapter();
        var raw = serializer.Serialize(cyclic);
        var restored = serializer.Deserialize<CombinedEventFilter>(raw);

        Assert.NotNull(restored);
        Assert.Same(restored, restored.EventFilters[0]);   // cycle preserved

        // all four gates must fail cleanly (no StackOverflowException)
        Assert.Throws<SerializationException>(() => restored.ResolveAutoSessionFilter(Guid.NewGuid()));
        Assert.Throws<SerializationException>(() => restored.EnsureRegistered());
        Assert.Throws<SerializationException>(() => restored.Contains<SessionEventFilter>());
        Assert.False(restored.AllowInvocation(null, EventArgs.Empty));
    }
}