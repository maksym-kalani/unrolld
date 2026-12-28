using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using NSubstitute;
using Unrolld.Data;

namespace Unrolld.Business.Tests;

internal static class MockEntry
{
    public static EntityEntry<TEntity> For<TEntity, TProperty>(AppDbContext context, TEntity entity)
        where TEntity : class
    {
        var entry = Substitute.For<EntityEntry<TEntity>>(new object?[] { null });
        var property = Substitute.For<PropertyEntry<TEntity, TProperty>>(new object?[] { null, null });
        entry.Property(Arg.Any<Expression<Func<TEntity, TProperty>>>()).Returns(property);
        context.Entry(entity).Returns(entry);
        return entry;
    }
}
