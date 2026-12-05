using FluentAssertions;
using InternHub.Web.Features;
using InternHub.Web.Shell.Api;
using InternHub.Web.Shell.Authentication;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace InternHub.Web.Tests;

public class ApiClientConfigurationTests
{
    [Fact]
    public void Given_RelativeApiConfiguration_When_Resolved_Then_UsesApplicationOrigin()
    {
        // Arrange
        var configuration = CreateConfiguration(new Dictionary<string, string?>
        {
            [ApiClientConfiguration.BaseUrlKey] = "/custom/api",
            [ApiClientConfiguration.UseMocksKey] = "false"
        });

        // Act
        var options = ApiClientConfiguration.Resolve(
            configuration,
            new Uri("https://internhub.test/application/"),
            allowMocks: false);

        // Assert
        options.BaseAddress.Should().Be(new Uri("https://internhub.test/custom/api/"));
        options.UseMocks.Should().BeFalse();
    }

    [Theory]
    [InlineData("/api/v1/", "https://internhub.test/api/v1/")]
    [InlineData("api/v1/", "https://internhub.test/application/api/v1/")]
    public void Given_SameOriginApiPath_When_Resolved_Then_AcceptsAndUsesApplicationOrigin(
        string baseUrl,
        string expectedAddress)
    {
        var configuration = CreateConfiguration(new Dictionary<string, string?>
        {
            [ApiClientConfiguration.BaseUrlKey] = baseUrl
        });

        var options = ApiClientConfiguration.Resolve(
            configuration,
            new Uri("https://internhub.test/application/"),
            allowMocks: false);

        options.BaseAddress.Should().Be(new Uri(expectedAddress));
    }

    [Fact]
    public void Given_NoApiConfiguration_When_Resolved_Then_UsesSameOriginDefault()
    {
        // Arrange
        var configuration = CreateConfiguration([]);

        // Act
        var options = ApiClientConfiguration.Resolve(
            configuration,
            new Uri("https://internhub.test/application/"),
            allowMocks: false);

        // Assert
        options.BaseAddress.Should().Be(new Uri("https://internhub.test/api/v1/"));
        options.UseMocks.Should().BeFalse();
    }

    [Theory]
    [InlineData("https://external.test/api/")]
    [InlineData("//external.test/api/")]
    [InlineData("///external.test/api/")]
    [InlineData("\\\\external.test\\api")]
    [InlineData("/api\\v1/")]
    [InlineData("/api/v1/?token=secret")]
    [InlineData("/api/v1/#section")]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:text/plain,unsafe")]
    [InlineData("https:external.test/api/")]
    [InlineData("api:v1/")]
    public void Given_UnsafeApiBaseUrl_When_Resolved_Then_RejectsConfiguration(string baseUrl)
    {
        // Arrange
        var configuration = CreateConfiguration(new Dictionary<string, string?>
        {
            [ApiClientConfiguration.BaseUrlKey] = baseUrl
        });

        // Act
        var act = () => ApiClientConfiguration.Resolve(
            configuration,
            new Uri("https://internhub.test/"),
            allowMocks: false);

        // Assert
        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Given_MockModeInProduction_When_Resolved_Then_RejectsConfiguration()
    {
        // Arrange
        var configuration = CreateConfiguration(new Dictionary<string, string?>
        {
            [ApiClientConfiguration.UseMocksKey] = "true"
        });

        // Act
        var act = () => ApiClientConfiguration.Resolve(
            configuration,
            new Uri("https://internhub.test/"),
            allowMocks: false);

        // Assert
        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*Development or tests*");
    }

    [Fact]
    public void Given_MockModeInDevelopment_When_Resolved_Then_PreservesMockSetting()
    {
        // Arrange
        var configuration = CreateConfiguration(new Dictionary<string, string?>
        {
            [ApiClientConfiguration.UseMocksKey] = "true"
        });

        // Act
        var options = ApiClientConfiguration.Resolve(
            configuration,
            new Uri("https://internhub.test/"),
            allowMocks: true);

        // Assert
        options.UseMocks.Should().BeTrue();
    }

    [Fact]
    public void Given_InvalidMockSetting_When_Resolved_Then_RejectsConfiguration()
    {
        // Arrange
        var configuration = CreateConfiguration(new Dictionary<string, string?>
        {
            [ApiClientConfiguration.UseMocksKey] = "sometimes"
        });

        // Act
        var act = () => ApiClientConfiguration.Resolve(
            configuration,
            new Uri("https://internhub.test/"),
            allowMocks: true);

        // Assert
        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Given_ApiFeature_When_Registered_Then_ConfiguresClientWithoutBearerToken()
    {
        // Arrange
        var services = new ServiceCollection();
        var options = new ApiClientOptions(
            new Uri("https://internhub.test/api/v1/"),
            UseMocks: false);
        services.AddFrontendFeatures(
            FrontendFeatureRegistry.Create(
                includeDevelopmentRoutes: false,
                options));
        services.AddSingleton<IJSRuntime>(new InMemoryJsRuntime());

        // Act
        using var provider = services.BuildServiceProvider();
        var client = provider.GetRequiredService<HttpClient>();
        var reader = provider.GetRequiredService<HttpResponseReader>();

        // Assert
        client.BaseAddress.Should().Be(options.BaseAddress);
        client.DefaultRequestHeaders.Authorization.Should().BeNull();
        reader.Should().NotBeNull();
    }

    private static IConfiguration CreateConfiguration(
        IEnumerable<KeyValuePair<string, string?>> values) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values)
            .Build();
}
