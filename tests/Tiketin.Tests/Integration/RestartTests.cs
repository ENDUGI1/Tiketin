using System.Net;
using System.Text.RegularExpressions;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tiketin.Web.Data;

namespace Tiketin.Tests.Integration;

public class RestartTests(TiketinApiFactory factory) : IClassFixture<TiketinApiFactory>
{
    private static readonly WebApplicationFactoryClientOptions Plain =
        new() { AllowAutoRedirect = false, HandleCookies = false };

    [DockerRequiredFact]
    public async Task Open_forms_and_sign_ins_still_work_after_a_restart()
    {
        var before = factory.CreateClient(Plain);
        var form = await before.GetAsync("/auth/login");
        var token = Regex.Match(await form.Content.ReadAsStringAsync(),
            "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        var cookies = Cookies(form);
        var signedIn = await SignInAsync(before, token, cookies);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            (await scope.ServiceProvider.GetRequiredService<AppDbContext>().DataProtectionKeys.CountAsync())
                .Should().BePositive("keys on the disk would not survive a new container");
        }

        // A second host on the same database stands in for the restarted one.
        await using var restarted = factory.WithWebHostBuilder(_ => { });
        var after = restarted.CreateClient(Plain);

        var page = new HttpRequestMessage(HttpMethod.Get, "/tickets");
        page.Headers.Add("Cookie", Cookies(signedIn));
        (await after.SendAsync(page)).StatusCode.Should().Be(HttpStatusCode.OK);

        await SignInAsync(after, token, cookies);
    }

    private static async Task<HttpResponseMessage> SignInAsync(HttpClient client, string token, string cookies)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/auth/login")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["Input.Email"] = "andini.puspitasari@tiketin.local",
                ["Input.Password"] = "Tiketin123!",
                ["__RequestVerificationToken"] = token
            })
        };
        request.Headers.Add("Cookie", cookies);
        var response = await client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        return response;
    }

    private static string Cookies(HttpResponseMessage response)
        => string.Join("; ", response.Headers.GetValues("Set-Cookie").Select(c => c.Split(';')[0]));
}
