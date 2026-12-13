using Microsoft.Playwright;

namespace Avysen.EndToEnd.Tests;

/// <summary>The Menu component (#191) in a real browser: its keys, where it is put, and how it closes.</summary>
public class MenuTests
{
    [Test]
    [Arguments("Enter")]
    [Arguments("Space")]
    [Arguments("ArrowDown")]
    public async Task Enter_Space_or_Down_opens_the_menu_on_its_first_item(string key)
    {
        await using var host = await OpenAsync();
        await Button(host, "top-menu").FocusAsync();

        await host.Page.Keyboard.PressAsync(key);

        await Assertions.Expect(Button(host, "top-menu")).ToHaveAttributeAsync("aria-expanded", "true");
        await Assertions.Expect(Items(host)).ToHaveCountAsync(3);
        await Assertions.Expect(Items(host).First).ToBeFocusedAsync();
        await Assertions.Expect(Menu(host)).ToBeVisibleAsync();
        await Assert.That(await host.Violations.ListAsync()).IsEmpty();
    }

    [Test]
    public async Task Up_opens_the_menu_on_its_last_item()
    {
        await using var host = await OpenAsync();
        await Button(host, "top-menu").FocusAsync();

        await host.Page.Keyboard.PressAsync("ArrowUp");

        await Assertions.Expect(Items(host).Last).ToBeFocusedAsync();
    }

    [Test]
    public async Task Arrows_Home_and_End_move_between_items_and_a_disabled_one_is_reached_but_not_chosen()
    {
        await using var host = await OpenAsync();
        await Button(host, "top-menu").FocusAsync();
        await host.Page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(Items(host).First).ToBeFocusedAsync();

        await host.Page.Keyboard.PressAsync("ArrowDown");
        await Assertions.Expect(Items(host).Nth(1)).ToBeFocusedAsync();
        await host.Page.Keyboard.PressAsync("Enter");
        // Nothing was chosen, and the menu is still open with its item focused.
        await Assertions.Expect(Chosen(host)).ToHaveTextAsync("");
        await Assertions.Expect(Items(host).Nth(1)).ToBeFocusedAsync();

        await host.Page.Keyboard.PressAsync("ArrowDown");
        await Assertions.Expect(Items(host).Last).ToBeFocusedAsync();
        await host.Page.Keyboard.PressAsync("ArrowDown");
        await Assertions.Expect(Items(host).First).ToBeFocusedAsync();
        await host.Page.Keyboard.PressAsync("End");
        await Assertions.Expect(Items(host).Last).ToBeFocusedAsync();
        await host.Page.Keyboard.PressAsync("Home");
        await Assertions.Expect(Items(host).First).ToBeFocusedAsync();
    }

    [Test]
    [Arguments("Enter")]
    [Arguments("Space")]
    public async Task Enter_or_Space_chooses_the_item_and_returns_focus_to_the_button(string key)
    {
        await using var host = await OpenAsync();
        await Button(host, "top-menu").FocusAsync();
        await host.Page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(Items(host).First).ToBeFocusedAsync();
        await host.Page.Keyboard.PressAsync("End");
        await Assertions.Expect(Items(host).Last).ToBeFocusedAsync();

        await host.Page.Keyboard.PressAsync(key);

        await Assertions.Expect(Chosen(host)).ToHaveTextAsync("Delete");
        await Assertions.Expect(Menu(host)).ToHaveCountAsync(0);
        await Assertions.Expect(Button(host, "top-menu")).ToBeFocusedAsync();
        await Assertions.Expect(Button(host, "top-menu")).ToHaveAttributeAsync("aria-expanded", "false");
    }

    [Test]
    [Arguments("Escape")]
    [Arguments("Tab")]
    public async Task Escape_or_Tab_closes_the_menu_and_returns_focus_to_the_button(string key)
    {
        await using var host = await OpenAsync();
        await Button(host, "top-menu").FocusAsync();
        await host.Page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(Items(host).First).ToBeFocusedAsync();

        await host.Page.Keyboard.PressAsync(key);

        await Assertions.Expect(Menu(host)).ToHaveCountAsync(0);
        await Assertions.Expect(Button(host, "top-menu")).ToBeFocusedAsync();
        await Assertions.Expect(Chosen(host)).ToHaveTextAsync("");
    }

    [Test]
    public async Task Clicking_the_button_opens_it_and_clicking_an_item_chooses_it()
    {
        await using var host = await OpenAsync();

        await Button(host, "top-menu").ClickAsync();
        await Menu(host).GetByRole(AriaRole.Menuitem, new() { Name = "Rename" }).ClickAsync();

        await Assertions.Expect(Chosen(host)).ToHaveTextAsync("Rename");
        await Assertions.Expect(Menu(host)).ToHaveCountAsync(0);
        await Assertions.Expect(Button(host, "top-menu")).ToBeFocusedAsync();
    }

    [Test]
    public async Task Clicking_outside_the_menu_closes_it_without_choosing()
    {
        await using var host = await OpenAsync();
        await Button(host, "top-menu").ClickAsync();
        await Assertions.Expect(Menu(host)).ToBeVisibleAsync();

        await host.Page.Mouse.ClickAsync(600, 400);

        await Assertions.Expect(Menu(host)).ToHaveCountAsync(0);
        await Assertions.Expect(Chosen(host)).ToHaveTextAsync("");
    }

