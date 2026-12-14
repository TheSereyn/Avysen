using Avysen.Core.Areas;
using Avysen.Core.Pages;
using TUnit.Assertions.Enums;

namespace Avysen.Core.Tests.Pages;

public class AreaContextTests
{
    private static readonly PageArea _home = Of("Home", AreaPageState.Added);
    private static readonly PageArea _work = Of("Work", AreaPageState.Included);

    [Test]
    public async Task A_page_opened_from_an_area_has_that_area_as_its_context()
    {
        await Assert.That(AreaContext.Of([_home, _work], _work.Area.Id).Select(area => area.Name)).IsEquivalentTo(["Work"]);
        await Assert.That(AreaContext.Of([_home, _work], _home.Area.Id).Select(area => area.Name)).IsEquivalentTo(["Home"]);
    }

    [Test]
    public async Task A_page_opened_from_pages_has_all_its_areas_in_the_order_given()
    {
        await Assert.That(AreaContext.Of([_home, _work]).Select(area => area.Name)).IsEquivalentTo(["Home", "Work"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task A_page_opened_from_an_area_it_is_not_in_has_all_its_areas()
    {
        await Assert.That(AreaContext.Of([_home, _work], Guid.CreateVersion7()).Select(area => area.Name)).IsEquivalentTo(["Home", "Work"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task A_page_in_no_area_has_no_context_whichever_way_it_is_opened()
    {
        await Assert.That(AreaContext.Of([])).IsEmpty();
        await Assert.That(AreaContext.Of([], Guid.CreateVersion7())).IsEmpty();
    }

    private static PageArea Of(string name, AreaPageState state) => new(new Area { Id = Guid.CreateVersion7(), Name = name }, state);
}
