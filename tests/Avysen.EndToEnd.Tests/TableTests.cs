using Avysen.Core.Pages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;

namespace Avysen.EndToEnd.Tests;

/// <summary>Simple tables in a document (#145) in a real browser: made from the slash menu and changed by keyboard.</summary>
public class TableTests
{
    [Test]
    public async Task A_table_is_inserted_from_the_slash_menu_and_its_rows_and_columns_change_by_keyboard()
    {
        await using var host = await BrowserHost.StartAsync();
        var pages = host.Services.GetRequiredService<PageService>();
        var page = await pages.CreateAsync("Sowing plan");
        await OpenAsync(host, page);
        var keyboard = host.Page.Keyboard;
        var table = Editor(host).Locator("table");

        await Editor(host).ClickAsync();
        await keyboard.TypeAsync("/table");
        await Assertions.Expect(Menu(host).GetByRole(AriaRole.Option)).ToHaveTextAsync(["Table"]);
        await keyboard.PressAsync("Enter");

        // Three rows of three, the first a header row, with the cursor in its first cell.
        await Assertions.Expect(table.Locator("tr")).ToHaveCountAsync(3);
        await Assertions.Expect(table.Locator("th")).ToHaveCountAsync(3);
        await keyboard.TypeAsync("Crop");
        await Assertions.Expect(table.Locator("th").First).ToHaveTextAsync("Crop");

        await keyboard.PressAsync("Alt+Shift+ArrowDown");
        await Assertions.Expect(table.Locator("tr")).ToHaveCountAsync(4);
        await keyboard.PressAsync("Alt+Shift+ArrowRight");
        await Assertions.Expect(table.Locator("th")).ToHaveCountAsync(4);
        await keyboard.PressAsync("Alt+Shift+ArrowLeft");
        await Assertions.Expect(table.Locator("th")).ToHaveCountAsync(5);
        await Assertions.Expect(table.Locator("th").Nth(1)).ToHaveTextAsync("Crop");

        // Tab moves through the cells, from the header row to the first cell of the next.
        for (var cell = 0; cell < 4; cell++)
        {
            await keyboard.PressAsync("Tab");
        }

        await keyboard.TypeAsync("Beans");
        await keyboard.PressAsync("Alt+Shift+ArrowUp");
        await Assertions.Expect(table.Locator("tr")).ToHaveCountAsync(5);
        await Assertions.Expect(table.Locator("tr").Nth(2)).ToHaveTextAsync("Beans");

        // The row and column with the cursor are the ones removed.
        await keyboard.PressAsync("Alt+Shift+Backspace");
        await Assertions.Expect(table.Locator("tr")).ToHaveCountAsync(4);
        await Assertions.Expect(table).Not.ToContainTextAsync("Beans");
        await keyboard.PressAsync("Alt+Shift+Delete");
        await Assertions.Expect(table.Locator("th")).ToHaveCountAsync(4);
        await Assertions.Expect(table.Locator("th").First).ToHaveTextAsync("Crop");

        await Editor(host).BlurAsync();
        var content = await SavedAsync(pages, page, json => json.Contains("Crop", StringComparison.Ordinal) && !json.Contains("Beans", StringComparison.Ordinal));
        await Assert.That(content.Json).Contains("\"type\":\"tableHeader\"");
        await Assertions.Expect(Status(host)).ToHaveTextAsync("Saved");
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    [Test]
    public async Task In_a_table_the_slash_menu_offers_its_actions_first_with_their_keys()
    {
        await using var host = await BrowserHost.StartAsync();
        var pages = host.Services.GetRequiredService<PageService>();
        var page = await pages.CreateAsync("Seed swap");
        await OpenAsync(host, page);
        var keyboard = host.Page.Keyboard;
        var table = Editor(host).Locator("table");

        await Editor(host).ClickAsync();
        await keyboard.TypeAsync("/table");
        await keyboard.PressAsync("Enter");
        await keyboard.TypeAsync("/");

        var options = Menu(host).GetByRole(AriaRole.Option);
        await Assertions.Expect(options.First).ToHaveTextAsync("Add row below Alt+Shift+↓");
        await Assertions.Expect(Menu(host).GetByRole(AriaRole.Option, new() { Name = "Table", Exact = true })).ToHaveCountAsync(0);

        await keyboard.TypeAsync("column");
        await Assertions.Expect(options).ToHaveTextAsync(["Add column right Alt+Shift+→", "Add column left Alt+Shift+←", "Delete column Alt+Shift+Delete"]);
        await keyboard.PressAsync("Enter");
        await Assertions.Expect(table.Locator("th")).ToHaveCountAsync(4);
        await Assertions.Expect(table).Not.ToContainTextAsync("/column");

        // Without a header row, every row holds plain cells.
        await keyboard.TypeAsync("/header");
        await Assertions.Expect(options).ToHaveTextAsync(["Header row"]);
        await keyboard.PressAsync("Enter");
        await Assertions.Expect(table.Locator("th")).ToHaveCountAsync(0);
        await Assertions.Expect(table.Locator("td")).ToHaveCountAsync(12);

        // In a table, "table" finds the action that removes it rather than a new one.
        await keyboard.TypeAsync("/table");
        await Assertions.Expect(options).ToHaveTextAsync(["Delete table"]);
        await keyboard.PressAsync("Enter");
        await Assertions.Expect(table).ToHaveCountAsync(0);
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    [Test]
    public async Task A_pasted_table_with_merged_or_missing_cells_becomes_a_simple_one()
    {
        await using var host = await BrowserHost.StartAsync();
        var pages = host.Services.GetRequiredService<PageService>();
        var page = await pages.CreateAsync("Harvest");
        await OpenAsync(host, page);

        await Editor(host).ClickAsync();
        await host.Page.EvaluateAsync("""
            () => {
              const data = new DataTransfer();
              data.setData('text/html', '<table><tr><th colspan="2">Week</th></tr>'
                + '<tr><td rowspan="2">Peas</td><td align="right">3 kg</td></tr><tr><td>4 kg</td></tr><tr><td>Leeks</td></tr></table>');
              document.querySelector('.ProseMirror').dispatchEvent(new ClipboardEvent('paste', { clipboardData: data, bubbles: true, cancelable: true }));
            }
            """);

        // Every row ends up with the same number of cells, none spanning more than one.
        var table = Editor(host).Locator("table");
        await Assertions.Expect(table).ToContainTextAsync("Leeks");
        foreach (var row in await table.Locator("tr").AllAsync())
        {
            await Assertions.Expect(row.Locator("td, th")).ToHaveCountAsync(2);
        }

        await Assertions.Expect(table.Locator("[colspan]:not([colspan='1']), [rowspan]:not([rowspan='1'])")).ToHaveCountAsync(0);

        // Alignment is kept, and drawn by the app's styles rather than a style attribute the policy would refuse.
        var aligned = table.Locator("td[data-align='right']");
        await Assertions.Expect(aligned).ToHaveTextAsync("3 kg");
        await Assertions.Expect(aligned).ToHaveCSSAsync("text-align", "right");
        await Assertions.Expect(table.Locator("td[style], th[style]")).ToHaveCountAsync(0);

        // The host accepts what the editor made of it.
        await Editor(host).BlurAsync();
        var content = await SavedAsync(pages, page, json => json.Contains("Leeks", StringComparison.Ordinal));
        await Assert.That(content.Json).Contains("\"align\":\"right\"");
        await Assertions.Expect(Status(host)).ToHaveTextAsync("Saved");
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    [Test]
    public async Task A_wide_table_scrolls_inside_the_page_at_640_by_480()
    {
        await using var host = await BrowserHost.StartAsync();
        await host.Page.SetViewportSizeAsync(640, 480);
        var pages = host.Services.GetRequiredService<PageService>();
        var page = await pages.CreateAsync("Beds");
        await OpenAsync(host, page);
        var keyboard = host.Page.Keyboard;

        await Editor(host).ClickAsync();
        await keyboard.TypeAsync("/table");
        await keyboard.PressAsync("Enter");
        for (var column = 0; column < 7; column++)
        {
            await keyboard.PressAsync("Alt+Shift+ArrowRight");
        }

        var table = Editor(host).Locator("table");
        await Assertions.Expect(table.Locator("th")).ToHaveCountAsync(10);

        // The table's own box scrolls; the page doesn't widen.
        var wrapper = Editor(host).Locator(".tableWrapper");
        await Assert.That(await wrapper.EvaluateAsync<bool>("element => element.scrollWidth > element.clientWidth")).IsTrue();
        await Assert.That(await host.Page.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= document.documentElement.clientWidth")).IsTrue();
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    private static async Task OpenAsync(BrowserHost host, LibraryPage page)
    {
        await host.OpenAsync($"/pages/{page.Id}");
        await host.Page.Locator(".ProseMirror").WaitForAsync();
    }

    /// <summary>Waits for the page's stored content to satisfy a condition, as the save is made after the browser's event.</summary>
    private static async Task<PageContent> SavedAsync(PageService pages, LibraryPage page, Func<string, bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (true)
        {
            var content = await pages.GetContentAsync(page);
            if (condition(content.Json) || DateTime.UtcNow > deadline)
            {
                return content;
            }

            await Task.Delay(50);
        }
    }

    private static ILocator Editor(BrowserHost host) => host.Page.GetByRole(AriaRole.Textbox, new() { Name = "Content" });

    private static ILocator Menu(BrowserHost host) => host.Page.GetByRole(AriaRole.Listbox, new() { Name = "Insert a block" });

    private static ILocator Status(BrowserHost host) => host.Page.Locator(".save-status");
}
