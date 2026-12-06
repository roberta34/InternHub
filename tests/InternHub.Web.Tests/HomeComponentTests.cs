using Bunit;
using FluentAssertions;
using InternHub.Web.Pages;

namespace InternHub.Web.Tests;

public class HomeComponentTests
{
    [Fact]
    public void Given_HomeComponent_WhenRendered_ThenDisplaysPublicLandingAndAuthenticationLinks()
    {
        using var context = new BunitContext();

        var component = context.Render<Home>();

        component.Find("h1").TextContent.Should().Be("Find your place to begin.");
        component.Find(".public-home__description").TextContent.Should()
            .Contain("InternHub brings students and recruiters together");
        component.Find("nav[aria-label='Get started'] a[href='/sign-in']")
            .TextContent.Trim().Should().Be("Sign in");
        component.Find("nav[aria-label='Get started'] a[href='/register']")
            .TextContent.Trim().Should().Be("Create a student account");
        component.Markup.Should().NotContain("Hello, world!");
        component.Markup.Should().NotContain("Welcome to your new app.");
        component.Markup.Should().NotContain("sample-data/weather.json");
    }
}
