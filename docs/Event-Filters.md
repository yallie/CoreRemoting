## Event Filters

CoreRemoting supports event filters: a client can attach a filter to an event handler when subscribing, and the server checks that filter before dispatching the event. Events that the filter rejects never leave the server, so neither the wire nor the client CPU is wasted on them.

This is useful when a service raises many events but a particular client cares about only a small subset of them:

- **SQL trace events** — a diagnostics service raises one event per executed query; the client wants only queries against a specific table, or only ones slower than 100 ms.
- **Chat private messages** — a broadcast service raises one event per message; the client wants only messages addressed to it.
- **Group messenger hashtags** — a service raises one event per message in every room; the client subscribes only to a few hashtags.
- **Per-session notifications** — a service raises one event per user; the client wants only events bound to its own session.

In all these cases the "is this event relevant to this subscriber?" decision is made **on the server**, before the event is sent. Filtering on the client would be too late — the wire traffic has already been paid for.

### Attaching a filter

Use the `AddFilter` extension method when subscribing to an event:

```C#
// Shared contract
public interface ISqlTraceService
{
    event EventHandler<SqlTraceEventArgs> QueryExecuted;
    void Execute(string sql);
}

// Client
var proxy = client.CreateProxy<ISqlTraceService>();

proxy.QueryExecuted += new EventHandler<SqlTraceEventArgs>(OnQuery)
    .AddFilter(new SqlTableFilter("users"));
```

The filter travels to the server together with the subscription. When the service fires the event, the server asks the filter whether the event is relevant to this subscriber before dispatching it. If the filter says no, no `invoke` message is sent.

A handler can have more than one filter — each `AddFilter` call is chained to the previous one, and **all** filters must pass (logical AND):

```C#
proxy.QueryExecuted += new EventHandler<SqlTraceEventArgs>(OnQuery)
    .AddFilter(new SqlTableFilter("users"))
    .AddFilter(new MinDurationFilter(100));
```

You can also combine filters explicitly before attaching:

```C#
var filter = new SqlTableFilter("users").Combine(new MinDurationFilter(100));
proxy.QueryExecuted += handler.AddFilter(filter);
```

For inline lambda expressions, use `FilteredEventHandler.Create` instead of `AddFilter` — it gives the compiler a target type for the lambda:

```C#
proxy.QueryExecuted += FilteredEventHandler.Create<SqlTraceEventArgs>(
    (s, e) => Console.WriteLine(e.Sql),
    new SqlTableFilter("users"));
```

### Session-bound events

Events whose arguments type derives from `SessionEventArgs` are treated specially. When a handler for such an event is subscribed without an explicit session filter, CoreRemoting automatically attaches a `SessionEventFilter` bound to the current client session:

```C#
// Shared contract
public interface IChatService
{
    event EventHandler<SessionEventArgs> Notification;
    void SendNotification();
}

// Client 1
proxy1.Notification += (s, e) => Console.WriteLine("Client 1 got it");
proxy1.SendNotification();   // Client 1 receives, Client 2 does not

// Client 2
proxy2.Notification += (s, e) => Console.WriteLine("Client 2 got it");
proxy2.SendNotification();   // Client 2 receives, Client 1 does not
```

This works without any explicit filter on the client — the framework detects that the event arguments derive from `SessionEventArgs` and attaches the filter automatically.

The auto-attached filter is a **placeholder**: it does not carry a session id. The server resolves it against the current session id at subscription time, so the subscription remains valid after a reconnect, when the client gets a new session id.

If the client already attached an explicit `SessionEventFilter` (or a filter chain containing one), the automatic attachment does not happen.

### Built-in filters

Two filter types are registered automatically and available out of the box:

- **`SessionEventFilter`** — matches events whose `SessionEventArgs.SessionId` is in the filter's list. Attached automatically for session-bound events (see above). Can also be attached explicitly:
  ```C#
  proxy.Notification += handler.AddFilter(new SessionEventFilter(mySessionId));
  ```
  An empty list of session ids matches any session.

- **`CombinedEventFilter`** — logical AND over a list of filters. Created via `Combine`:
  ```C#
  var filter = new MinDurationFilter(100).Combine(new SqlTableFilter("users"));
  ```
  All combined filters must pass for the event to be dispatched.

### Custom filters

Implement `IEventFilter` directly, or derive from `EventFilterBase<TEventArgs>` to get strongly-typed access to the event arguments:

```C#
using CoreRemoting.RemoteDelegates.EventFilters;

[DataContract]
[Serializable]
public class SqlTableFilter : EventFilterBase<SqlTraceEventArgs>
{
    [DataMember]
    public string TableName { get; set; }

    public SqlTableFilter() { }

    public SqlTableFilter(string tableName) => TableName = tableName;

    protected override bool AllowInvocation(object sender, SqlTraceEventArgs args)
    {
        if (args == null) return false;
        if (string.IsNullOrEmpty(TableName)) return true;
        return args.Sql?.Contains(TableName, StringComparison.OrdinalIgnoreCase) ?? false;
    }
}
```

The `AllowInvocation(object sender, TEventArgs args)` override returns `true` if the event should be dispatched to the subscriber, `false` otherwise. The base class handles type checking and invocation of the typed method.

A filter class should:

- Have a public parameterless constructor (used during deserialization).
- Mark serialized properties with `[DataMember]`.
- Be safe to invoke from any thread — the server checks the filter on the thread that raised the event.

### Registering custom filter types

Because filters are polymorphic on the wire (the client sends a filter instance, the server deserializes it), every custom filter type must be registered on **both sides** before use:

```C#
EventFilterRegistry.Register<SqlTableFilter>();
```

Registration is a one-time operation — typically done at application startup, next to the service registration:

```C#
// Server startup
EventFilterRegistry.Register<SqlTableFilter>();
container.RegisterService<ISqlTraceService, SqlTraceService>(ServiceLifetime.Singleton);

// Client startup
EventFilterRegistry.Register<SqlTableFilter>();
client.Connect();
```

Only registered filter types can be deserialized. An attempt to deserialize an unregistered filter type throws a `SerializationException` with a clear message — this is the allow-list that keeps polymorphic deserialization safe.

The registry uses `Type.FullName` as the wire key by default. Two filter types with the same full name in different assemblies cannot both be registered; if you ever rename a filter type, the old subscriptions will fail to deserialize on the server after the rename.

### Notes and limitations

- **Session filter is not access control.** The filter is chosen by the client and sent to the server as-is; the server does not verify that the client is entitled to the filter it sent. A malicious client can subscribe without a session filter, or with a filter matching another session's id. If events must be isolated between clients for security reasons (not just for traffic optimization), enforce that on the service side — for example, check the caller's identity in the method that raises the event, or do not expose broadcast events to untrusted clients in the first place.
- **Filters are pure predicates.** `AllowInvocation` should not modify the event arguments — the same argument array is shared by all subscriptions for that event, so mutating it from one filter would affect the others.
- **Callback delegates** (client delegates passed as method parameters, see [Events and Callbacks](Events-and-Callbacks)) also support server-side filtering just like event handlers.
- **Generic filter types** (`MyFilter<T>`) are not supported — use non-generic filter types.
