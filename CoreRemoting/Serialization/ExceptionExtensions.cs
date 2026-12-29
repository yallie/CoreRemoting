using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using Castle.MicroKernel.ComponentActivator;

namespace CoreRemoting.Serialization;

/// <summary>
/// Extension methods for the exception classes.
/// </summary>
public static class ExceptionExtensions
{
    /// <summary>
    /// Checks whether the exception is serializable.
    /// </summary>
    public static bool IsSerializable(this Exception ex) => ex switch
    {
        null => true,

        AggregateException agg =>
            agg.InnerExceptions.All(ix => ix.IsSerializable()) &&
                agg.InnerException.IsSerializable() &&
#pragma warning disable SYSLIB0050
            agg.GetType().IsSerializable,
#pragma warning restore SYSLIB0050

        // this exception is not deserializable
        ComponentActivatorException => false,

#pragma warning disable SYSLIB0050
        _ => ex.GetType().IsSerializable &&
#pragma warning restore SYSLIB0050
             ex.InnerException.IsSerializable()
    };

    /// <summary>
    /// Converts the non-serializable exception to a serializable copy.
    /// </summary>
    public static Exception ToSerializable(this Exception ex) =>
        ex.IsSerializable() ? ex :
            new SerializableException(ex.GetType().Name, ex.Message,
                ex.InnerException.ToSerializable(), ex.StackTrace)
                    .CopyDataFrom(ex);

    /// <summary>
    /// Copies all exception data slots from the original exception.
    /// </summary>
    /// <typeparam name="TException">Exception type.</typeparam>
    /// <param name="ex">Target exception.</param>
    /// <param name="original">Original exception.</param>
    /// <returns>Modified target exception.</returns>
    public static TException CopyDataFrom<TException>(this TException ex, Exception original)
        where TException : Exception
    {
        if (ex == null || original == null)
            return ex;

        foreach (var key in original.Data.Keys)
            ex.Data[key] = original.Data[key];

        return ex;
    }

    /// <summary>
    /// Skips the uninformative target invocation exceptions.
    /// </summary>
    /// <param name="ex">The exception to process.</param>
    public static Exception SkipTargetInvocationExceptions(this Exception ex)
    {
        while (ex is TargetInvocationException && ex.InnerException != null)
            ex = ex.InnerException;

        return ex;
    }

    /// <summary>
    /// Returns the most inner exception.
    /// </summary>
    public static Exception GetInnermostException(this Exception ex)
    {
        while (ex?.InnerException != null)
            ex = ex.InnerException;

        return ex;
    }

    /// <summary>
    /// Reports the exception as a server error. If the code runs inside an RPC call,
    /// the exception is routed to the owning <see cref="RemotingServer"/>'s
    /// <c>Error</c> event; otherwise it falls back to <see cref="Trace.TraceWarning(string)"/>.
    /// </summary>
    /// <param name="exception">The exception to report.</param>
    /// <param name="message">Optional message for the wrapping <see cref="RemotingException"/>.</param>
    internal static void ReportServerError(this Exception exception, string message = null)
    {
        if (exception == null)
            return;

        var error = message == null
            ? exception
            : new RemotingException(message, innerEx: exception);

        if (RemotingSession.Current?.Server is RemotingServer server)
            server.OnError(error);
        else
            Trace.TraceWarning(error.ToString());
    }
}
