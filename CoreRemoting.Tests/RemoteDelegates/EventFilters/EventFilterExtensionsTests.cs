using System;
using System.Linq;
using CoreRemoting.RemoteDelegates;
using CoreRemoting.RemoteDelegates.EventFilters;
using Xunit;

namespace CoreRemoting.Tests.RemoteDelegates.EventFilters;

public class EventFilterExtensionsTests
{
    private class AllowAllFilter : IEventFilter
    {
        public bool AllowInvocation(params object[] parameters) => true;
    }

    private class MySessionEventArgs : SessionEventArgs { }

    private delegate void CustomDelegateWithSession(object sender, SessionEventArgs args);
    private delegate void CustomDelegateWithSessionInFirstPosition(SessionEventArgs args, int x);
    private delegate void CustomDelegateWithoutSession(object sender, EventArgs args);

    private class TestFilteredEventHandler : IFilteredEventHandler
    {
        public TestFilteredEventHandler(IEventFilter filter, Delegate handler = null)
        {
            EventFilter = filter;
            EventHandler = handler;
        }

        public Delegate EventHandler { get; }
        public IEventFilter EventFilter { get; }
        public bool FilterLocally { get; set; }
    }

    // --- GetFilter ---

    [Fact]
    public void GetFilter_returns_null_for_plain_delegate()
    {
        Action a = () => { };
        Assert.Null(a.GetFilter());
    }

    [Fact]
    public void GetFilter_returns_null_for_null_delegate()
    {
        Delegate d = null;
        Assert.Null(d.GetFilter());
    }

    [Fact]
    public void GetFilter_returns_filter_for_EventHandler_wrapper()
    {
        EventHandler h = (s, e) => { };
        var filter = new SessionEventFilter();
        var wrapped = h.AddFilter(filter);
        Assert.Same(filter, wrapped.GetFilter());
    }

    [Fact]
    public void GetFilter_returns_filter_for_EventHandler_generic_wrapper()
    {
        EventHandler<SessionEventArgs> h = (s, e) => { };
        var filter = new SessionEventFilter();
        var wrapped = h.AddFilter(filter);
        Assert.Same(filter, wrapped.GetFilter());
    }

    [Fact]
    public void GetFilter_returns_filter_for_custom_delegate_wrapper()
    {
        Action<int> a = x => { };
        var filter = new SessionEventFilter();
        var wrapped = a.AddFilter(filter);
        Assert.Same(filter, wrapped.GetFilter());
    }

    // --- Contains (Delegate overload) ---

    [Fact]
    public void Contains_returns_false_for_null_delegate()
    {
        Delegate d = null;
        Assert.False(d.Contains<SessionEventFilter>());
    }

    [Fact]
    public void Contains_returns_false_for_delegate_without_filter()
    {
        Action a = () => { };
        Assert.False(a.Contains<SessionEventFilter>());
    }

    [Fact]
    public void Contains_returns_true_for_matching_filter()
    {
        EventHandler h = (s, e) => { };
        var wrapped = h.AddFilter(new SessionEventFilter());
        Assert.True(wrapped.Contains<SessionEventFilter>());
    }

    [Fact]
    public void Contains_returns_false_for_non_matching_filter()
    {
        EventHandler h = (s, e) => { };
        var wrapped = h.AddFilter(new AllowAllFilter());
        Assert.False(wrapped.Contains<SessionEventFilter>());
    }

    [Fact]
    public void Contains_returns_true_for_nested_combined_filter()
    {
        EventHandler h = (s, e) => { };
        var wrapped = h.AddFilter(new AllowAllFilter()).AddFilter(new SessionEventFilter());
        Assert.True(wrapped.Contains<SessionEventFilter>());
    }

    [Fact]
    public void Contains_returns_true_for_custom_delegate_with_filter()
    {
        Action<int> a = x => { };
        var wrapped = a.AddFilter(new SessionEventFilter());
        Assert.True(wrapped.Contains<SessionEventFilter>());
    }

    // --- Contains (IEventFilter overload) ---

