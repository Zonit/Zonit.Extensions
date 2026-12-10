using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;

namespace Zonit.Extensions.Tests.ValueObjects;

/// <summary>
/// An invalid auth value in a request body is the client's fault: the JSON readers throw
/// <see cref="System.Text.Json.JsonException"/>, which ASP.NET Core answers with a 400, where the
/// constructors' <see cref="ArgumentException"/> used to surface as a 500.
/// </summary>
public class AuthJsonBindingTests
{
    public sealed record GrantRequest(Permission Permission, Role Role, Credential Credential, Identity Owner);

    private static async Task<HttpStatusCode> PostAsync(string json)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();

        await using var app = builder.Build();
        app.MapPost("/grant", (GrantRequest request) => Results.Ok());
        await app.StartAsync();

        using var client = app.GetTestClient();
        using var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");
        using var response = await client.PostAsync("/grant", content);
        return response.StatusCode;
    }

    [Fact]
    public async Task Valid_body_is_accepted()
        => Assert.Equal(HttpStatusCode.OK, await PostAsync(
            """{"permission":"orders.read","role":"admin","credential":"jane@example.com","owner":"8c7d2f0e-4a1b-4c3d-9e8f-0a1b2c3d4e5f"}"""));

    [Theory]
    [InlineData("""{"permission":"Orders Read","role":"admin","credential":"jane@example.com","owner":null}""")]
    [InlineData("""{"permission":"orders.read","role":"-admin","credential":"jane@example.com","owner":null}""")]
    [InlineData("""{"permission":"orders.read","role":"admin","credential":"!!!","owner":null}""")]
    [InlineData("""{"permission":"orders.read","role":"admin","credential":"jane@example.com","owner":"nope"}""")]
    [InlineData("""{"permission":"orders.read","role":"admin","credential":"jane@example.com","owner":{"id":"8c7d2f0e-4a1b-4c3d-9e8f-0a1b2c3d4e5f","name":42}}""")]
    public async Task Invalid_auth_value_is_a_400(string json)
        => Assert.Equal(HttpStatusCode.BadRequest, await PostAsync(json));
}
