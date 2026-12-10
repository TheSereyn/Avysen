using System.Net;
using System.Text;
using Avysen.Core.Attachments;
using Microsoft.Extensions.DependencyInjection;

namespace Avysen.Host.Tests.Attachments;

/// <summary>The route that serves attachments (#146).</summary>
public class AttachmentEndpointTests
{
    private static readonly byte[] _png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13];

    [Test]
    public async Task Shows_an_image_inline_as_the_image_it_is_with_nosniff()
    {
        await using var host = await RunningHost.StartAsync();
        var attachment = await AddAsync(host, _png, "garden.png", "image/png");
        var client = await host.SignInAsync();

        using var response = await client.GetAsync($"attachments/{attachment.Id}");

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(response.Content.Headers.ContentType?.MediaType).IsEqualTo("image/png");
        await Assert.That(response.Content.Headers.ContentDisposition).IsNull();
        await Assert.That(response.Headers.GetValues("X-Content-Type-Options").Single()).IsEqualTo("nosniff");
        await Assert.That(await response.Content.ReadAsByteArrayAsync()).IsEquivalentTo(_png);
    }

    [Test]
    [Arguments("diagram.svg", "image/svg+xml", "<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>")]
    [Arguments("page.html", "text/html", "<html><script>alert(1)</script></html>")]
    [Arguments("fake.png", "image/png", "not really a picture")]
    [Arguments("manual.pdf", "application/pdf", "%PDF-1.7 synthetic")]
    public async Task Sends_every_other_file_as_a_download_under_its_name_never_as_its_own_type(string name, string claimedType, string text)
    {
        await using var host = await RunningHost.StartAsync();
        var attachment = await AddAsync(host, Encoding.UTF8.GetBytes(text), name, claimedType);
        var client = await host.SignInAsync();

        using var response = await client.GetAsync($"attachments/{attachment.Id}");

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(response.Content.Headers.ContentType?.MediaType).IsEqualTo("application/octet-stream");
        await Assert.That(response.Content.Headers.ContentDisposition?.DispositionType).IsEqualTo("attachment");
        await Assert.That(response.Content.Headers.ContentDisposition?.FileNameStar).IsEqualTo(name);
        await Assert.That(response.Headers.GetValues("X-Content-Type-Options").Single()).IsEqualTo("nosniff");
    }

    [Test]
    public async Task Refuses_without_the_session_cookie()
    {
        await using var host = await RunningHost.StartAsync();
        var attachment = await AddAsync(host, _png, "garden.png", "image/png");

        using var response = await host.CreateClient().GetAsync($"attachments/{attachment.Id}");

        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Forbidden);
    }

    [Test]
    public async Task Says_not_found_for_an_unknown_attachment_or_a_missing_file()
    {
        await using var host = await RunningHost.StartAsync();
        var attachment = await AddAsync(host, _png, "garden.png", "image/png");
        File.Delete(Path.Combine(host.DataDirectory, "attachments", attachment.Hash));
        var client = await host.SignInAsync();

        using var unknown = await client.GetAsync($"attachments/{Guid.CreateVersion7()}");
        using var missing = await client.GetAsync($"attachments/{attachment.Id}");
        using var path = await client.GetAsync("attachments/..%2Favysen.db");

        await Assert.That(unknown.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        await Assert.That(missing.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        await Assert.That(path.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
    }

    private static Task<Attachment> AddAsync(RunningHost host, byte[] bytes, string name, string type) =>
        host.Services.GetRequiredService<AttachmentService>().AddAsync(new MemoryStream(bytes), name, type, bytes.Length);
}
