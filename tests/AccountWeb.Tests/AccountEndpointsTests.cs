using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AccountCommon.SharedModel;
using AccountWeb.Controllers;
using AccountWeb.Providers;
using Microsoft.AspNetCore.Http;
using NSubstitute;

namespace AccountWeb.Tests;

[Collection(LoggerCollection.Name)]
public class AccountEndpointsTests
{
    private static AdminUserData User(uint id = 1, int loginType = 1, uint flags = 1) => new()
    {
        id = id, username = "u" + id, nickname = "n" + id, email = "e@x.y", flags = flags, logintype = loginType,
        created = new DateTime(2020, 1, 1), lastlogin = new DateTime(2021, 1, 1), numlogins = 3,
    };

    private static async Task<(EndpointHost Host, HttpClient Client)> Start()
    {
        var host = new EndpointHost(TestSettings.Configured("alice"));
        return (host, await host.LoginAsync());
    }

    [Theory]
    [InlineData(1, "DarkFactor")]
    [InlineData(2, "GameCenter")]
    [InlineData(0, "Unknown")]
    public void ToDto_MapsFields(int loginType, string expected)
    {
        var json = JsonSerializer.Serialize(AccountEndpoints.ToDto(User(5, loginType)));
        using var doc = JsonDocument.Parse(json);
        Assert.Equal(expected, doc.RootElement.GetProperty("loginType").GetString());
        Assert.Equal(5, doc.RootElement.GetProperty("id").GetInt32());
        Assert.Equal("u5", doc.RootElement.GetProperty("username").GetString());
        Assert.False(doc.RootElement.TryGetProperty("password", out _));
    }

    [Fact]
    public async Task Search_Ok()
    {
        var (host, client) = await Start();
        await using var _ = host;
        host.Accounts.SearchUsersAsync("bob", 0, Arg.Any<CancellationToken>())
            .Returns(new AccountResult(AccountResultStatus.Ok, Users: [User(1), User(2)]));
        var r = await client.GetAsync("/api/accounts?query=%20bob%20");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal(2, (await r.Content.ReadFromJsonAsync<JsonElement>()).GetArrayLength());
    }

    [Fact]
    public async Task Search_OkWithNullUsers_IsEmptyList()
    {
        var (host, client) = await Start();
        await using var _ = host;
        host.Accounts.SearchUsersAsync(default, default, default).ReturnsForAnyArgs(new AccountResult(AccountResultStatus.Ok));
        var r = await client.GetAsync("/api/accounts?flags=1");
        Assert.Equal(0, (await r.Content.ReadFromJsonAsync<JsonElement>()).GetArrayLength());
    }

