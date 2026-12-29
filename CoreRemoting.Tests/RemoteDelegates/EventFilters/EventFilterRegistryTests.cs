using System;
using System.Linq;
using System.Runtime.Serialization;
using CoreRemoting.RemoteDelegates.EventFilters;
using Xunit;

namespace CoreRemoting.Tests.RemoteDelegates.EventFilters;

public class EventFilterRegistryTests
{
    private class MyCustomFilter : IEventFilter
    {
        public bool AllowInvocation(params object[] parameters) => true;
    }

    private class UnregisteredFilter : IEventFilter
    {
        public bool AllowInvocation(params object[] parameters) => true;
    }

    private class FilterForRegisterNameTest : IEventFilter
    {
        public bool AllowInvocation(params object[] parameters) => true;
    }

    private class FilterForSameTypeDifferentNameTest : IEventFilter
    {
        public bool AllowInvocation(params object[] parameters) => true;
    }

    private class FilterForNameCollisionTest1 : IEventFilter
    {
        public bool AllowInvocation(params object[] parameters) => true;
    }

    private class FilterForNameCollisionTest2 : IEventFilter
    {
        public bool AllowInvocation(params object[] parameters) => true;
    }

    private class FilterForIdempotentTest : IEventFilter
    {
        public bool AllowInvocation(params object[] parameters) => true;
    }

    private class FilterWithoutDefaultCtor : IEventFilter
    {
        public FilterWithoutDefaultCtor(int _) { }
        public bool AllowInvocation(params object[] parameters) => true;
    }

    [Fact]
    public void Built_in_filter_types_are_registered()
    {
        Assert.True(EventFilterRegistry.IsRegistered(typeof(SessionEventFilter)));
        Assert.True(EventFilterRegistry.IsRegistered(typeof(CombinedEventFilter)));
    }

    [Fact]
    public void Register_and_lookup_works()
    {
        EventFilterRegistry.Register<MyCustomFilter>();

        Assert.True(EventFilterRegistry.IsRegistered(typeof(MyCustomFilter)));

        var name = EventFilterRegistry.GetFilterName(typeof(MyCustomFilter));
        Assert.Equal(typeof(MyCustomFilter).FullName, name);

        var resolved = EventFilterRegistry.GetFilterType(name);
        Assert.Equal(typeof(MyCustomFilter), resolved);
    }

    [Fact]
    public void Register_is_idempotent()
    {
        EventFilterRegistry.Register<MyCustomFilter>();
        EventFilterRegistry.Register<MyCustomFilter>();

        var name = EventFilterRegistry.GetFilterName(typeof(MyCustomFilter));
        Assert.Equal(typeof(MyCustomFilter).FullName, name);
    }

    [Fact]
    public void Register_throws_for_non_filter_type()
    {
        Assert.Throws<ArgumentException>(() => EventFilterRegistry.Register(typeof(string)));
    }

    [Fact]
    public void Register_throws_for_abstract_types()
    {
        Assert.Throws<ArgumentException>(() => EventFilterRegistry.Register(typeof(IEventFilter)));
        Assert.Throws<ArgumentException>(() => EventFilterRegistry.Register(typeof(EventFilterBase<string>)));
    }

    [Fact]
    public void Register_throws_for_type_without_parameterless_constructor()
    {
        Assert.Throws<ArgumentException>(() =>
            EventFilterRegistry.Register(typeof(FilterWithoutDefaultCtor)));
    }

    [Fact]
    public void GetType_throws_on_unregistered_type()
    {
        Assert.Throws<SerializationException>(() =>
            EventFilterRegistry.GetFilterType("Some.NonExistent.Type"));
    }

    [Fact]
    public void GetName_throws_on_unregistered_type()
    {
        Assert.False(EventFilterRegistry.IsRegistered(typeof(UnregisteredFilter)));

        Assert.Throws<SerializationException>(() =>
            EventFilterRegistry.GetFilterName(typeof(UnregisteredFilter)));
    }

    [Fact]
    public void GetType_throws_on_null()
    {
        Assert.Throws<ArgumentNullException>(() =>
            EventFilterRegistry.GetFilterType(null));
    }

    [Fact]
    public void GetName_throws_on_null()
    {
        Assert.Throws<ArgumentNullException>(() =>
            EventFilterRegistry.GetFilterName(null));
    }

    [Fact]
    public void IsRegistered_returns_false_for_null()
    {
        Assert.False(EventFilterRegistry.IsRegistered(null));
    }

    [Fact]
    public void GetRegisteredTypes_includes_built_ins()
    {
        var types = EventFilterRegistry.GetRegisteredTypes().ToList();

        Assert.Contains(typeof(SessionEventFilter), types);
        Assert.Contains(typeof(CombinedEventFilter), types);
    }

    [Fact]
    public void Register_with_name_registers_type_under_name()
    {
        EventFilterRegistry.Register<FilterForRegisterNameTest>("my-custom");

        Assert.True(EventFilterRegistry.IsRegistered(typeof(FilterForRegisterNameTest)));
        Assert.Equal("my-custom", EventFilterRegistry.GetFilterName(typeof(FilterForRegisterNameTest)));
        Assert.Equal(typeof(FilterForRegisterNameTest), EventFilterRegistry.GetFilterType("my-custom"));
    }

    [Fact]
    public void Register_same_type_with_different_name_throws()
    {
        EventFilterRegistry.Register<FilterForSameTypeDifferentNameTest>("name-1");

        Assert.Throws<InvalidOperationException>(() =>
            EventFilterRegistry.Register<FilterForSameTypeDifferentNameTest>("name-2"));
    }

    [Fact]
    public void Register_different_type_with_same_name_throws()
    {
        EventFilterRegistry.Register<FilterForNameCollisionTest1>("shared-name");

        Assert.Throws<InvalidOperationException>(() =>
            EventFilterRegistry.Register<FilterForNameCollisionTest2>("shared-name"));
    }

    [Fact]
    public void Register_same_type_same_name_is_idempotent()
    {
        EventFilterRegistry.Register<FilterForIdempotentTest>("idempotent-name");
        EventFilterRegistry.Register<FilterForIdempotentTest>("idempotent-name");

        Assert.Equal("idempotent-name", EventFilterRegistry.GetFilterName(typeof(FilterForIdempotentTest)));
    }

    [Fact]
    public void Built_in_filters_use_short_names()
    {
        Assert.Equal("session", EventFilterRegistry.GetFilterName(typeof(SessionEventFilter)));
        Assert.Equal("combined", EventFilterRegistry.GetFilterName(typeof(CombinedEventFilter)));
    }

    [Fact]
    public void Register_non_filter_type_throws()
    {
        Assert.Throws<ArgumentException>(() =>
            EventFilterRegistry.Register(typeof(string)));
    }
}