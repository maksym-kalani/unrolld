using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using NSubstitute;
using Unrolld.Data;

namespace Unrolld.Business.Tests;

internal static class MockDbContext
{
    public static AppDbContext Create()
    {
        var options = new DbContextOptions<AppDbContext>();
        var context = Substitute.For<AppDbContext, IInfrastructure<IServiceProvider>>(options);
        var services = Substitute.For<IServiceProvider>();
        services.GetService(typeof(IDbContextOptions)).Returns(options);
        ((IInfrastructure<IServiceProvider>)context).Instance.Returns(services);
        var tracker = Substitute.For<ChangeTracker>(new object?[] { context, null, null, new ModelBuilder().FinalizeModel(), null });
        context.ChangeTracker.Returns(tracker);
        context.ClearReceivedCalls();
        return context;
    }

    public static IDbContextTransaction Transaction(AppDbContext context)
    {
        var transaction = Substitute.For<IDbContextTransaction>();
        var facade = Substitute.For<DatabaseFacade, IDatabaseFacadeDependenciesAccessor>(context);
        var dependencies = Substitute.For<IDatabaseFacadeDependencies>();
        var strategy = Substitute.For<IExecutionStrategy>();
        dependencies.ExecutionStrategy.Returns(strategy);
        ((IDatabaseFacadeDependenciesAccessor)facade).Dependencies.Returns(dependencies);
        strategy.ExecuteAsync<DatabaseFacade, IDbContextTransaction>(Arg.Any<DatabaseFacade>(),
            Arg.Any<Func<DbContext, DatabaseFacade, CancellationToken, Task<IDbContextTransaction>>>(),
            Arg.Any<Func<DbContext, DatabaseFacade, CancellationToken, Task<ExecutionResult<IDbContextTransaction>>>>(),
            Arg.Any<CancellationToken>()).Returns(Task.FromResult(transaction));
        facade.BeginTransactionAsync(Arg.Any<CancellationToken>()).Returns(transaction);
        context.Database.Returns(facade);
        return transaction;
    }
}
