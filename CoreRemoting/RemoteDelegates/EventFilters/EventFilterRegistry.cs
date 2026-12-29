using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace CoreRemoting.RemoteDelegates.EventFilters;

/// <summary>
/// Registry of event filter types available for polymorphic serialization.
/// </summary>
public static class EventFilterRegistry
{
    private static readonly ConcurrentDictionary<string, Type> _nameToType = new();
    private static readonly ConcurrentDictionary<Type, string> _typeToName = new();
    private static readonly object _lock = new();

    static EventFilterRegistry()
    {
        // built-in filter types, registered automatically under stable short names;
        // short names decouple the wire format from the namespace and assembly
        // of built-in filters and leave room for user-defined names
        Register<CombinedEventFilter>("combined");
        Register<SessionEventFilter>("session");
    }

    /// <summary>
    /// Registers an event filter type.
    /// </summary>
    /// <typeparam name="T">Event filter type.</typeparam>
    /// <param name="name">Optional wire name; when omitted, <see cref="Type.FullName"/> is used.</param>
    public static void Register<T>(string name = null)
        where T : IEventFilter =>
            Register(typeof(T), name);

    /// <summary>
    /// Registers an event filter type.
    /// </summary>
    /// <param name="type">Event filter type.</param>
    /// <param name="name">Optional wire name; when omitted, <see cref="Type.FullName"/> is used.</param>
    /// <exception cref="ArgumentNullException">If <paramref name="type"/> is null.</exception>
    /// <exception cref="ArgumentException">If <paramref name="type"/> does not implement <see cref="IEventFilter"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// If the type is already registered under a different name,
    /// or the name is already taken by another type.
    /// </exception>
    public static void Register(Type type, string name = null)
    {
        if (type == null)
            throw new ArgumentNullException(nameof(type));

        if (!typeof(IEventFilter).IsAssignableFrom(type))
            throw new ArgumentException(
                $"Type '{type.FullName}' does not implement {nameof(IEventFilter)}.",
                nameof(type));

        if (type.IsAbstract || type.IsInterface)
            throw new ArgumentException(
                $"Type '{type.FullName}' cannot be registered because it is abstract or an interface.",
                nameof(type));

        if (type.GetConstructor(Type.EmptyTypes) == null)
            throw new ArgumentException(
                $"Type '{type.FullName}' must have a public parameterless constructor.",
                nameof(type));

        name ??= type.FullName;
        if (string.IsNullOrEmpty(name))
            throw new InvalidOperationException($"Cannot determine a name for type '{type}'");

        lock (_lock)
        {
            if (_typeToName.TryGetValue(type, out var existingName))
            {
                if (existingName == name)
                    return; // idempotent

                throw new InvalidOperationException(
                    $"Event filter type '{type.FullName}' is already registered under name '{existingName}'.");
            }

            if (_nameToType.TryGetValue(name, out var existingType))
                throw new InvalidOperationException(
                    $"Event filter name '{name}' is already registered for type '{existingType.FullName}'.");

            _nameToType[name] = type;
            _typeToName[type] = name;
        }
    }

    /// <summary>
    /// Resolves an event filter type by its registered name.
    /// </summary>
    /// <param name="name">Filter name.</param>
    /// <returns>The type.</returns>
    /// <exception cref="SerializationException">If the name is not registered.</exception>
    public static Type GetFilterType(string name)
    {
        if (name == null)
            throw new ArgumentNullException(nameof(name));

        if (!_nameToType.TryGetValue(name, out var type))
            throw new SerializationException(
                $"Event filter type '{name}' is not registered. Call EventFilterRegistry.Register<T>() on both sides");

        return type;
    }

    /// <summary>
    /// Gets the registered name of an event filter type.
    /// </summary>
    /// <param name="type">Event filter type.</param>
    /// <returns>The registered name.</returns>
    /// <exception cref="SerializationException">If the type is not registered.</exception>
    public static string GetFilterName(Type type)
    {
        if (type == null)
            throw new ArgumentNullException(nameof(type));

        if (!_typeToName.TryGetValue(type, out var name))
            throw new SerializationException(
                $"Event filter type '{type.FullName}' is not registered");

        return name;
    }

    /// <summary>
    /// Determines whether the specified type is registered.
    /// </summary>
    public static bool IsRegistered<T>()
        where T : IEventFilter =>
            IsRegistered(typeof(T));

    /// <summary>
    /// Determines whether the specified type is registered.
    /// </summary>
    public static bool IsRegistered(Type type)
    {
        if (type == null)
            return false;

        return _typeToName.ContainsKey(type);
    }

    /// <summary>
    /// Gets all registered event filter types.
    /// </summary>
    public static IEnumerable<Type> GetRegisteredTypes() =>
        _typeToName.Keys;
}
