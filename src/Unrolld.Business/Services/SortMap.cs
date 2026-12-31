using System.Linq.Expressions;
using Unrolld.Business.Models.Common;

namespace Unrolld.Business.Services;

internal sealed class SortMap<TEntity>(
    string defaultField,
    SortDirection defaultDirection,
    Expression<Func<TEntity, object>> tieBreaker)
{
    private readonly Dictionary<string, Expression<Func<TEntity, object>>> _fields =
        new(StringComparer.OrdinalIgnoreCase);

    public string DefaultField { get; } = defaultField;
    public SortDirection DefaultDirection { get; } = defaultDirection;
    public Expression<Func<TEntity, object>> TieBreaker { get; } = tieBreaker;

    public IReadOnlyCollection<string> SupportedFields => _fields.Keys;

    public SortMap<TEntity> Add(string field, Expression<Func<TEntity, object>> keySelector)
    {
        _fields.Add(field, keySelector);
        return this;
    }

    public bool TryGet(string field, out Expression<Func<TEntity, object>> keySelector) =>
        _fields.TryGetValue(field, out keySelector!);
}
