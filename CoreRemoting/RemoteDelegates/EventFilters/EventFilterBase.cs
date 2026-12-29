using System;
using System.Runtime.Serialization;

namespace CoreRemoting.RemoteDelegates.EventFilters;

/// <summary>
/// Base class for strong-typed event filters.
/// </summary>
/// <typeparam name="TEventArgs">Event arguments type.</typeparam>
[DataContract]
[Serializable]
public abstract class EventFilterBase<TEventArgs> : IEventFilter where TEventArgs : class
{
    /// <summary>
    /// Determines whether this filter allows invoking the event handler.
    /// </summary>
    /// <param name="parameters">Event parameters (typically, object sender and EventArgs args).</param>
    /// <returns>
    ///   <c>true</c> if invocation is allowed; otherwise, <c>false</c>.
    /// </returns>
    public virtual bool AllowInvocation(params object[] parameters)
    {
        if (parameters == null)
            throw new ArgumentNullException(nameof(parameters));

        if (parameters.Length != 2)
            throw new InvalidOperationException("event handler should have 2 parameters: object and EventArgs");

        var sender = parameters[0];
        var args = parameters[1] as TEventArgs;
        return AllowInvocation(sender, args);
    }

    /// <summary>
    /// Determines whether this filter allows invoking the event handler.
    /// </summary>
    /// <param name="sender">Event sender (typically null for the events initiated on the server side).</param>
    /// <param name="args">Event arguments.</param>
    /// <returns>
    ///   <c>true</c> if invocation is allowed; otherwise, <c>false</c>.
    /// </returns>
    protected abstract bool AllowInvocation(object sender, TEventArgs args);
}