    [Fact]
    public void Filter_Contains_returns_false_for_null()
    {
        IEventFilter filter = null;
        Assert.False(filter.Contains<SessionEventFilter>());
    }

    [Fact]
    public void Filter_Contains_returns_true_for_direct_match()
    {
        IEventFilter filter = new SessionEventFilter();
        Assert.True(filter.Contains<SessionEventFilter>());
    }

    [Fact]
    public void Filter_Contains_returns_false_for_non_matching()
    {
        IEventFilter filter = new AllowAllFilter();
        Assert.False(filter.Contains<SessionEventFilter>());
    }

    [Fact]
    public void Filter_Contains_returns_true_for_nested_combined()
    {
        IEventFilter filter = new CombinedEventFilter(
            new AllowAllFilter(),
            new SessionEventFilter());
        Assert.True(filter.Contains<SessionEventFilter>());
    }

    [Fact]
    public void Filter_Contains_returns_false_for_empty_combined()
    {
        IEventFilter filter = new CombinedEventFilter();
        Assert.False(filter.Contains<SessionEventFilter>());
    }

    // --- IsSessionBoundEvent ---

    [Fact]
    public void IsSessionBoundEvent_returns_false_for_null()
    {
        Delegate d = null;
        Assert.False(d.IsSessionBoundEvent());
    }

    [Fact]
    public void IsSessionBoundEvent_returns_false_for_plain_EventHandler()
    {
        EventHandler h = (s, e) => { };
        Assert.False(h.IsSessionBoundEvent());
    }

    [Fact]
    public void IsSessionBoundEvent_returns_false_for_EventHandler_of_EventArgs()
    {
        EventHandler<EventArgs> h = (s, e) => { };
        Assert.False(h.IsSessionBoundEvent());
    }

    [Fact]
    public void IsSessionBoundEvent_returns_true_for_EventHandler_of_SessionEventArgs()
    {
        EventHandler<SessionEventArgs> h = (s, e) => { };
        Assert.True(h.IsSessionBoundEvent());
    }

    [Fact]
    public void IsSessionBoundEvent_returns_true_for_EventHandler_of_SessionEventArgs_subclass()
    {
        EventHandler<MySessionEventArgs> h = (s, e) => { };
        Assert.True(h.IsSessionBoundEvent());
    }

    [Fact]
    public void IsSessionBoundEvent_returns_false_for_non_session_delegate()
    {
        Action<int> a = x => { };
        Assert.False(a.IsSessionBoundEvent());
    }

    [Fact]
    public void IsSessionBoundEvent_returns_true_for_custom_delegate_with_session_second_param()
    {
        CustomDelegateWithSession d = (s, e) => { };
        Assert.True(d.IsSessionBoundEvent());
    }

    [Fact]
    public void IsSessionBoundEvent_returns_true_for_custom_delegate_with_session_in_any_position()
    {
        CustomDelegateWithSessionInFirstPosition d = (e, x) => { };
        Assert.True(d.IsSessionBoundEvent());
    }

    [Fact]
    public void IsSessionBoundEvent_returns_false_for_custom_delegate_without_session()
    {
        CustomDelegateWithoutSession d = (s, e) => { };
        Assert.False(d.IsSessionBoundEvent());
    }

    // --- WithAutoSessionFilter ---

    [Fact]
    public void WithAutoSessionFilter_returns_null_for_non_session_event()
    {
        Action<int> a = x => { };
        Assert.Null(a.WithAutoSessionFilter());
    }

    [Fact]
    public void WithAutoSessionFilter_preserves_existing_filter_for_non_session_event()
    {
        EventHandler h = (s, e) => { };
        var explicitFilter = new AllowAllFilter();
        var wrapped = h.AddFilter(explicitFilter);

        var filter = wrapped.WithAutoSessionFilter();

        Assert.Same(explicitFilter, filter);
    }

