using Avysen.Core.Pages;
using TUnit.Assertions.Enums;

namespace Avysen.Core.Tests.Pages;

public class AreaMembershipTests
{
    private static readonly Guid _home = Guid.CreateVersion7();
    private static readonly Guid _work = Guid.CreateVersion7();

    [Test]
    [Arguments(AreaPageState.None, null, AreaPageState.None)]
    [Arguments(AreaPageState.None, AreaPageKind.Added, AreaPageState.Added)]
    [Arguments(AreaPageState.None, AreaPageKind.Hidden, AreaPageState.None)]
    [Arguments(AreaPageState.Added, null, AreaPageState.Included)]
    [Arguments(AreaPageState.Included, null, AreaPageState.Included)]
    [Arguments(AreaPageState.Included, AreaPageKind.Hidden, AreaPageState.Hidden)]
    [Arguments(AreaPageState.Hidden, null, AreaPageState.InsideHidden)]
    [Arguments(AreaPageState.InsideHidden, null, AreaPageState.InsideHidden)]
    [Arguments(AreaPageState.InsideHidden, AreaPageKind.Hidden, AreaPageState.Hidden)]
    [Arguments(AreaPageState.Hidden, AreaPageKind.Added, AreaPageState.Added)]
    public async Task A_page_takes_its_state_from_its_own_entry_or_else_its_parent(AreaPageState parent, AreaPageKind? entry, AreaPageState expected)
    {
        await Assert.That(AreaMembership.Combine(parent, entry)).IsEqualTo(expected);
    }

    [Test]
    public async Task The_nearest_entry_above_a_page_decides_for_it()
    {
        var house = Page("House");
        var boiler = Page("Boiler", house);
        var manual = Page("Manual", boiler);
        var warranty = Page("Warranty", manual);
        var elsewhere = Page("Elsewhere");
        LibraryPage[] pages = [house, boiler, manual, warranty, elsewhere];

        var states = AreaMembership.StatesIn(pages, [Entry(_home, house, AreaPageKind.Added), Entry(_home, boiler, AreaPageKind.Hidden), Entry(_home, warranty, AreaPageKind.Added)]);

        await Assert.That(states.OrderBy(state => state.Value).Select(state => (state.Key, state.Value))).IsEquivalentTo(
            [(house.Id, AreaPageState.Added), (warranty.Id, AreaPageState.Added), (boiler.Id, AreaPageState.Hidden), (manual.Id, AreaPageState.InsideHidden)],
            CollectionOrdering.Any);
    }

    [Test]
    public async Task A_page_is_in_each_area_a_page_above_it_was_added_to_unless_hidden_there()
    {
        var house = Page("House");
        var boiler = Page("Boiler", house);
        var manual = Page("Manual", boiler);
        LibraryPage[] pages = [house, boiler, manual];
        AreaPageEntry[] entries = [Entry(_home, house, AreaPageKind.Added), Entry(_work, house, AreaPageKind.Added), Entry(_work, boiler, AreaPageKind.Hidden)];

        await Assert.That(AreaMembership.AreasOf(manual.Id, pages, entries).Select(area => (area.Key, area.Value)))
            .IsEquivalentTo([(_home, AreaPageState.Included)]);
        await Assert.That(AreaMembership.AreasOf(house.Id, pages, entries).Select(area => (area.Key, area.Value)))
            .IsEquivalentTo([(_home, AreaPageState.Added), (_work, AreaPageState.Added)], CollectionOrdering.Any);
    }

    [Test]
    public async Task A_cycle_in_stored_data_ends()
    {
        var first = Page("First");
        var second = Page("Second", first);
        first.ParentId = second.Id;

        var states = AreaMembership.StatesIn([first, second], [Entry(_home, first, AreaPageKind.Added)]);

        await Assert.That(states[first.Id]).IsEqualTo(AreaPageState.Added);
    }

    private static LibraryPage Page(string title, LibraryPage? parent = null) =>
        new() { Id = Guid.CreateVersion7(), Title = title, ParentId = parent?.Id };

    private static AreaPageEntry Entry(Guid areaId, LibraryPage page, AreaPageKind kind) =>
        new() { Id = Guid.CreateVersion7(), AreaId = areaId, PageId = page.Id, Kind = kind };
}
