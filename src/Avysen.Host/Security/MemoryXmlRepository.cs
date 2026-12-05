using System.Xml.Linq;
using Microsoft.AspNetCore.DataProtection.Repositories;

namespace Avysen.Host.Security;

/// <summary>
/// Holds the data protection key ring in memory for the life of the process, so keys are never written to
/// disk and nothing they protect outlives the session it belongs to (decision 0013).
/// </summary>
internal sealed class MemoryXmlRepository : IXmlRepository
{
    private readonly Lock _lock = new();
    private readonly List<XElement> _elements = [];

    public IReadOnlyCollection<XElement> GetAllElements()
    {
        lock (_lock)
        {
            return [.. _elements.Select(element => new XElement(element))];
        }
    }

    public void StoreElement(XElement element, string friendlyName)
    {
        lock (_lock)
        {
            _elements.Add(new XElement(element));
        }
    }
}
