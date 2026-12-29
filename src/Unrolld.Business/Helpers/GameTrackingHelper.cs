using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Data;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Helpers;

internal static class GameTrackingHelper
{
    public static async Task<Game> TrackForWriteAsync(AppDbContext context, long id, CancellationToken ct)
    {
        var parent = await context.Games.SingleOrDefaultAsync(game => game.Id == id, ct)
            ?? throw new NotFoundException(StringConstants.GameNotFound);
        context.Entry(parent).Property(game => game.DeletedAt).IsModified = true;
        return parent;
    }
}
