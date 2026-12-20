using AccountClientModule.Client;
using AccountWeb.Providers;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace AccountWeb.Tests;

public class WebAuthenticationTests
{
    private static ServiceProvider Build()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAccountWebAuthentication();
        return services.BuildServiceProvider();
    }

    private static CookieAuthenticationOptions CookieOptions(ServiceProvider sp) =>
        sp.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(CookieAuthenticationDefaults.AuthenticationScheme);

    [Fact]
    public void CookieOptions_AreConfigured()
    {
        var o = CookieOptions(Build());
        Assert.Equal(WebAuthentication.CookieName, o.Cookie.Name);
        Assert.True(o.Cookie.HttpOnly);
        Assert.Equal(SameSiteMode.Strict, o.Cookie.SameSite);
        Assert.Equal(CookieSecurePolicy.SameAsRequest, o.Cookie.SecurePolicy);
        Assert.Equal(TimeSpan.FromHours(12), o.ExpireTimeSpan);
        Assert.True(o.SlidingExpiration);
    }

    [Fact]
    public async Task Redirects_BecomeStatusCodes()
    {
        var sp = Build();
        var o = CookieOptions(sp);
        var scheme = new AuthenticationScheme("Cookies", null, typeof(CookieAuthenticationHandler));

        var http = new DefaultHttpContext { RequestServices = sp };
        await o.Events.OnRedirectToLogin(new RedirectContext<CookieAuthenticationOptions>(http, scheme, o, new AuthenticationProperties(), "/login"));
        Assert.Equal(401, http.Response.StatusCode);

        var http2 = new DefaultHttpContext { RequestServices = sp };
        await o.Events.OnRedirectToAccessDenied(new RedirectContext<CookieAuthenticationOptions>(http2, scheme, o, new AuthenticationProperties(), "/denied"));
        Assert.Equal(403, http2.Response.StatusCode);
    }

    [Fact]
    public async Task DefaultAndFallbackPolicies_RequireAdmin()
    {
        var provider = Build().GetRequiredService<IAuthorizationPolicyProvider>();
        var def = await provider.GetDefaultPolicyAsync();
        var fallback = await provider.GetFallbackPolicyAsync();
        Assert.Contains(def.Requirements, r => r is AdminRequirement);
        Assert.NotNull(fallback);
        Assert.Contains(fallback!.Requirements, r => r is AdminRequirement);
    }

    [Fact]
    public void AddAccountServerClient_RegistersServices()
    {
        var services = new ServiceCollection();
        services.AddAccountServerClient();
        Assert.Contains(services, d => d.ServiceType == typeof(IAccountService) && d.ImplementationType == typeof(AccountService));
        Assert.Contains(services, d => d.ServiceType == typeof(IAccountClient));
        Assert.Contains(services, d => d.ServiceType == typeof(IHttpContextAccessor));
        Assert.Contains(services, d => d.ServiceType.Name.Contains("Session"));
    }
}