    [Fact]
    public void WithAutoSessionFilter_adds_auto_session_filter_for_session_bound_event()
    {
        EventHandler<SessionEventArgs> h = (s, e) => { };
        var filter = h.WithAutoSessionFilter();

        Assert.NotNull(filter);
        var sessionFilter = Assert.IsType<SessionEventFilter>(filter);
        Assert.True(sessionFilter.IsAutoAttached);
        Assert.NotNull(sessionFilter.SessionIds);
        Assert.Empty(sessionFilter.SessionIds);
    }

    [Fact]
    public void WithAutoSessionFilter_preserves_explicit_session_filter()
    {
        var explicitId = Guid.NewGuid();
        EventHandler<SessionEventArgs> h = (s, e) => { };
        var wrapped = h.AddFilter(new SessionEventFilter(explicitId));

        var filter = wrapped.WithAutoSessionFilter();

        var sessionFilter = Assert.IsType<SessionEventFilter>(filter);
        Assert.False(sessionFilter.IsAutoAttached);
        Assert.Contains(explicitId, sessionFilter.SessionIds);
    }

    [Fact]
    public void WithAutoSessionFilter_combines_with_existing_non_session_filter()
    {
        EventHandler<SessionEventArgs> h = (s, e) => { };
        var wrapped = h.AddFilter(new AllowAllFilter());

        var filter = wrapped.WithAutoSessionFilter();

        var combined = Assert.IsType<CombinedEventFilter>(filter);
        Assert.Equal(2, combined.EventFilters.Length);
        Assert.Contains(combined.EventFilters, f => f is SessionEventFilter { IsAutoAttached: true });
        Assert.Contains(combined.EventFilters, f => f is AllowAllFilter);
    }

    // --- ResolveAutoSessionFilter ---

    [Fact]
    public void ResolveAutoSessionFilter_replaces_auto_session_filter()
    {
        var sessionId = Guid.NewGuid();
        IEventFilter filter = new SessionEventFilter { IsAutoAttached = true };

        var resolved = filter.ResolveAutoSessionFilter(sessionId);

        var sessionFilter = Assert.IsType<SessionEventFilter>(resolved);
        Assert.False(sessionFilter.IsAutoAttached);
        Assert.Single(sessionFilter.SessionIds);
        Assert.Contains(sessionId, sessionFilter.SessionIds);
    }

    [Fact]
    public void ResolveAutoSessionFilter_preserves_explicit_session_filter()
    {
        var explicitId = Guid.NewGuid();
        var passedId = Guid.NewGuid();
        IEventFilter filter = new SessionEventFilter(explicitId);

        var resolved = filter.ResolveAutoSessionFilter(passedId);

        var sessionFilter = Assert.IsType<SessionEventFilter>(resolved);
        Assert.Contains(explicitId, sessionFilter.SessionIds);
        Assert.DoesNotContain(passedId, sessionFilter.SessionIds);
    }

    [Fact]
    public void ResolveAutoSessionFilter_recurses_into_combined()
    {
        var sessionId = Guid.NewGuid();
        IEventFilter filter = new CombinedEventFilter(
            new AllowAllFilter(),
            new SessionEventFilter { IsAutoAttached = true });

        var resolved = filter.ResolveAutoSessionFilter(sessionId);

        var combined = Assert.IsType<CombinedEventFilter>(resolved);
        Assert.Equal(2, combined.EventFilters.Length);
        Assert.Contains(combined.EventFilters, f => f is SessionEventFilter sf
            && !sf.IsAutoAttached && sf.SessionIds.Contains(sessionId));
    }

    [Fact]
    public void ResolveAutoSessionFilter_returns_null_for_null()
    {
        IEventFilter filter = null;
        Assert.Null(filter.ResolveAutoSessionFilter(Guid.NewGuid()));
    }

    [Fact]
    public void ResolveAutoSessionFilter_leaves_non_auto_filters_untouched()
    {
        var filter = new AllowAllFilter();
        var resolved = filter.ResolveAutoSessionFilter(Guid.NewGuid());
        Assert.Same(filter, resolved);
    }

    private static void ContravariantHandler(object sender, EventArgs e) { }

