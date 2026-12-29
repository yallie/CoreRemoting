using System;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Runtime.Serialization;
using System.Threading.Tasks;
using CoreRemoting.RemoteDelegates;
using CoreRemoting.RemoteDelegates.EventFilters;
using CoreRemoting.Tests.Tools;
using CoreRemoting.Threading;
using CoreRemoting.Toolbox;
using Xunit;

namespace CoreRemoting.Tests;

public partial class RpcTests
{
    private const string EventFilterServiceName = "TestService_Singleton_Service";

    static RpcTests()
    {
        EventFilterRegistry.Register<DenyAllEventFilter>();
        EventFilterRegistry.Register<AllowAllEventFilter>();
        EventFilterRegistry.Register<ThrowingEventFilter>();
    }

    // used by callback-filter tests; Action<string> callbacks have one parameter,
    // so SessionEventFilter (which requires two) cannot be used as deny-all
    public class DenyAllEventFilter : IEventFilter
    {
        public bool AllowInvocation(params object[] parameters) => false;
    }

    public class AllowAllEventFilter : IEventFilter
    {
        public bool AllowInvocation(params object[] parameters) => true;
    }

    public class ThrowingEventFilter : IEventFilter
    {
        public bool AllowInvocation(params object[] parameters) =>
            throw new InvalidOperationException("filter threw");
    }

    private class UnregisteredFilter : IEventFilter
    {
        public bool AllowInvocation(params object[] parameters) => true;
    }

    [Fact]
    [SuppressMessage("Usage", "xUnit1030:Do not call ConfigureAwait in test method", Justification = "<Pending>")]
    public async Task Subscribe_with_SessionEventFilter_stores_filter_on_server()
    {
        using var ctx = ValidationSyncContext.Install();
        using var client = CreateConnectedClient();

        var proxy = client.CreateProxy<ITestService>(EventFilterServiceName);
        var hub = _serverFixture.Server.ServiceRegistry
            .GetServiceRegistration(EventFilterServiceName).EventHub;

        var filter = new SessionEventFilter(Guid.NewGuid());
        EventHandler<HeavyweightObjectSimulator> handler = (s, e) => { };

        proxy.HeavyEvent += handler.AddFilter(filter, filterLocally: false);

        await WaitUntilAsync(
            () => hub.GetHandlerCount(nameof(ITestService.HeavyEvent)) == 1,
            timeout: TimeSpan.FromSeconds(20)).ConfigureAwait(false);

        var filters = hub.GetFilters(nameof(ITestService.HeavyEvent));
        Assert.Single(filters);
        Assert.NotNull(filters[0]);
        Assert.IsType<SessionEventFilter>(filters[0]);
    }

    [Fact]
    [SuppressMessage("Usage", "xUnit1030:Do not call ConfigureAwait in test method", Justification = "<Pending>")]
    public async Task Subscribe_without_filter_stores_null_filter()
    {
        using var ctx = ValidationSyncContext.Install();
        using var client = CreateConnectedClient();

        var proxy = client.CreateProxy<ITestService>(EventFilterServiceName);
        var hub = _serverFixture.Server.ServiceRegistry
            .GetServiceRegistration(EventFilterServiceName).EventHub;

        EventHandler<HeavyweightObjectSimulator> handler = (s, e) => { };
        proxy.HeavyEvent += handler;

        await WaitUntilAsync(
            () => hub.GetHandlerCount(nameof(ITestService.HeavyEvent)) == 1,
            timeout: TimeSpan.FromSeconds(20)).ConfigureAwait(false);

        var filters = hub.GetFilters(nameof(ITestService.HeavyEvent));
        Assert.Single(filters);
        Assert.Null(filters[0]);
    }

