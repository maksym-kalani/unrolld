using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;
using NSubstitute;

namespace Unrolld.Business.Tests;

internal sealed class MockQuery<T> where T : class
{
    public MockQuery(params T[] items)
    {
        Rows = Substitute.For<DbSet<T>, IOrderedQueryable<T>, IAsyncEnumerable<T>>();
        ((IQueryable<T>)Rows).Provider.Returns(Provider);
        ((IQueryable<T>)Rows).Expression.Returns(Array.Empty<T>().AsQueryable().Expression);
        Provider.CreateQuery<T>(Arg.Any<Expression>()).Returns(Rows);
        ((IAsyncEnumerable<T>)Rows).GetAsyncEnumerator(Arg.Any<CancellationToken>())
            .Returns(_ => Enumerate(items).GetAsyncEnumerator());
    }

    public DbSet<T> Rows { get; }
    public IAsyncQueryProvider Provider { get; } = Substitute.For<IAsyncQueryProvider>();

    private static async IAsyncEnumerable<T> Enumerate(IEnumerable<T> items)
    {
        await Task.CompletedTask;
        foreach (var item in items)
            yield return item;
    }
}
