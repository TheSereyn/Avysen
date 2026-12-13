using Avysen.Core.Pages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace Avysen.EndToEnd.Tests;

/// <summary>Renaming a page in its title field, in a real browser. The page tree has its own tests.</summary>
public class PageTreeTests
{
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
}