    [Fact]
    [SuppressMessage("Usage", "xUnit1030:Do not call ConfigureAwait in test method", Justification = "<Pending>")]
    public async Task Filter_that_passes_delivers_event_to_client()
    {
        using var ctx = ValidationSyncContext.Install();
        using var client = CreateConnectedClient();

        var proxy = client.CreateProxy<ITestService>(EventFilterServiceName);
        var hub = _serverFixture.Server.ServiceRegistry
            .GetServiceRegistration(EventFilterServiceName).EventHub;

        var count = new AsyncCounter();
        // empty sessions -> matches everything (session filter short-circuits to true)
        var filter = new SessionEventFilter();
        EventHandler<HeavyweightObjectSimulator> handler = (s, e) => count++;

        proxy.HeavyEvent += handler.AddFilter(filter, filterLocally: false);

        await WaitUntilAsync(
            () => hub.GetHandlerCount(nameof(ITestService.HeavyEvent)) == 1,
            timeout: TimeSpan.FromSeconds(20)).ConfigureAwait(false);

        proxy.FireHeavyEvents(0);

        await count.WaitForValue(1).Timeout(5).ConfigureAwait(false);
        Assert.Equal(1, count.Value);

        CheckServerErrorCount();
    }

    [Fact]
    [SuppressMessage("Usage", "xUnit1030:Do not call ConfigureAwait in test method", Justification = "<Pending>")]
    public async Task Filter_that_denies_does_not_deliver_event()
    {
        using var ctx = ValidationSyncContext.Install();
        using var client = CreateConnectedClient();

        var proxy = client.CreateProxy<ITestService>(EventFilterServiceName);
        var hub = _serverFixture.Server.ServiceRegistry
            .GetServiceRegistration(EventFilterServiceName).EventHub;

        var count = new AsyncCounter();
        // non-matching session id -> filter denies everything
        var filter = new SessionEventFilter(Guid.NewGuid());
        EventHandler<HeavyweightObjectSimulator> handler = (s, e) => count++;

        proxy.HeavyEvent += handler.AddFilter(filter, filterLocally: false);

        await WaitUntilAsync(
            () => hub.GetHandlerCount(nameof(ITestService.HeavyEvent)) == 1,
            timeout: TimeSpan.FromSeconds(20)).ConfigureAwait(false);

        proxy.FireHeavyEvents(0);

        // the server-side filter check runs synchronously inside FireHeavyEvents,
        // so after the RPC returns the invoke cannot be sent for this subscription
        Assert.Equal(0, count.Value);

        CheckServerErrorCount();
    }

    [Fact]
    [SuppressMessage("Usage", "xUnit1030:Do not call ConfigureAwait in test method", Justification = "<Pending>")]
    public async Task CombinedEventFilter_denies_when_one_filter_denies()
    {
        using var ctx = ValidationSyncContext.Install();
        using var client = CreateConnectedClient();

        var proxy = client.CreateProxy<ITestService>(EventFilterServiceName);
        var hub = _serverFixture.Server.ServiceRegistry
            .GetServiceRegistration(EventFilterServiceName).EventHub;

        var count = new AsyncCounter();
        var filter = new CombinedEventFilter(
            new SessionEventFilter(),          // passes
            new SessionEventFilter(Guid.NewGuid())); // denies
        EventHandler<HeavyweightObjectSimulator> handler = (s, e) => count++;

        proxy.HeavyEvent += handler.AddFilter(filter, filterLocally: false);

        await WaitUntilAsync(
            () => hub.GetHandlerCount(nameof(ITestService.HeavyEvent)) == 1,
            timeout: TimeSpan.FromSeconds(20)).ConfigureAwait(false);

        proxy.FireHeavyEvents(0);

        Assert.Equal(0, count.Value);

        CheckServerErrorCount();
    }

    [Fact]
    [SuppressMessage("Usage", "xUnit1030:Do not call ConfigureAwait in test method", Justification = "<Pending>")]
    public async Task Two_wrappers_on_same_handler_with_different_filters_stored_separately()
    {
        using var ctx = ValidationSyncContext.Install();
        using var client = CreateConnectedClient();

        var proxy = client.CreateProxy<ITestService>(EventFilterServiceName);
        var hub = _serverFixture.Server.ServiceRegistry
            .GetServiceRegistration(EventFilterServiceName).EventHub;

        EventHandler<HeavyweightObjectSimulator> handler = (s, e) => { };
        var filterA = new SessionEventFilter();
        var filterB = new SessionEventFilter(Guid.NewGuid());

        proxy.HeavyEvent += handler.AddFilter(filterA, filterLocally: false);
        proxy.HeavyEvent += handler.AddFilter(filterB, filterLocally: false);

        await WaitUntilAsync(
            () => hub.GetHandlerCount(nameof(ITestService.HeavyEvent)) == 2,
            timeout: TimeSpan.FromSeconds(20)).ConfigureAwait(false);

        var filters = hub.GetFilters(nameof(ITestService.HeavyEvent));
        Assert.Equal(2, filters.Length);
        Assert.Contains(filters, f => f is SessionEventFilter sf && sf.SessionIds.Length == 0);
        Assert.Contains(filters, f => f is SessionEventFilter sf && sf.SessionIds.Length == 1);
    }