    [Fact]
    public async Task Search_Validation()
    {
        var (host, client) = await Start();
        await using var _ = host;
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/accounts?query=" + new string('a', 101))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/api/accounts?flags=16")).StatusCode);
    }

    [Fact]
    public async Task Search_Error_Maps()
    {
        var (host, client) = await Start();
        await using var _ = host;
        host.Accounts.SearchUsersAsync(default, default, default).ReturnsForAnyArgs(new AccountResult(AccountResultStatus.Unavailable));
        Assert.Equal(HttpStatusCode.BadGateway, (await client.GetAsync("/api/accounts")).StatusCode);
    }

    [Fact]
    public async Task Get_OkAndNotFound()
    {
        var (host, client) = await Start();
        await using var _ = host;
        host.Accounts.GetUserAsync(1, Arg.Any<CancellationToken>())
            .Returns(new AccountResult(AccountResultStatus.Ok, User: User(1)));
        host.Accounts.GetUserAsync(2, Arg.Any<CancellationToken>())
            .Returns(new AccountResult(AccountResultStatus.NotFound));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/accounts/1")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/accounts/2")).StatusCode);
    }

    [Fact]
    public async Task Update_Ok_PassesTrimmedValues()
    {
        var (host, client) = await Start();
        await using var _ = host;
        host.Accounts.UpdateUserAsync(1, "Nick", "a@b.c", 2u, Arg.Any<CancellationToken>())
            .Returns(new AccountResult(AccountResultStatus.Ok, User: User(1)));
        var r = await client.PutAsJsonAsync("/api/accounts/1", new { nickname = " Nick ", email = " a@b.c ", flags = 2 });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
    }

    [Theory]
    [InlineData("{\"nickname\":\"\"}")]
    [InlineData("{\"nickname\":\"   \"}")]
    [InlineData("{}")]
    public async Task Update_NicknameRequired(string body)
    {
        var (host, client) = await Start();
        await using var _ = host;
        var r = await client.PutAsync("/api/accounts/1", new StringContent(body, System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    [Fact]
    public async Task Update_Validation_LengthAndFlags()
    {
        var (host, client) = await Start();
        await using var _ = host;
        var long101 = new string('a', 101);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync("/api/accounts/1", new { nickname = long101 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync("/api/accounts/1", new { nickname = "n", email = long101 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync("/api/accounts/1", new { nickname = "n", flags = 64 })).StatusCode);
    }

    [Fact]
    public async Task Update_Error_Maps()
    {
        var (host, client) = await Start();
        await using var _ = host;
        host.Accounts.UpdateUserAsync(default, default!, default, default, default)
            .ReturnsForAnyArgs(new AccountResult(AccountResultStatus.AlreadyExists, Error: "dup"));
        var r = await client.PutAsJsonAsync("/api/accounts/1", new { nickname = "n" });
        Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
    }

    [Fact]
    public async Task SetPassword_OkAndValidation()
    {
        var (host, client) = await Start();
        await using var _ = host;
        host.Accounts.SetPasswordAsync(1, "newpw", Arg.Any<CancellationToken>())
            .Returns(new AccountResult(AccountResultStatus.Ok, User: User(1)));
        Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsJsonAsync("/api/accounts/1/password", new { password = "newpw" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync("/api/accounts/1/password", new { password = "" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync("/api/accounts/1/password", new { password = new string('a', 101) })).StatusCode);
    }

    [Fact]
    public async Task SetPassword_Error_Maps()
    {
        var (host, client) = await Start();
        await using var _ = host;
        host.Accounts.SetPasswordAsync(default, default!, default).ReturnsForAnyArgs(new AccountResult(AccountResultStatus.InvalidInput));
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync("/api/accounts/1/password", new { password = "x" })).StatusCode);
    }

    [Fact]
    public async Task Create_Created()
    {
        var (host, client) = await Start();
        await using var _ = host;
        host.Accounts.CreateAccountAsync("bob", "pw", "Bob", "b@x.y", Arg.Any<CancellationToken>())
            .Returns(new AccountResult(AccountResultStatus.Ok, "Bob", 9));
        var r = await client.PostAsJsonAsync("/api/accounts",
            new { username = " bob ", password = "pw", nickname = " Bob ", email = " b@x.y " });
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        Assert.Equal("/api/accounts/9", r.Headers.Location?.ToString());
    }

    [Theory]
    [InlineData(null, "pw", "n")]
    [InlineData("u", null, "n")]
    [InlineData("u", "pw", " ")]
    public async Task Create_RequiredFields(string? u, string? p, string? n)
    {
        var (host, client) = await Start();
        await using var _ = host;
        var r = await client.PostAsJsonAsync("/api/accounts", new { username = u, password = p, nickname = n });
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    [Fact]
    public async Task Create_TooLongFields()
    {
        var (host, client) = await Start();
        await using var _ = host;
        var l = new string('a', 101);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/accounts", new { username = l, password = "p", nickname = "n" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/accounts", new { username = "u", password = "p", nickname = "n", email = l })).StatusCode);
    }

    [Fact]
    public async Task NonAdmin_Is403_OnAllEndpoints()
    {
        await using var host = new EndpointHost(TestSettings.Configured("alice"));
        var client = await host.LoginAsync();
        host.Settings.AdminUsers.Clear();
        host.Settings.AdminUsers.Add("other");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/accounts", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/accounts/1")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync("/api/accounts/1", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync("/api/accounts/1/password", new { })).StatusCode);
    }

    [Theory]
    [InlineData(AccountResultStatus.InvalidCredentials, null, 401)]
    [InlineData(AccountResultStatus.InvalidCredentials, "custom", 401)]
    [InlineData(AccountResultStatus.InvalidInput, null, 400)]
    [InlineData(AccountResultStatus.InvalidInput, "bad", 400)]
    [InlineData(AccountResultStatus.AlreadyExists, null, 409)]
    [InlineData(AccountResultStatus.AlreadyExists, "dup", 409)]
    [InlineData(AccountResultStatus.Forbidden, null, 403)]
    [InlineData(AccountResultStatus.Forbidden, "no", 403)]
    [InlineData(AccountResultStatus.NotFound, null, 404)]
    [InlineData(AccountResultStatus.NotFound, "gone", 404)]
    [InlineData(AccountResultStatus.NotAllowed, null, 502)]
    [InlineData(AccountResultStatus.NotConfigured, null, 503)]
    [InlineData(AccountResultStatus.Unavailable, null, 502)]
    [InlineData(AccountResultStatus.Ok, null, 502)]
    public void ErrorResult_MapsStatus(AccountResultStatus status, string? error, int expected)
    {
        var result = AccountEndpoints.ErrorResult(new AccountResult(status, Error: error));
        Assert.Equal(expected, ((IStatusCodeHttpResult)result).StatusCode);
    }

    [Fact]
    public async Task Handlers_CanBeCalledDirectly()
    {
        var accounts = Substitute.For<IAccountService>();
        var http = new DefaultHttpContext();
        var r = await AccountEndpoints.UpdateAsync(1, null, accounts, http, default);
        Assert.Equal(400, ((IStatusCodeHttpResult)r).StatusCode);
        var r2 = await AccountEndpoints.SetPasswordAsync(1, null, accounts, http, default);
        Assert.Equal(400, ((IStatusCodeHttpResult)r2).StatusCode);
        var r3 = await AccountEndpoints.CreateAsync(null, accounts, http, default);
        Assert.Equal(400, ((IStatusCodeHttpResult)r3).StatusCode);
    }
}
