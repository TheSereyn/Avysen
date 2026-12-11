using Avysen.Core.Attachments;

namespace Avysen.Host.Attachments;

/// <summary>
/// Serves attachments to the app's own pages. Like every request, it needs the session cookie
/// (<see cref="Security.LocalRequestGuard"/>), which also sends <c>X-Content-Type-Options: nosniff</c>. The type is
/// the one Avysen chose: PNG, JPEG, GIF and WebP images show inline, and every other file, SVG included, is sent as
/// <c>application/octet-stream</c> to download, so nothing an attachment holds runs in the app.
/// </summary>
public static class AttachmentEndpoints
{
    /// <summary>The route, relative to the app's base address: <c>attachments/{id}</c>.</summary>
    public const string Route = "/attachments/{id:guid}";

    public static IEndpointRouteBuilder MapAttachments(this IEndpointRouteBuilder app)
    {
        app.MapGet(Route, ServeAsync);
        return app;
    }

    private static async Task<IResult> ServeAsync(Guid id, AttachmentService attachments, HttpContext context, CancellationToken cancellationToken)
    {
        if (await attachments.FindAsync(id, cancellationToken) is not { } attachment || attachments.OpenRead(attachment) is not { } content)
        {
            return Results.NotFound();
        }

        // An ID always names the same bytes, so the browser may keep them; only this app's pages can ask.
        context.Response.Headers.CacheControl = "private, max-age=31536000, immutable";
        return attachment.IsImage
            ? Results.Stream(content, attachment.ContentType)
            : Results.Stream(content, AttachmentTypes.Unknown, fileDownloadName: attachment.Name);
    }
}
