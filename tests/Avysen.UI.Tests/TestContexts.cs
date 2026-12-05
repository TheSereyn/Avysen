using Avysen.Core.Areas;
using Avysen.UI.Areas;
using Avysen.UI.Tests.Areas;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Avysen.UI.Tests;

/// <summary>A bUnit context with the services the layout and pages need, over in-memory stores.</summary>
internal sealed class AppTestContext : BunitContext
{
    public AppTestContext()
    {
        Services.AddSingleton<TimeProvider>(Time);
        Services.AddSingleton<IAreaStore>(AreaStore);
        Services.AddSingleton<AreaService>();
        Services.AddScoped<AreaTreeState>();
    }

    public FakeTimeProvider Time { get; } = new(new DateTimeOffset(2026, 12, 5, 9, 0, 0, TimeSpan.Zero));

    public MemoryAreaStore AreaStore { get; } = new();

    public AreaService Areas => Services.GetRequiredService<AreaService>();
}
