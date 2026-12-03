using Avysen.Data.Database;
using Avysen.Host;

var app = AvysenHost.Create(args);

try
{
    await app.RunAsync();
    return 0;
}
catch (DatabaseMigrationException)
{
    // Already logged with its cause. Exiting without serving the UI lets the shell show its error window.
    return 1;
}
