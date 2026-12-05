using Avysen.Core.Settings;
using Avysen.Data.Database;
using Avysen.Data.Records;
using Microsoft.EntityFrameworkCore;

namespace Avysen.Data.Settings;

public sealed class SettingsStore(IDbContextFactory<AvysenDbContext> contextFactory) : ISettingsStore
{
    public async Task<string?> FindValueAsync(string name, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await context.Settings.AsNoTracking()
            .Where(setting => setting.Key == name)
            .Select(setting => setting.Value)
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task SaveValueAsync(string name, string json, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        // Keys are unique across deleted and archived settings too, so one of those is brought back.
        var setting = await context.Settings.IncludingDeleted().IncludingArchived()
            .SingleOrDefaultAsync(setting => setting.Key == name, cancellationToken);
        if (setting is null)
        {
            context.Settings.Add(new Setting { Key = name, Value = json });
        }
        else
        {
            setting.Value = json;
            setting.IsArchived = false;
            setting.DeletedAt = null;
        }

        await context.SaveChangesAsync(cancellationToken);
    }
}