    [Fact]
    [SuppressMessage("Usage", "xUnit1030:Do not call ConfigureAwait in test method", Justification = "<Pending>")]
    public async Task ShutdownProxy_cleans_up_filtered_subscription()
    {
        using var ctx = ValidationSyncContext.Install();
        using var client = CreateConnectedClient();

        var proxy = client.CreateProxy<ITestService>(EventFilterServiceName);
        var hub = _serverFixture.Server.ServiceRegistry
            .GetServiceRegistration(EventFilterServiceName).EventHub;

        var filter = new SessionEventFilter(Guid.NewGuid());
        EventHandler<HeavyweightObjectSimulator> handler = (s, e) => { };

        proxy.HeavyEvent += handler.AddFilter(filter, filterLocally: false);

        await WaitUntilAsync(
            () => hub.GetHandlerCount(nameof(ITestService.HeavyEvent)) == 1,
            timeout: TimeSpan.FromSeconds(20)).ConfigureAwait(false);

        client.ShutdownProxy(proxy);

        await WaitUntilAsync(
            () => hub.GetHandlerCount(nameof(ITestService.HeavyEvent)) == 0,
            timeout: TimeSpan.FromSeconds(20)).ConfigureAwait(false);
    }

    [Fact]
    [SuppressMessage("Usage", "xUnit1030:Do not call ConfigureAwait in test method", Justification = "<Pending>")]
    public async Task Custom_delegate_with_filter_stores_filter_on_server()
    {
        using var ctx = ValidationSyncContext.Install();
        using var client = CreateConnectedClient();

        var proxy = client.CreateProxy<ITestService>(EventFilterServiceName);
        var hub = _serverFixture.Server.ServiceRegistry
            .GetServiceRegistration(EventFilterServiceName).EventHub;

        ServerEventHandler handler = s => { };
        var filter = new SessionEventFilter(); // empty -> matches everything
        proxy.CustomDelegateEvent += handler.AddFilter(filter, filterLocally: false);

        await WaitUntilAsync(
            () => hub.GetHandlerCount(nameof(ITestService.CustomDelegateEvent)) == 1,
            timeout: TimeSpan.FromSeconds(20)).ConfigureAwait(false);

        var filters = hub.GetFilters(nameof(ITestService.CustomDelegateEvent));
        Assert.Single(filters);
        Assert.NotNull(filters[0]);
        Assert.IsType<SessionEventFilter>(filters[0]);
    }

    [Fact]
    [SuppressMessage("Usage", "xUnit1030:Do not call ConfigureAwait in test method", Justification = "<Pending>")]
    public async Task SessionEventArgs_events_delivered_only_to_initiating_session_via_SessionEventFilter()
    {
        using var ctx = ValidationSyncContext.Install();

        using var client1 = CreateConnectedClient();
        using var client2 = CreateConnectedClient();

        var proxy1 = client1.CreateProxy<ITestService>(EventFilterServiceName);
        var proxy2 = client2.CreateProxy<ITestService>(EventFilterServiceName);

        var hub = _serverFixture.Server.ServiceRegistry
            .GetServiceRegistration(EventFilterServiceName).EventHub;

        var count1 = new AsyncCounter();
        var count2 = new AsyncCounter();

        // both clients subscribe without explicit filters: the framework is expected
        // to attach a SessionEventFilter automatically, because the event is typed
        // as EventHandler<SessionEventArgs>
        proxy1.SessionEvent += (s, e) => count1++;
        proxy2.SessionEvent += (s, e) => count2++;

        await WaitUntilAsync(
            () => hub.GetHandlerCount(nameof(ITestService.SessionEvent)) == 2,
            timeout: TimeSpan.FromSeconds(20)).ConfigureAwait(false);

        // client 1 fires — only client 1 should receive
        proxy1.FireSessionEvent();
        await count1.WaitForValue(1).Timeout(5).ConfigureAwait(false);
        Assert.Equal(1, count1.Value);
        Assert.False(await count2.WaitForValue(1).Expire(0.5).ConfigureAwait(false));

        // client 2 fires — only client 2 should receive
        proxy2.FireSessionEvent();
        await count2.WaitForValue(1).Timeout(5).ConfigureAwait(false);
        Assert.Equal(1, count2.Value);
        Assert.False(await count1.WaitForValue(2).Expire(0.5).ConfigureAwait(false));
        Assert.Equal(1, count1.Value);

        CheckServerErrorCount();
    }

