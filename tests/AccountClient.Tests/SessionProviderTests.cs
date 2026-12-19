using AccountClientModule.Provider;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using NSubstitute;

namespace AccountClient.Tests;

public class TestSessionProvider : DFSessionProvider
{
    public TestSessionProvider(string key, IHttpContextAccessor? accessor) : base(key, accessor!) { }
    public HttpContext? Ctx() => GetContext();
    public string? GetS(string k) => GetConfigString(k);
    public void SetS(string k, string? v) => SetConfigString(k, v!);
    public int? GetI(string k) => GetConfigInt(k);
    public void SetI(string k, int? v) => SetConfigInt(k, v);
    public void Remove(string k) => RemoveConfig(k);
}

public class SessionProviderTests
{
    private readonly FakeSession _session = new();
    private readonly DefaultHttpContext _context = new();
    private readonly IHttpContextAccessor _accessor = Substitute.For<IHttpContextAccessor>();

    public SessionProviderTests()
    {
        _context.Features.Set<ISessionFeature>(new SessionFeature { Session = _session });
        _accessor.HttpContext.Returns(_context);
    }

    private class SessionFeature : ISessionFeature
    {
        public ISession Session { get; set; } = null!;
    }

    private IHttpContextAccessor NoContextAccessor()
    {
        var a = Substitute.For<IHttpContextAccessor>();
        a.HttpContext.Returns((HttpContext?)null);
        return a;
    }

    // DFSessionProvider
    [Fact]
    public void GetContext_ReturnsContextFromAccessor()
    {
        Assert.Same(_context, new TestSessionProvider("K", _accessor).Ctx());
    }

    [Fact]
    public void GetContext_NullAccessor_ReturnsNull()
    {
        Assert.Null(new TestSessionProvider("K", null).Ctx());
    }

    [Fact]
    public void GetContext_NullHttpContext_ReturnsNull()
    {
        Assert.Null(new TestSessionProvider("K", NoContextAccessor()).Ctx());
    }

    [Fact]
    public void String_SetGetRemove_UsesPrefixedKey()
    {
        var p = new TestSessionProvider("Pfx", _accessor);
        p.SetS("a", "value");
        Assert.True(_session.Store.ContainsKey("Pfx.a"));
        Assert.Equal("value", p.GetS("a"));
        p.Remove("a");
        Assert.Null(p.GetS("a"));
        Assert.Empty(_session.Store);
    }

    [Fact]
    public void String_SetNull_RemovesValue()
    {
        var p = new TestSessionProvider("Pfx", _accessor);
        p.SetS("a", "value");
        p.SetS("a", null);
        Assert.Null(p.GetS("a"));
        Assert.Empty(_session.Store);
    }

    [Fact]
    public void Int_SetGetRemove()
    {
        var p = new TestSessionProvider("Pfx", _accessor);
        Assert.Null(p.GetI("n"));
        p.SetI("n", 42);
        Assert.Equal(42, p.GetI("n"));
        p.Remove("n");
        Assert.Null(p.GetI("n"));
    }

    [Fact]
    public void Int_SetNull_RemovesValue()
    {
        var p = new TestSessionProvider("Pfx", _accessor);
        p.SetI("n", 1);
        p.SetI("n", null);
        Assert.Null(p.GetI("n"));
        Assert.Empty(_session.Store);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NoContext_OperationsDoNothing(bool nullAccessor)
    {
        var p = new TestSessionProvider("Pfx", nullAccessor ? null : NoContextAccessor());
        p.SetS("a", "v");
        p.SetS("a", null);
        p.SetI("n", 1);
        p.SetI("n", null);
        p.Remove("a");
        Assert.Null(p.GetS("a"));
        Assert.Null(p.GetI("n"));
        Assert.Empty(_session.Store);
    }

    // AccountSessionProvider
    [Fact]
    public void Account_TokenAndEmail_RoundTrip()
    {
        var p = new AccountSessionProvider(_accessor);
        Assert.Null(p.GetToken());
        Assert.Null(p.GetEmail());
        p.SetToken("tok");
        p.SetEmail("a@b.c");
        Assert.Equal("tok", p.GetToken());
        Assert.Equal("a@b.c", p.GetEmail());
        Assert.Equal("tok", System.Text.Encoding.UTF8.GetString(_session.Store["AccountSessionProvider.Token"]));
    }

    [Fact]
    public void Account_SetNull_RemovesValues()
    {
        var p = new AccountSessionProvider(_accessor);
        p.SetToken("tok");
        p.SetEmail("e");
        p.SetToken(null!);
        p.SetEmail(null!);
        Assert.Null(p.GetToken());
        Assert.Null(p.GetEmail());
    }

    [Fact]
    public void Account_RemoveSession_ClearsTokenAndEmail()
    {
        var p = new AccountSessionProvider(_accessor);
        p.SetToken("tok");
        p.SetEmail("e");
        p.RemoveSession();
        Assert.Null(p.GetToken());
        Assert.Null(p.GetEmail());
        Assert.Empty(_session.Store);
    }

    [Fact]
    public void Account_NoContext_ReturnsNullAndDoesNothing()
    {
        var p = new AccountSessionProvider(NoContextAccessor());
        p.SetToken("t");
        p.SetEmail("e");
        p.RemoveSession();
        Assert.Null(p.GetToken());
        Assert.Null(p.GetEmail());
    }
}
