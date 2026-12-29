using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.Serialization;
using CoreRemoting.Serialization;
using CoreRemoting.Toolbox;

namespace CoreRemoting.RemoteDelegates.EventFilters;

/// <summary>
/// Helper class for event filters.
/// </summary>
public static class EventFilter
{
    /// <summary>
    /// Maximum allowed depth of nested combined filters.
    /// Prevents stack overflow on cyclic or pathologically deep filter graphs.
    /// </summary>
    internal const int MaxFilterDepth = 32;

    private static string DepthExceededMessage =>
        $"Event filter graph exceeds maximum depth of {MaxFilterDepth}. " +
        "The filter is likely cyclic.";

    /// <summary>
    /// Custom delegate-based filtered event handler bindings.
    /// The wrapper is stored (not just the filter) so the chain of filters can be
    /// walked even when the compiled delegate's Target is a JIT closure.
    /// </summary>
    private static readonly ConditionalWeakTable<Delegate, IFilteredEventHandler> _bindings = new();

    /// <summary>
    /// Combines several event filters into one filter.
    /// </summary>
    public static IEventFilter Combine(this IEventFilter first, params IEventFilter[] others)
    {
        if (others == null || others.Length < 1 || !others.Any(f => f != null))
            return first;

        var sources = Enumerable
            .Repeat(first, 1)
            .Concat(others)
            .Where(f => f != null);

        // flatten nested combined filters so the resulting list is always flat
        var flattened = new List<IEventFilter>();
        foreach (var filter in sources)
        {
            if (filter is CombinedEventFilter combined)
            {
                if (combined.EventFilters != null)
                    flattened.AddRange(combined.EventFilters);
            }
            else
            {
                flattened.Add(filter);
            }
        }

        if (flattened.Count == 0)
            return null;

        if (flattened.Count == 1)
            return flattened[0];

        return new CombinedEventFilter(flattened.ToArray());
    }

    /// <summary>
    /// Extracts the event filter attached to the given delegate, or null if none.
    /// </summary>
    public static IEventFilter GetFilter(this Delegate eventHandler)
    {
        if (eventHandler == null)
            return null;

        if (eventHandler.Target is IFilteredEventHandler targetWrapper)
            return targetWrapper.EventFilter;

        if (TryGetBoundWrapper(eventHandler, out var boundWrapper))
            return boundWrapper.EventFilter;

        return null;
    }

    /// <summary>
    /// Checks whether the filter attached to the given delegate is or contains
    /// an instance of <typeparamref name="TEventFilter"/>.
    /// </summary>
    public static bool Contains<TEventFilter>(this Delegate eventHandler)
        where TEventFilter : IEventFilter
    {
        return eventHandler.GetFilter().Contains<TEventFilter>();
    }

    /// <summary>
    /// Checks whether this filter is or contains an instance of <typeparamref name="TEventFilter"/>.
    /// </summary>
    public static bool Contains<TEventFilter>(this IEventFilter filter)
        where TEventFilter : IEventFilter
    {
        return ContainsInternal<TEventFilter>(filter, 0);
    }

