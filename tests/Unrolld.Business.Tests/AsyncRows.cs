using System.Collections;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore.Query;
using NSubstitute;
using NSubstitute.Extensions;

namespace Unrolld.Business.Tests;

internal sealed class AsyncRows<T> : IOrderedQueryable<T>, IAsyncEnumerable<T>
{
    private readonly T[] items;

    public AsyncRows(params T[] items)
    {
        this.items = items;
        Provider.Configure().CreateQuery<T>(Arg.Any<Expression>()).Returns(this);
    }

    public IAsyncQueryProvider Provider { get; } = Substitute.For<IAsyncQueryProvider>();

    /// <inheritdoc />
    IQueryProvider IQueryable.Provider => Provider;

    /// <inheritdoc />
    public Type ElementType => typeof(T);

    /// <inheritdoc />
    public Expression Expression => Array.Empty<T>().AsQueryable().Expression;

    /// <inheritdoc />
    public IEnumerator<T> GetEnumerator() => ((IEnumerable<T>)items).GetEnumerator();

    /// <inheritdoc />
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <inheritdoc />
    public IAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken cancellationToken = default) => Enumerate().GetAsyncEnumerator(cancellationToken);

    private async IAsyncEnumerable<T> Enumerate()
    {
        await Task.CompletedTask;
        foreach (var item in items)
            yield return item;
    }
}
