using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Unrolld.Business.Constants;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Helpers;
using Unrolld.Business.Models.Common;
using Unrolld.Business.Services;

namespace Unrolld.Business.Extensions;

internal static class PagedQueryExtensions
{
    public static async Task<PagedResponse<TResponse>> ToPagedResponseAsync<TEntity, TResponse>(
        this IQueryable<TEntity> query,
        PagedRequest request,
        SortMap<TEntity> sortMap,
        Func<TEntity, TResponse> map,
        CancellationToken ct)
    {
        Expression<Func<TEntity, TEntity>> projection = entity => entity;
        return await query.ToPagedResponseAsync(request, sortMap, projection, map, ct);
    }

    public static async Task<PagedResponse<TResponse>> ToPagedResponseAsync<TEntity, TProjection, TResponse>(
        this IQueryable<TEntity> query,
        PagedRequest request,
        SortMap<TEntity> sortMap,
        Expression<Func<TEntity, TProjection>> projection,
        Func<TProjection, TResponse> map,
        CancellationToken ct)
    {
        return await query.ToPagedResponseAsync(request, source =>
        {
            ValidateSort(request, sortMap);
            return source.ApplySort(request, sortMap);
        }, projection, map, ct);
    }

    public static async Task<PagedResponse<TResponse>> ToPagedResponseAsync<TEntity, TProjection, TResponse>(
        this IQueryable<TEntity> query,
        PagedRequest request,
        Func<IQueryable<TEntity>, IOrderedQueryable<TEntity>> order,
        Expression<Func<TEntity, TProjection>> projection,
        Func<TProjection, TResponse> map,
        CancellationToken ct)
    {
        var offset = (long)(request.Page - 1) * request.PageSize;
        if (offset > int.MaxValue)
            throw new BusinessValidationException(StringConstants.PageTooLarge);

        var ordered = order(query);
        var totalCount = await query.CountAsync(ct);
        var projected = await ordered
            .Skip((int)offset)
            .Take(request.PageSize)
            .Select(projection)
            .ToListAsync(ct);

        return new PagedResponse<TResponse>
        {
            Items = projected.Select(map).ToList(),
            Page = request.Page,
            PageSize = request.PageSize,
            TotalCount = totalCount,
        };
    }

    private static void ValidateSort<TEntity>(PagedRequest request, SortMap<TEntity> sortMap)
    {
        var field = string.IsNullOrWhiteSpace(request.SortBy) ? sortMap.DefaultField : request.SortBy;
        if (!sortMap.TryGet(field, out _))
            throw new BusinessValidationException(StringConstants.UnsupportedSortField.Format(
                field,
                string.Join(", ", sortMap.SupportedFields)));
    }

    private static IOrderedQueryable<TEntity> ApplySort<TEntity>(
        this IQueryable<TEntity> query,
        PagedRequest request,
        SortMap<TEntity> sortMap)
    {
        var (field, direction) = string.IsNullOrWhiteSpace(request.SortBy)
            ? (sortMap.DefaultField, sortMap.DefaultDirection)
            : (request.SortBy, request.SortDirection);
        sortMap.TryGet(field, out var keySelector);

        var ordered = direction == SortDirection.Desc
            ? query.OrderByDescending(keySelector)
            : query.OrderBy(keySelector);

        return ordered.ThenBy(sortMap.TieBreaker);
    }
}