    [Fact]
    public void IsSessionBoundEvent_returns_true_for_contravariant_handler()
    {
        // method group conversion via contravariance:
        // EventHandler<SessionEventArgs> accepts a method taking EventArgs
        EventHandler<SessionEventArgs> h = ContravariantHandler;

        Assert.True(h.IsSessionBoundEvent());
    }

    [Fact]
    public void WithAutoSessionFilter_attaches_filter_for_contravariant_handler()
    {
        EventHandler<SessionEventArgs> h = ContravariantHandler;

        var filter = h.WithAutoSessionFilter();

        Assert.NotNull(filter);
        var sessionFilter = Assert.IsType<SessionEventFilter>(filter);
        Assert.True(sessionFilter.IsAutoAttached);
    }

    // --- TryGetBoundWrapper ---

    [Fact]
    public void TryGetBoundWrapper_returns_false_for_null()
    {
        Assert.False(EventFilter.TryGetBoundWrapper(null, out var wrapper));
        Assert.Null(wrapper);
    }

    [Fact]
    public void TryGetBoundWrapper_returns_false_for_unbound_delegate()
    {
        Action a = () => { };
        Assert.False(EventFilter.TryGetBoundWrapper(a, out var wrapper));
        Assert.Null(wrapper);
    }

    [Fact]
    public void Bind_and_TryGetBoundWrapper_round_trip()
    {
        Action a = () => { };
        var filter = new SessionEventFilter();
        var wrapper = new TestFilteredEventHandler(filter, a);

        EventFilter.Bind(a, wrapper);

        Assert.True(EventFilter.TryGetBoundWrapper(a, out var retrieved));
        Assert.Same(wrapper, retrieved);
        Assert.Same(filter, retrieved.EventFilter);
    }

    [Fact]
    public void Bind_overwrites_previous_binding()
    {
        Action a = () => { };
        var filter1 = new SessionEventFilter();
        var filter2 = new AllowAllFilter();
        var wrapper1 = new TestFilteredEventHandler(filter1, a);
        var wrapper2 = new TestFilteredEventHandler(filter2, a);

        EventFilter.Bind(a, wrapper1);
        EventFilter.Bind(a, wrapper2);

        Assert.True(EventFilter.TryGetBoundWrapper(a, out var retrieved));
        Assert.Same(wrapper2, retrieved);
        Assert.Same(filter2, retrieved.EventFilter);
    }

    private static bool FilterContainsSessionId(IEventFilter filter, Guid id)
    {
        if (filter is SessionEventFilter sf && sf.SessionIds != null)
            return sf.SessionIds.Contains(id);

        if (filter is CombinedEventFilter cf && cf.EventFilters != null)
            return cf.EventFilters.Any(f => FilterContainsSessionId(f, id));

        return false;
    }

    // --- Chained custom filters ---

    [Fact]
    public void Chained_AddFilter_on_custom_delegate_preserves_all_filters()
    {
        Action<int> a = x => { };
        var f1 = new SessionEventFilter(Guid.NewGuid());
        var f2 = new AllowAllFilter();

        var chained = a.AddFilter(f1).AddFilter(f2);

        var filter = chained.GetFilter();
        Assert.NotNull(filter);
        Assert.True(filter.Contains<SessionEventFilter>());
        Assert.True(filter.Contains<AllowAllFilter>());
    }

    [Fact]
    public void Chained_AddFilter_on_custom_delegate_preserves_inner_handler()
    {
        var called = 0;
        Action<int> a = x => called = x;

        var chained = a.AddFilter(new AllowAllFilter()).AddFilter(new AllowAllFilter());
        chained(42);

        Assert.Equal(42, called);
    }

    [Fact]
    public void GetFilter_for_custom_delegate_returns_combined_chain()
    {
        Action<int> a = x => { };
        var f1 = new SessionEventFilter(Guid.NewGuid());
        var f2 = new AllowAllFilter();

        var chained = a.AddFilter(f1).AddFilter(f2);
        var filter = chained.GetFilter();

        Assert.IsType<CombinedEventFilter>(filter);
        Assert.Equal(2, ((CombinedEventFilter)filter).EventFilters.Length);
    }
}
