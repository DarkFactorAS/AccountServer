using AccountServer.Provider;
using Microsoft.AspNetCore.Http;
using NSubstitute;

namespace AccountServer.Tests;

internal class FakeSession : ISession
{
    private readonly Dictionary<string, byte[]> _store = new();
    public bool IsAvailable => true;
    public string Id { get; } = Guid.NewGuid().ToString();
    public IEnumerable<string> Keys => _store.Keys;
    public void Clear() => _store.Clear();
    public Task CommitAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task LoadAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public void Remove(string key) => _store.Remove(key);
    public void Set(string key, byte[] value) => _store[key] = value;
    public bool TryGetValue(string key, out byte[] value) => _store.TryGetValue(key, out value!);
}

internal class FakeSessionFeature : Microsoft.AspNetCore.Http.Features.ISessionFeature
{
    public ISession Session { get; set; } = new FakeSession();
}

public class AccountSessionProviderTests
{
    private static AccountSessionProvider Create()
    {
        var context = new DefaultHttpContext();
        context.Features.Set<Microsoft.AspNetCore.Http.Features.ISessionFeature>(new FakeSessionFeature());
        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns(context);
        return new AccountSessionProvider(accessor);
    }

    [Fact]
    public void AccountId_RoundTrips()
    {
        var s = Create();
        s.SetAccountId(42);
        Assert.Equal(42u, s.GetAccountId());
    }

    [Fact]
    public void AccountId_Unset_IsZero()
    {
        Assert.Equal(0u, Create().GetAccountId());
    }

    [Fact]
    public void CodeAndToken_RoundTrip()
    {
        var s = Create();
        s.SetAccountCode("1234");
        s.SetAccountToken("tok");
        Assert.Equal("1234", s.GetAccountCode());
        Assert.Equal("tok", s.GetAccountToken());
    }

    [Fact]
    public void RemoveSession_ClearsValues()
    {
        var s = Create();
        s.SetAccountId(5);
        s.SetAccountCode("c");
        s.SetAccountToken("t");
        s.RemoveSession();
        Assert.Equal(0u, s.GetAccountId());
        Assert.Null(s.GetAccountCode());
        Assert.Null(s.GetAccountToken());
    }
}
