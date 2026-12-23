using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Data;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Helpers;

internal static class GameSystemTrackingHelper
{
    public static async Task<GameSystem> TrackForWriteAsync(AppDbContext context, Guid id, CancellationToken ct)
    {
        var parent = await context.GameSystems.SingleOrDefaultAsync(system => system.Id == id, ct)
            ?? throw new NotFoundException(StringConstants.GameSystemNotFound);
        context.Entry(parent).Property(system => system.DeletedAt).IsModified = true;
        return parent;
    }
}
