using Bunit;
using FluentAssertions;
using InternHub.Web.Shared.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace InternHub.Web.Tests;

public sealed class SharedDataComponentTests
{
    [Fact]
    public void GivenDataTableLoading_WhenRendered_ThenShowsAccessibleBusyStateInsteadOfRows()
    {
        using var context = new BunitContext();

        var component = context.Render<DataTable<SampleRow>>(parameters => parameters
            .Add(parameter => parameter.Items, [new SampleRow("Ada", "Student")])
            .Add(parameter => parameter.Loading, true)
            .Add(parameter => parameter.LoadingMessage, "Loading students..."));

        component.Find("[aria-busy='true']").Should().NotBeNull();
        component.Find("[role='status']").GetAttribute("aria-live").Should().Be("polite");
        component.Find("[role='status']").TextContent.Should().Contain("Loading students...");
        component.FindAll("table").Should().BeEmpty();
    }

    [Fact]
    public void GivenDataTableWithoutRows_WhenRendered_ThenShowsEmptyState()
    {
        using var context = new BunitContext();

        var component = context.Render<DataTable<SampleRow>>(parameters => parameters
            .Add(parameter => parameter.EmptyMessage, "No students found."));

        component.Find("[role='status']").TextContent.Should().Contain("No students found.");
        component.FindAll("table").Should().BeEmpty();
    }

    [Fact]
    public void GivenDataTableRowsAndActions_WhenRendered_ThenShowsTypedCellsAndAccessibleResponsiveRegion()
    {
        using var context = new BunitContext();

        var component = context.Render<DataTable<SampleRow>>(parameters => parameters
            .Add(parameter => parameter.Items, [new SampleRow("Ada Lovelace", "Student")])
            .Add(parameter => parameter.TableLabel, "Student results")
            .Add(parameter => parameter.HeaderTemplate, RenderHeader)
            .Add(parameter => parameter.RowTemplate, RenderRow)
            .Add(parameter => parameter.ActionsTemplate, RenderActions));

        var region = component.Find("[role='region']");
        region.GetAttribute("aria-label").Should().Be("Student results");
        region.GetAttribute("tabindex").Should().Be("0");

        component.Find("table th[scope='col']").TextContent.Should().Be("Name");
        component.Find("tbody td").TextContent.Should().Be("Ada Lovelace");
        component.Find("table th[scope='col']:last-child").TextContent.Should().Be("Actions");
        component.Find("tbody button").TextContent.Should().Be("View Ada Lovelace");
    }

    [Fact]
    public void GivenFilterBarWithClearCallback_WhenClearClicked_ThenInvokesCallbackAndRendersFeatureControls()
    {
        using var context = new BunitContext();
        var clearCount = 0;
        var component = context.Render<FilterBar>(parameters => parameters
            .Add(parameter => parameter.AriaLabel, "Offer filters")
            .Add(parameter => parameter.OnClear, () => clearCount++)
            .Add(parameter => parameter.ChildContent, RenderFilterControls));

        component.Find("section").GetAttribute("aria-label").Should().Be("Offer filters");
        component.Find("input").GetAttribute("aria-label").Should().Be("Location");
        component.Find("button").Click();

        component.Find("button").TextContent.Should().Be("Clear filters");
        clearCount.Should().Be(1);
    }

    [Fact]
    public void GivenTabsWithOptionalCounts_WhenRendered_ThenExposesSelectedStateAndOnlyProvidedCounts()
    {
        using var context = new BunitContext();
        var tabs = new[]
        {
            new TabDefinition("All", "all", 14),
            new TabDefinition("Saved", "saved")
        };

        var component = context.Render<Tabs>(parameters => parameters
            .Add(parameter => parameter.Items, tabs)
            .Add(parameter => parameter.SelectedValue, "all")
            .Add(parameter => parameter.AriaLabel, "Offer categories"));

        var tablist = component.Find("[role='tablist']");
        tablist.GetAttribute("aria-label").Should().Be("Offer categories");
        var renderedTabs = component.FindAll("[role='tab']");
        renderedTabs.Should().HaveCount(2);
        renderedTabs[0].GetAttribute("aria-selected").Should().Be("true");
        renderedTabs[0].GetAttribute("tabindex").Should().Be("0");
        renderedTabs[0].TextContent.Should().Contain("14");
        renderedTabs[1].GetAttribute("aria-selected").Should().Be("false");
        renderedTabs[1].GetAttribute("tabindex").Should().Be("-1");
        renderedTabs[1].TextContent.Should().NotContain("0");
    }

    [Fact]
    public void GivenTabs_WhenClickedOrArrowKeyPressed_ThenRaisesSelectionCallbackAndMovesFocus()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var selectedValues = new List<string>();
        var component = context.Render<Tabs>(parameters => parameters
            .Add(parameter => parameter.Items,
            [
                new TabDefinition("All", "all"),
                new TabDefinition("Saved", "saved"),
                new TabDefinition("Applied", "applied")
            ])
            .Add(parameter => parameter.SelectedValue, "all")
            .Add(parameter => parameter.SelectedValueChanged, value => selectedValues.Add(value)));