    [Fact]
    [SuppressMessage("Usage", "xUnit1030:Do not call ConfigureAwait in test method", Justification = "<Pending>")]
    public async Task Callback_with_deny_filter_and_filterLocally_false_is_not_invoked()
    {
        using var ctx = ValidationSyncContext.Install();
        using var client = CreateConnectedClient();

        var proxy = client.CreateProxy<ITestService>(EventFilterServiceName);

        var count = new AsyncCounter();
        Action<string> callback = s => count++;

        // filterLocally=false: only server-side filtering can stop the invocation;
        // the filter is extracted on the client (MapDelegateArgument) and sent with the
        // subscription, but currently ProcessRpcMessage drops it for non-event-accessor
        // methods, so the callback is still invoked
        proxy.TestMethodWithDelegateArg(
            callback.AddFilter(new DenyAllEventFilter(), filterLocally: false));

        var invoked = await count.WaitForValue(1).Expire(1).ConfigureAwait(false);
        Assert.False(invoked);
        Assert.Equal(0, count.Value);

        CheckServerErrorCount();
    }

    [Fact]
    [SuppressMessage("Usage", "xUnit1030:Do not call ConfigureAwait in test method", Justification = "<Pending>")]
    public async Task Callback_with_allow_filter_and_filterLocally_false_is_invoked()
    {
        using var ctx = ValidationSyncContext.Install();
        using var client = CreateConnectedClient();

        var proxy = client.CreateProxy<ITestService>(EventFilterServiceName);

        var count = new AsyncCounter();
        Action<string> callback = s => count++;

        // filterLocally=false: server-side check must allow the invocation
        proxy.TestMethodWithDelegateArg(
            callback.AddFilter(new AllowAllEventFilter(), filterLocally: false));

        await count.WaitForValue(1).Timeout(5).ConfigureAwait(false);
        Assert.Equal(1, count.Value);

        CheckServerErrorCount();
    }

    [Fact]
    [SuppressMessage("Usage", "xUnit1030:Do not call ConfigureAwait in test method", Justification = "<Pending>")]
    public async Task Callback_with_session_bound_args_auto_attached_filter_isolates_by_session()
    {
        using var ctx = ValidationSyncContext.Install();
        using var client = CreateConnectedClient();

        var proxy = client.CreateProxy<ITestService>(EventFilterServiceName);

        var count = new AsyncCounter();
        EventHandler<SessionEventArgs> callback = (_, args) => count++;

        // no explicit filter: auto-attach adds SessionEventFilter placeholder
        // because the callback parameter is SessionEventArgs
        var differentSessionId = Guid.NewGuid();
        Assert.NotEqual(client.SessionId, differentSessionId);

        proxy.TestMethodWithSessionDelegateArg(callback, differentSessionId);

        // expected: callback NOT invoked — auto-attached SessionEventFilter should resolve
        // to SessionEventFilter(client's session) and reject args from a different session
        //
        // actual: placeholder IsAutoAttached returns true (never resolved for callbacks),
        // callback is invoked
        var invoked = await count.WaitForValue(1).Expire(1).ConfigureAwait(false);
        Assert.False(invoked);
        Assert.Equal(0, count.Value);

        CheckServerErrorCount();
    }

