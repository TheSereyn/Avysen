using System.Reflection;

namespace Avysen.UI.Layout;

/// <summary>
/// Assemblies with routable pages besides Avysen.UI. The app has none; end-to-end tests register
/// one for their own test pages, which are therefore never reachable in the app.
/// </summary>
public sealed record RouteAssemblies(IReadOnlyList<Assembly> Assemblies);
