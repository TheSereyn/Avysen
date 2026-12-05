using Avysen.Host;

WebApplication app;
try
{
    app = AvysenHost.Create(args);
}
catch (Exception exception)
{
    // Logging is not set up until the host is built, so the cause goes straight to standard error.
    await Console.Error.WriteLineAsync($"The host could not start: {exception}");
    return 1;
}

try
{
    await app.RunAsync();
    return 0;
}
catch (Exception)
{
    // The host has already logged the cause ("Hosting failed to start"), a failed migration included.
    // Exiting without serving the UI lets the shell show its error window.
    return 1;
}