    [Fact]
    [SuppressMessage("Usage", "xUnit1030:Do not call ConfigureAwait in test method", Justification = "<Pending>")]
    public async Task Throwing_filter_does_not_prevent_other_subscribers_from_receiving_event()
    {
        using var ctx = ValidationSyncContext.Install();
        using var client1 = CreateConnectedClient();
        using var client2 = CreateConnectedClient();

        var proxy1 = client1.CreateProxy<ITestService>(EventFilterServiceName);
        var proxy2 = client2.CreateProxy<ITestService>(EventFilterServiceName);
        var hub = _serverFixture.Server.ServiceRegistry
            .GetServiceRegistration(EventFilterServiceName).EventHub;

        var count1 = new AsyncCounter();
        var count2 = new AsyncCounter();

        EventHandler<HeavyweightObjectSimulator> h1 = (s, e) => count1++;
        EventHandler<HeavyweightObjectSimulator> h2 = (s, e) => count2++;

        proxy1.HeavyEvent += h1.AddFilter(new ThrowingEventFilter(), filterLocally: false);
        proxy2.HeavyEvent += h2.AddFilter(new AllowAllEventFilter(), filterLocally: false);

        await WaitUntilAsync(
            () => hub.GetHandlerCount(nameof(ITestService.HeavyEvent)) == 2,
            TimeSpan.FromSeconds(20)).ConfigureAwait(false);

        // save server error state so this test doesn't pollute ServerErrorCount for other tests
        var savedCount = _serverFixture.ServerErrorCount;
        var savedError = _serverFixture.LastServerError;

        try
        {
            // FireHeavyEvents must complete (no exception) and reach client2
            proxy1.FireHeavyEvents(0);

            await count2.WaitForValue(1).Timeout(5).ConfigureAwait(false);
            Assert.Equal(1, count2.Value);
            Assert.Equal(0, count1.Value);

            // the throwing filter should have triggered OnError on the server
            Assert.True(_serverFixture.ServerErrorCount > savedCount);
        }
        finally
        {
            _serverFixture.ServerErrorCount = savedCount;
            _serverFixture.LastServerError = savedError;
        }
    }

    [Fact]
    [SuppressMessage("Usage", "xUnit1030:Do not call ConfigureAwait in test method", Justification = "<Pending>")]
    public void Throwing_filter_in_callback_does_not_propagate_to_service()
    {
        using var ctx = ValidationSyncContext.Install();
        using var client = CreateConnectedClient();

        var proxy = client.CreateProxy<ITestService>(EventFilterServiceName);

        var count = new AsyncCounter();
        Action<string> callback = s => count++;

        var savedCount = _serverFixture.ServerErrorCount;
        var savedError = _serverFixture.LastServerError;

        try
        {
            // filterLocally=false: server-side check runs in the callback proxy closure;
            // AllowInvocationSafe catches the throw and treats it as deny
            var ex = Record.Exception(() =>
                proxy.TestMethodWithDelegateArg(
                    callback.AddFilter(new ThrowingEventFilter(), filterLocally: false)));

            // the service must not see the exception from the filter
            Assert.Null(ex);

            // the callback must not be invoked (fail closed)
            Assert.Equal(0, count.Value);

            // the throwing filter should have triggered OnError on the server
            Assert.True(_serverFixture.ServerErrorCount > savedCount);
        }
        finally
        {
            _serverFixture.ServerErrorCount = savedCount;
            _serverFixture.LastServerError = savedError;
        }

        CheckServerErrorCount();
    }

    private sealed class ContravariantTarget
    {
        public readonly AsyncCounter Counter = new();
        public void OnEvent(object sender, EventArgs e) => Counter.Increment();
    }

    [Fact]
    [SuppressMessage("Usage", "xUnit1030:Do not call ConfigureAwait in test method", Justification = "<Pending>")]
    public async Task Contravariant_session_handler_gets_auto_session_filter()
    {
        using var ctx = ValidationSyncContext.Install();
        using var client1 = CreateConnectedClient();
        using var client2 = CreateConnectedClient();

        var proxy1 = client1.CreateProxy<ITestService>(EventFilterServiceName);
        var proxy2 = client2.CreateProxy<ITestService>(EventFilterServiceName);
        var hub = _serverFixture.Server.ServiceRegistry
            .GetServiceRegistration(EventFilterServiceName).EventHub;

        var target1 = new ContravariantTarget();
        var target2 = new ContravariantTarget();

        // contravariant method group: (object, EventArgs) assigned to EventHandler<SessionEventArgs>
        EventHandler<SessionEventArgs> h1 = target1.OnEvent;
        EventHandler<SessionEventArgs> h2 = target2.OnEvent;

        proxy1.SessionEvent += h1;
        proxy2.SessionEvent += h2;

        await WaitUntilAsync(
            () => hub.GetHandlerCount(nameof(ITestService.SessionEvent)) == 2,
            TimeSpan.FromSeconds(20)).ConfigureAwait(false);

        // client1 fires — only client1 receives
        proxy1.FireSessionEvent();
        await target1.Counter.WaitForValue(1).Timeout(5).ConfigureAwait(false);
        Assert.False(await target2.Counter.WaitForValue(1).Expire(0.5).ConfigureAwait(false));

        // client2 fires — only client2 receives
        proxy2.FireSessionEvent();
        await target2.Counter.WaitForValue(1).Timeout(5).ConfigureAwait(false);
        Assert.False(await target1.Counter.WaitForValue(2).Expire(0.5).ConfigureAwait(false));
        Assert.Equal(1, target1.Counter.Value);

        CheckServerErrorCount();
    }