        component.FindAll("[role='tab']")[1].Click();
        component.FindAll("[role='tab']")[0].TriggerEvent(
            "onkeydown",
            new KeyboardEventArgs { Key = "ArrowRight" });

        selectedValues.Should().Equal("saved", "saved");
    }

    [Fact]
    public void GivenPagerOnMiddlePage_WhenNavigationClicked_ThenRaisesCorrectPageCallbacks()
    {
        using var context = new BunitContext();
        var requestedPages = new List<int>();
        var component = context.Render<Pager>(parameters => parameters
            .Add(parameter => parameter.Page, 2)
            .Add(parameter => parameter.PageSize, 5)
            .Add(parameter => parameter.TotalCount, 12)
            .Add(parameter => parameter.PageChanged, page => requestedPages.Add(page)));

        component.Find(".pager__summary").TextContent.Should().Be("Showing 6–10 of 12");
        component.Find("[aria-label='Previous page']").HasAttribute("disabled").Should().BeFalse();
        component.Find("[aria-label='Next page']").HasAttribute("disabled").Should().BeFalse();

        component.Find("[aria-label='Next page']").Click();
        component.Find("[aria-label='Previous page']").Click();

        requestedPages.Should().Equal(3, 1);
    }

    [Fact]
    public void GivenPagerWithZeroResults_WhenRendered_ThenShowsEmptyRangeAndDisablesNavigation()
    {
        using var context = new BunitContext();

        var component = context.Render<Pager>();

        component.Find(".pager__summary").TextContent.Should().Be("Showing 0–0 of 0");
        component.Find(".pager__page").TextContent.Should().Be("0 of 0");
        component.Find("[aria-label='Previous page']").HasAttribute("disabled").Should().BeTrue();
        component.Find("[aria-label='Next page']").HasAttribute("disabled").Should().BeTrue();
    }

    [Fact]
    public void GivenPagerOnLastPage_WhenRendered_ThenShowsActualFinalRangeAndDisablesNext()
    {
        using var context = new BunitContext();

        var component = context.Render<Pager>(parameters => parameters
            .Add(parameter => parameter.Page, 3)
            .Add(parameter => parameter.PageSize, 5)
            .Add(parameter => parameter.TotalCount, 12));

        component.Find(".pager__summary").TextContent.Should().Be("Showing 11–12 of 12");
        component.Find("[aria-label='Previous page']").HasAttribute("disabled").Should().BeFalse();
        component.Find("[aria-label='Next page']").HasAttribute("disabled").Should().BeTrue();
        component.FindAll(".pager__size option").Select(option => option.GetAttribute("value"))
            .Should().Equal("5", "10", "20", "50");
    }

    [Fact]
    public void GivenPagerPageSizeChanged_WhenNotOnFirstPage_ThenRequestsNewSizeAndResetsPage()
    {
        using var context = new BunitContext();
        var requestedPageSizes = new List<int>();
        var requestedPages = new List<int>();
        var component = context.Render<Pager>(parameters => parameters
            .Add(parameter => parameter.Page, 3)
            .Add(parameter => parameter.PageSize, 5)
            .Add(parameter => parameter.TotalCount, 24)
            .Add(parameter => parameter.PageSizeChanged, size => requestedPageSizes.Add(size))
            .Add(parameter => parameter.PageChanged, page => requestedPages.Add(page)));

        component.Find("select").Change("10");

        requestedPageSizes.Should().ContainSingle().Which.Should().Be(10);
        requestedPages.Should().ContainSingle().Which.Should().Be(1);
    }

    private static RenderFragment RenderHeader => builder =>
    {
        builder.OpenElement(0, "th");
        builder.AddAttribute(1, "scope", "col");
        builder.AddContent(2, "Name");
        builder.CloseElement();
    };

    private static RenderFragment RenderFilterControls => builder =>
    {
        builder.OpenElement(0, "label");
        builder.AddContent(1, "Location");
        builder.OpenElement(2, "input");
        builder.AddAttribute(3, "aria-label", "Location");
        builder.CloseElement();
        builder.CloseElement();
    };

    private static RenderFragment<SampleRow> RenderRow => row => builder =>
    {
        builder.OpenElement(0, "td");
        builder.AddContent(1, row.Name);
        builder.CloseElement();
    };

    private static RenderFragment<SampleRow> RenderActions => row => builder =>
    {
        builder.OpenElement(0, "button");
        builder.AddAttribute(1, "type", "button");
        builder.AddContent(2, $"View {row.Name}");
        builder.CloseElement();
    };

    private sealed record SampleRow(string Name, string Role);
}