    private static bool ContainsInternal<TEventFilter>(IEventFilter filter, int depth)
        where TEventFilter : IEventFilter
    {
        if (filter == null)
            return false;

        if (depth > MaxFilterDepth)
            throw new SerializationException(DepthExceededMessage);

        if (filter is TEventFilter)
            return true;

        if (filter is CombinedEventFilter combined && combined.EventFilters != null)
        {
            foreach (var inner in combined.EventFilters)
            {
                if (ContainsInternal<TEventFilter>(inner, depth + 1))
                    return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Throws a <see cref="SerializationException"/> if this filter
    /// or any filter nested in a <see cref="CombinedEventFilter"/>
    /// is not registered in <see cref="EventFilterRegistry"/>.
    /// </summary>
    public static void EnsureRegistered(this IEventFilter filter)
    {
        EnsureRegisteredInternal(filter, 0);
    }

    private static void EnsureRegisteredInternal(IEventFilter filter, int depth)
    {
        if (filter == null)
            return;

        if (depth > MaxFilterDepth)
            throw new SerializationException(DepthExceededMessage);

        if (!EventFilterRegistry.IsRegistered(filter.GetType()))
            throw new SerializationException(
                $"Event filter type '{filter.GetType().FullName}' is not registered. " +
                "Call EventFilterRegistry.Register<T>() on both sides.");

        if (filter is CombinedEventFilter combined && combined.EventFilters != null)
        {
            foreach (var inner in combined.EventFilters)
                EnsureRegisteredInternal(inner, depth + 1);
        }
    }

    /// <summary>
    /// Determines whether the given event handler is bound to a session.
    /// Returns true when any parameter type in the delegate's Invoke signature
    /// is assignable to <see cref="SessionEventArgs"/>.
    /// </summary>
    public static bool IsSessionBoundEvent(this Delegate eventHandler)
    {
        if (eventHandler == null)
            return false;

        // check the delegate type's Invoke signature, not the method's parameters:
        // a contravariant handler (e.g. void OnAny(object, EventArgs) assigned to
        // EventHandler<SessionEventArgs>) has EventArgs in Method.GetParameters()
        // but the delegate itself is still session-bound
        var invokeMethod = eventHandler.GetType().GetInvokeMethod();
        var parameters = invokeMethod?.GetParameters();
        if (parameters == null)
            return false;

        foreach (var parameter in parameters)
        {
            if (typeof(SessionEventArgs).IsAssignableFrom(parameter.ParameterType))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Applies an auto-created <see cref="SessionEventFilter"/> for session-bound events,
    /// unless an explicit session filter is already present in the chain.
    /// </summary>
    public static IEventFilter WithAutoSessionFilter(this Delegate eventHandler)
    {
        var filter = eventHandler.GetFilter();

        if (filter.Contains<SessionEventFilter>())
            return filter;

        if (!eventHandler.IsSessionBoundEvent())
            return filter;

        return new SessionEventFilter { IsAutoAttached = true }.Combine(filter);
    }

    /// <summary>
    /// Resolves auto-attached <see cref="SessionEventFilter"/> placeholders against
    /// the given session id. Called on the server side before storing a subscription.
    /// </summary>
    public static IEventFilter ResolveAutoSessionFilter(this IEventFilter filter, Guid sessionId)
    {
        return ResolveAutoSessionFilterInternal(filter, sessionId, 0);
    }

    private static IEventFilter ResolveAutoSessionFilterInternal(
        IEventFilter filter, Guid sessionId, int depth)
    {
        if (filter == null)
            return null;

        if (depth > MaxFilterDepth)
            throw new SerializationException(DepthExceededMessage);

        if (filter is SessionEventFilter { IsAutoAttached: true })
            return new SessionEventFilter(sessionId);

        if (filter is CombinedEventFilter combined && combined.EventFilters != null)
        {
            var resolved = combined.EventFilters
                .Select(f => ResolveAutoSessionFilterInternal(f, sessionId, depth + 1))
                .ToArray();

            return new CombinedEventFilter(resolved);
        }

        return filter;
    }

    /// <summary>
    /// Binds a filtered event handler wrapper to the given delegate instance via a weak table.
    /// </summary>
    internal static void Bind(Delegate handler, IFilteredEventHandler wrapper)
    {
        if (handler == null) throw new ArgumentNullException(nameof(handler));
        if (wrapper == null) throw new ArgumentNullException(nameof(wrapper));

        _bindings.Remove(handler);
        _bindings.Add(handler, wrapper);
    }

    /// <summary>
    /// Tries to get the filtered event handler wrapper bound to the given delegate instance.
    /// </summary>
    internal static bool TryGetBoundWrapper(Delegate handler, out IFilteredEventHandler wrapper)
    {
        if (handler == null)
        {
            wrapper = null;
            return false;
        }

        return _bindings.TryGetValue(handler, out wrapper);
    }

    /// <summary>
    /// Checks if the given filter allows event handler invocation.
    /// </summary>
    /// <param name="filter">Event filter, or null.</param>
    /// <param name="args">Event arguments.</param>
    internal static bool AllowInvocationSafe(this IEventFilter filter, params object[] args)
    {
        if (filter == null)
            return true;

        try
        {
            return filter.AllowInvocation(args);
        }
        catch (Exception ex)
        {
            ex.ReportServerError($"Event filter '{filter.GetType().FullName}' threw in AllowInvocation.");
            return false;
        }
    }
}