    [Fact]
    [SuppressMessage("Usage", "xUnit1030:Do not call ConfigureAwait in test method", Justification = "<Pending>")]
    public async Task Unregistered_filter_throws_on_subscribe_without_polluting_state()
    {
        using var ctx = ValidationSyncContext.Install();
        using var client = CreateConnectedClient();

        var proxy = client.CreateProxy<ITestService>(EventFilterServiceName);
        var hub = _serverFixture.Server.ServiceRegistry
            .GetServiceRegistration(EventFilterServiceName).EventHub;

        EventHandler<HeavyweightObjectSimulator> handler = (s, e) => { };

        Assert.Throws<SerializationException>(() =>
            proxy.HeavyEvent += handler.AddFilter(new UnregisteredFilter(), filterLocally: false));

        // no subscription reached the server
        Assert.Equal(0, hub.GetHandlerCount(nameof(ITestService.HeavyEvent)));

        // client-side registry must not have the phantom entry either;
        // a subsequent valid subscription with the same handler works and fires once
        var count = new AsyncCounter();
        EventHandler<HeavyweightObjectSimulator> handler2 = (s, e) => count++;
        proxy.HeavyEvent += handler2.AddFilter(new AllowAllEventFilter(), filterLocally: false);

        await WaitUntilAsync(
            () => hub.GetHandlerCount(nameof(ITestService.HeavyEvent)) == 1,
            TimeSpan.FromSeconds(20)).ConfigureAwait(false);

        proxy.FireHeavyEvents(0);
        await count.WaitForValue(1).Timeout(5).ConfigureAwait(false);
        Assert.Equal(1, count.Value);

        // no double-fire
        Assert.False(await count.WaitForValue(2).Expire(0.5).ConfigureAwait(false));
        Assert.Equal(1, count.Value);

        CheckServerErrorCount();
    }

    [Fact]
    public void Unregistered_filter_inside_combined_filter_throws()
    {
        var filter = new AllowAllEventFilter()
            .Combine(new UnregisteredFilter());

        Assert.Throws<SerializationException>(filter.EnsureRegistered);
    }

    [Fact]
    public void Registered_filter_passes_EnsureRegistered()
    {
        var filter = new AllowAllEventFilter()
            .Combine(new SessionEventFilter());

        filter.EnsureRegistered(); // doesn't throw
    }

    [Fact]
    [SuppressMessage("Usage", "xUnit1030:Do not call ConfigureAwait in test method", Justification = "<Pending>")]
    public async Task Chained_custom_delegate_filters_both_reach_server()
    {
        using var ctx = ValidationSyncContext.Install();
        using var client = CreateConnectedClient();

        var proxy = client.CreateProxy<ITestService>(EventFilterServiceName);
        var hub = _serverFixture.Server.ServiceRegistry
            .GetServiceRegistration(EventFilterServiceName).EventHub;

        ServerEventHandler handler = s => { };
        var f1 = new SessionEventFilter(Guid.NewGuid());
        var f2 = new AllowAllEventFilter();

        proxy.CustomDelegateEvent += handler.AddFilter(f1).AddFilter(f2);

        await WaitUntilAsync(
            () => hub.GetHandlerCount(nameof(ITestService.CustomDelegateEvent)) == 1,
            TimeSpan.FromSeconds(20)).ConfigureAwait(false);

        var filter = hub.GetFilters(nameof(ITestService.CustomDelegateEvent)).Single();
        Assert.NotNull(filter);
        Assert.True(filter.Contains<SessionEventFilter>());
        Assert.True(filter.Contains<AllowAllEventFilter>());
    }
}