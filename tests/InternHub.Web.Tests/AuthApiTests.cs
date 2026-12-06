using System.Net;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using InternHub.Web.Shell.Authentication;
using InternHub.Web.Shell.Api;

namespace InternHub.Web.Tests;

public class AuthApiTests
{
    [Fact]
    public async Task Given_LoginRequest_When_Sent_Then_UsesDocumentedEndpointAndContract()
    {
        HttpRequestMessage? captured = null;
        string? capturedBody = null;
        var client = CreateClient(async (request, cancellationToken) =>
        {
            captured = request;
            capturedBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            return JsonResponse(
                HttpStatusCode.OK,
                """
                {"tokenType":"Bearer","accessToken":"opaque-token","expiresIn":3600,"refreshToken":"refresh"}
                """);
        });
        var api = new AuthApi(new HttpResponseReader(client));

        var result = await api.LoginAsync(new LoginRequest("student01@demo.test", "synthetic"));

        result.IsSuccess.Should().BeTrue();
        result.Value!.AccessToken.Should().Be("opaque-token");
        captured!.Method.Should().Be(HttpMethod.Post);
        captured.RequestUri!.AbsolutePath.Should().Be("/api/v1/auth/login");
        captured.Headers.Authorization.Should().BeNull();
        using var requestBody = JsonDocument.Parse(capturedBody!);
        requestBody.RootElement.GetProperty("email").GetString().Should().Be("student01@demo.test");
        requestBody.RootElement.GetProperty("password").GetString().Should().Be("synthetic");
    }

    [Fact]
    public async Task Given_RegistrationCreatedResponse_When_Sent_Then_Requires201()
    {
        var client = CreateClient((_, _) => Task.FromResult(JsonResponse(
            HttpStatusCode.Created,
            """
            {"accountId":"2e465fc2-f235-498b-956a-f974d19b55de","studentId":"59d79c80-6a7f-4ad4-9fb9-234423bd215f","email":"registration-example@demo.test","role":"Student"}
            """)));
        var api = new AuthApi(new HttpResponseReader(client));

        var result = await api.RegisterStudentAsync(
            new RegisterStudentRequest("Demo Registration Example", "registration-example@demo.test", "synthetic"));

        result.IsSuccess.Should().BeTrue();
        result.Value!.Role.Should().Be("Student");
    }

    [Fact]
    public async Task Given_RegistrationReturns200_When_Sent_Then_ReportsContractFailure()
    {
        var client = CreateClient((_, _) => Task.FromResult(JsonResponse(
            HttpStatusCode.OK,
            """
            {"accountId":"2e465fc2-f235-498b-956a-f974d19b55de","studentId":"59d79c80-6a7f-4ad4-9fb9-234423bd215f","email":"registration-example@demo.test","role":"Student"}
            """)));
        var api = new AuthApi(new HttpResponseReader(client));

        var result = await api.RegisterStudentAsync(
            new RegisterStudentRequest("Demo Registration Example", "registration-example@demo.test", "synthetic"));

        result.IsSuccess.Should().BeFalse();
        result.Error!.Type.Should().Be(ApiErrorType.Contract);
    }

    [Fact]
    public async Task Given_CurrentUserRequest_When_Sent_Then_UsesProtectedMeEndpoint()
    {
        HttpRequestMessage? captured = null;
        var client = CreateClient((request, _) =>
        {
            captured = request;
            return Task.FromResult(JsonResponse(
                HttpStatusCode.OK,
                """
                {"accountId":"17070001-0000-4000-8000-000000000001","role":"Student","studentId":"17070002-0000-4000-8000-000000000001","fullName":"Demo Student 01","email":"student01@demo.test"}
                """));
        });
        var api = new AuthApi(new HttpResponseReader(client));

        var result = await api.GetCurrentUserAsync();

        result.IsSuccess.Should().BeTrue();
        result.Value!.StudentId.Should().Be(Guid.Parse("17070002-0000-4000-8000-000000000001"));
        captured!.Method.Should().Be(HttpMethod.Get);
        captured.RequestUri!.AbsolutePath.Should().Be("/api/v1/auth/me");
    }

    private static HttpClient CreateClient(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) =>
        new(new DelegateHandler(send))
        {
            BaseAddress = new Uri("https://internhub.test/api/v1/")
        };

    private static HttpResponseMessage JsonResponse(HttpStatusCode status, string json) =>
        new(status)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

    private sealed class DelegateHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) :
        HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            send(request, cancellationToken);
    }
}
