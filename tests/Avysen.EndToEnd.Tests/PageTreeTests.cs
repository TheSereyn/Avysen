using Avysen.Core.Pages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace Avysen.EndToEnd.Tests;

/// <summary>The page tree (#142) in a real browser: dragging pages, and renaming a page in its title field.</summary>
public class PageTreeTests
{
    [Test]
    public async Task Dragging_a_page_onto_another_moves_it_inside_and_back_out()
    {
        await using var host = await BrowserHost.StartAsync();
        var pages = host.Services.GetRequiredService<PageService>();
        var garden = await pages.CreateAsync("Garden");
        var plan = await pages.CreateAsync("Planting plan");
        await host.OpenAsync("/pages");

        await Link(host, "Planting plan").DragToAsync(Link(host, "Garden"));

        await Assertions.Expect(host.Page.Locator(".page-tree ul ul a")).ToHaveTextAsync("Planting plan");
        await Assert.That((await pages.FindAsync(plan.Id))!.ParentId).IsEqualTo(garden.Id);

        // The top-level line shows only once a drag has begun, so this drag is made step by step.
        await Link(host, "Planting plan").HoverAsync();
        await host.Page.Mouse.DownAsync();
        await host.Page.Mouse.MoveAsync(0, 0, new MouseMoveOptions { Steps = 5 });
        await host.Page.Locator(".drop-top").HoverAsync();
        await host.Page.Mouse.UpAsync();

        await Assertions.Expect(host.Page.Locator(".page-tree ul ul a")).ToHaveCountAsync(0);
        await Assert.That((await pages.FindAsync(plan.Id))!.ParentId).IsNull();
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    [Test]
    public async Task Typing_a_new_title_and_pressing_enter_renames_the_page()
    {
        await using var host = await BrowserHost.StartAsync();
        var pages = host.Services.GetRequiredService<PageService>();
        var page = await pages.CreateAsync("Metting notes");
        await host.OpenAsync($"/pages/{page.Id}");

        await host.Page.FillAsync("#page-title", "Meeting notes");
        await host.Page.Keyboard.PressAsync("Enter");

        await Assertions.Expect(host.Page).ToHaveTitleAsync("Meeting notes · Avysen");
        await Assert.That((await pages.FindAsync(page.Id))!.Title).IsEqualTo("Meeting notes");
    }

    private static ILocator Link(BrowserHost host, string title) =>
        host.Page.Locator(".page-tree a", new PageLocatorOptions { HasTextRegex = new($"^{title}$") });
}