    [Test]
    public async Task Clicking_the_button_again_closes_it()
    {
        await using var host = await OpenAsync();
        await Button(host, "top-menu").ClickAsync();
        await Assertions.Expect(Menu(host)).ToBeVisibleAsync();

        // The click lands on what catches clicks outside the menu, which covers the button.
        var button = (await Button(host, "top-menu").BoundingBoxAsync())!;
        await host.Page.Mouse.ClickAsync(button.X + button.Width / 2, button.Y + button.Height / 2);

        await Assertions.Expect(Menu(host)).ToHaveCountAsync(0);
        await Assertions.Expect(Button(host, "top-menu")).ToBeFocusedAsync();
    }

    [Test]
    public async Task The_menu_opens_just_below_its_button()
    {
        await using var host = await OpenAsync();
        var button = await Button(host, "top-menu").BoundingBoxAsync();

        await Button(host, "top-menu").ClickAsync();

        await Assertions.Expect(Menu(host)).ToBeVisibleAsync();
        var menu = (await Menu(host).BoundingBoxAsync())!;
        await Assert.That(menu.Y).IsGreaterThan(button!.Y + button.Height);
        await Assert.That(menu.Y).IsLessThan(button.Y + button.Height + 12);
        await Assert.That(menu.X).IsEqualTo(button.X).Within(1);
    }

    [Test]
    public async Task A_menu_low_in_the_window_opens_above_its_button_and_stays_inside_the_window()
    {
        await using var host = await OpenAsync();
        await host.Page.SetViewportSizeAsync(640, 480);
        await Button(host, "bottom-menu").ScrollIntoViewIfNeededAsync();
        // Against the bottom right corner of the window, whatever is around the button.
        await Button(host, "bottom-menu").EvaluateAsync("element => { element.parentElement.style.position = 'fixed'; element.parentElement.style.right = '4px'; element.parentElement.style.bottom = '4px'; }");
        var button = (await Button(host, "bottom-menu").BoundingBoxAsync())!;

        await Button(host, "bottom-menu").ClickAsync();

        await Assertions.Expect(Menu(host)).ToBeVisibleAsync();
        var menu = (await Menu(host).BoundingBoxAsync())!;
        await Assert.That(menu.Y + menu.Height).IsLessThanOrEqualTo(button.Y);
        await Assert.That(menu.X).IsGreaterThanOrEqualTo(0);
        await Assert.That(menu.X + menu.Width).IsLessThanOrEqualTo(640);
        await Assert.That(menu.Y).IsGreaterThanOrEqualTo(0);
    }

    [Test]
    public async Task A_menu_taller_than_the_window_scrolls_inside_it()
    {
        await using var host = await OpenAsync();
        await host.Page.SetViewportSizeAsync(640, 150);

        await Button(host, "top-menu").ClickAsync();

        await Assertions.Expect(Menu(host)).ToBeVisibleAsync();
        var menu = (await Menu(host).BoundingBoxAsync())!;
        await Assert.That(menu.Y + menu.Height).IsLessThanOrEqualTo(150);
        await Assert.That(await Menu(host).EvaluateAsync<bool>("element => element.scrollHeight > element.clientHeight")).IsTrue();
    }

    [Test]
    public async Task Escape_in_a_menu_in_a_dialog_closes_the_menu_and_not_the_dialog()
    {
        await using var host = await OpenAsync();
        await host.Page.ClickAsync("#open-dialog");
        await Button(host, "dialog-menu").ClickAsync();
        await Assertions.Expect(Menu(host)).ToBeVisibleAsync();

        await host.Page.Keyboard.PressAsync("Escape");

        await Assertions.Expect(Menu(host)).ToHaveCountAsync(0);
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Dialog)).ToBeVisibleAsync();
        await Assertions.Expect(Button(host, "dialog-menu")).ToBeFocusedAsync();
        await host.Page.Keyboard.PressAsync("Escape");
        await Assertions.Expect(host.Page.GetByRole(AriaRole.Dialog)).ToHaveCountAsync(0);
    }

    [Test]
    public async Task In_forced_colours_the_current_item_is_outlined_and_the_menus_edge_and_dividers_show()
    {
        await using var host = await OpenAsync();
        await host.Page.EmulateMediaAsync(new() { ForcedColors = ForcedColors.Active });
        await Button(host, "top-menu").FocusAsync();
        await host.Page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(Items(host).First).ToBeFocusedAsync();

        var item = await Items(host).First.EvaluateAsync<string>("element => getComputedStyle(element).outlineStyle + ' ' + getComputedStyle(element).outlineWidth");
        var edge = await Menu(host).EvaluateAsync<string>("element => getComputedStyle(element).borderTopStyle + ' ' + getComputedStyle(element).borderTopWidth");
        var divider = await Menu(host).Locator("[role=separator]").EvaluateAsync<string>("element => getComputedStyle(element).borderTopStyle");

        await Assert.That(item).IsEqualTo("solid 2px");
        await Assert.That(edge).IsEqualTo("solid 1px");
        await Assert.That(divider).IsEqualTo("solid");
    }

    private static async Task<BrowserHost> OpenAsync()
    {
        var host = await BrowserHost.StartAsync();
        await host.OpenAsync("/test/menu");
        return host;
    }

    private static ILocator Button(BrowserHost host, string id) => host.Page.Locator($"#{id}");

    private static ILocator Menu(BrowserHost host) => host.Page.GetByRole(AriaRole.Menu);

    private static ILocator Items(BrowserHost host) => Menu(host).GetByRole(AriaRole.Menuitem);

    private static ILocator Chosen(BrowserHost host) => host.Page.Locator("#chosen");
}
