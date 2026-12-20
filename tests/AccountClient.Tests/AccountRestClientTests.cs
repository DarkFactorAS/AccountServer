using AccountClientModule.RestClient;
using AccountCommon.SharedModel;
using DFCommonLib.HttpApi;
using DFCommonLib.HttpApi.OAuth2;
using DFCommonLib.Utils;
using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json.Linq;

namespace AccountClient.Tests;

public class TestableAccountRestClient : AccountRestClient
{
    public string Host() => GetHostname();
    public string Module() => GetModule();
}

/// <summary>
/// Tests that reconfigure the process-wide DFServices provider must share this collection,
/// so xUnit never runs them in parallel with each other.
/// </summary>
[CollectionDefinition(DFServicesCollection.Name, DisableParallelization = true)]
public class DFServicesCollection
{
    public const string Name = "DFServices";
}

[Collection(DFServicesCollection.Name)]
public class AccountRestClientTests : IClassFixture<FakeAccountServer>
{
    private readonly FakeAccountServer _server;

    public AccountRestClientTests(FakeAccountServer server)
    {
        _server = server;
        _server.Requests.Clear();
        // Same setup as AccountWeb WebAuthentication.AddAccountServerClient, plus the logger the base client needs.
        var services = new ServiceCollection();
        DFServices.Create(services);
        new DFServices(services).SetupLogger();
        services.AddHttpContextAccessor();
        services.AddDistributedMemoryCache();
        services.AddSession();
        AccountClientModule.Client.AccountClient.SetupService(services);
    }

    private AccountRestClient CreateClient()
    {
        var c = new AccountRestClient();
        c.SetEndpoint(_server.Url);
        c.SetAuthClient(new OAuth2ClientData { ClientId = "cid", ClientSecret = "secret", Scope = "scope" });
        return c;
    }

    private RecordedRequest AssertCall(string method, WebAPIData result, JObject expectedBody)
    {
        Assert.Equal(0, result.errorCode);
        Assert.Equal(method, (string?)JObject.Parse(result.message)["fake"]);

        var requests = _server.Requests.ToList();
        Assert.Equal("/Account/Auth", requests[0].Path);
        Assert.Equal("PUT", requests[0].Method);
        var auth = JObject.Parse(requests[0].Body);
        Assert.Equal("cid", (string?)auth["ClientId"]);
        Assert.Equal("secret", (string?)auth["ClientSecret"]);
        Assert.Equal("scope", (string?)auth["Scope"]);
        Assert.Equal("/Account/Code", requests[1].Path);

        var call = requests.Single(r => r.Path == "/Account/" + method);
        Assert.Equal("PUT", call.Method);
        Assert.Equal("Bearer " + FakeAccountServer.AccessToken, call.Authorization);
        Assert.True(JToken.DeepEquals(expectedBody, JObject.Parse(call.Body)), call.Body);
        return call;
    }

    [Fact]
    public async Task LoginAccount() =>
        AssertCall("LoginAccount", await CreateClient().LoginAccount(new LoginData { username = "u", password = "p" }),
            new JObject { ["username"] = "u", ["password"] = "p" });

    [Fact]
    public async Task LoginAdmin() =>
        AssertCall("LoginAdmin", await CreateClient().LoginAdmin(new LoginData { username = "u", password = "p" }),
            new JObject { ["username"] = "u", ["password"] = "p" });

    [Fact]
    public async Task LoginToken() =>
        AssertCall("LoginToken", await CreateClient().LoginToken(new LoginTokenData { token = "t" }),
            new JObject { ["token"] = "t" });

    [Fact]
    public async Task LoginGameCenter() =>
        AssertCall("LoginGameCenter", await CreateClient().LoginGameCenter(new LoginGameCenterData { username = "u", password = "p", nickname = "n" }),
            new JObject { ["username"] = "u", ["password"] = "p", ["nickname"] = "n" });

    [Fact]
    public async Task CreateAccount() =>
        AssertCall("CreateAccount", await CreateClient().CreateAccount(new CreateAccountData { username = "u", password = "p", nickname = "n", email = "e" }),
            new JObject { ["username"] = "u", ["password"] = "p", ["nickname"] = "n", ["email"] = "e" });

    [Fact]
    public async Task ResetPasswordWithEmail() =>
        AssertCall("ResetPasswordWithEmail", await CreateClient().ResetPasswordWithEmail("a@b.c"),
            new JObject { ["emailAddress"] = "a@b.c" });

    [Fact]
    public async Task ResetPasswordWithCode() =>
        AssertCall("ResetPasswordWithCode", await CreateClient().ResetPasswordWithCode("123", "a@b.c"),
            new JObject { ["code"] = "123", ["emailAddress"] = "a@b.c" });

    [Fact]
    public async Task ResetPasswordWithToken() =>
        AssertCall("ResetPasswordWithToken", await CreateClient().ResetPasswordWithToken("tok", "pw"),
            new JObject { ["token"] = "tok", ["password"] = "pw" });

    [Fact]
    public async Task AdminSearchUsers() =>
        AssertCall("AdminSearchUsers", await CreateClient().AdminSearchUsers(new AdminSearchUsersData { query = "q", flags = 2 }),
            new JObject { ["query"] = "q", ["flags"] = 2 });

    [Fact]
    public async Task AdminGetUser() =>
        AssertCall("AdminGetUser", await CreateClient().AdminGetUser(new AdminGetUserData { id = 5 }),
            new JObject { ["id"] = 5 });

    [Fact]
    public async Task AdminUpdateUser() =>
        AssertCall("AdminUpdateUser", await CreateClient().AdminUpdateUser(new AdminUpdateUserData { id = 5, nickname = "n", email = "e", flags = 1 }),
            new JObject { ["id"] = 5, ["nickname"] = "n", ["email"] = "e", ["flags"] = 1 });

    [Fact]
    public async Task AdminSetPassword() =>
        AssertCall("AdminSetPassword", await CreateClient().AdminSetPassword(new AdminSetPasswordData { id = 5, password = "enc" }),
            new JObject { ["id"] = 5, ["password"] = "enc" });

    [Fact]
    public async Task Authentication_IsReusedForSecondCall()
    {
        var client = CreateClient();
        await client.LoginToken(new LoginTokenData { token = "a" });
        await client.LoginToken(new LoginTokenData { token = "b" });
        Assert.Single(_server.Requests, r => r.Path == "/Account/Auth");
        Assert.Equal(2, _server.Requests.Count(r => r.Path == "/Account/LoginToken"));
    }

    [Fact]
    public void GetHostname_WithEndpoint_ReturnsEndpoint()
    {
        var c = new TestableAccountRestClient();
        c.SetEndpoint("http://example.test:1234");
        Assert.Equal("http://example.test:1234", c.Host());
    }

    [Fact]
    public void GetHostname_NoEndpoint_ReturnsEmpty()
    {
        Assert.Equal("", new TestableAccountRestClient().Host());
    }

    [Fact]
    public void GetModule_ReturnsAccount()
    {
        Assert.Equal("Account", new TestableAccountRestClient().Module());
    }
}
