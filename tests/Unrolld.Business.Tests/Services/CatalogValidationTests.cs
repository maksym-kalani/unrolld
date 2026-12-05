using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Unrolld.Business.Exceptions;
using Unrolld.Business.Models.GameSystem;
using Unrolld.Business.Services;
using Unrolld.Data;
using Unrolld.Data.Entities;

namespace Unrolld.Business.Tests.Services;

public sealed class CatalogValidationTests : IDisposable
{
    private readonly WriteCounter _writes = new();
    private readonly AppDbContext _context;
    private readonly GameSystemService _service;

    public CatalogValidationTests()
    {
        _context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).AddInterceptors(_writes).Options);
        _service = new GameSystemService(_context, NullLogger<GameSystemService>.Instance);
    }

    public static IEnumerable<object?[]> InvalidText()
    {
        foreach (var (field, maximum) in new[] { ("Name", 200), ("Description", 2000), ("CoverImageUrl", 500) })
        {
            yield return [field, new string('x', maximum + 1)];
            yield return [field, "value\0value"];
        }
        yield return ["Name", null];
        yield return ["Name", ""];
        yield return ["Name", "   "];
    }

    [Theory]
    [MemberData(nameof(InvalidText))]
    public async Task CreateAsync_OnInvalidText_RejectsBeforeWrite(string field, string? value)
    {
        var request = new CreateGameSystemRequest { Name = "Valid" };
        typeof(CreateGameSystemRequest).GetProperty(field)!.SetValue(request, value);

        Assert.False(Validator.TryValidateObject(request, new ValidationContext(request), [], true));
        await Assert.ThrowsAsync<BusinessValidationException>(() => _service.CreateAsync(request));
        Assert.Equal(0, _writes.Count);
        Assert.Empty(_context.ChangeTracker.Entries());
    }

    [Theory]
    [MemberData(nameof(InvalidText))]
    public async Task UpdateAsync_OnInvalidText_RejectsBeforeMutation(string field, string? value)
    {
        var entity = new GameSystem { Id = Guid.NewGuid(), Name = "Original" };
        _context.GameSystems.Add(entity);
        await _context.SaveChangesAsync();
        var request = new UpdateGameSystemRequest { Name = "Valid" };
        typeof(UpdateGameSystemRequest).GetProperty(field)!.SetValue(request, value);

        Assert.False(Validator.TryValidateObject(request, new ValidationContext(request), [], true));
        await Assert.ThrowsAsync<BusinessValidationException>(() => _service.UpdateAsync(entity.Id, request));
        Assert.Equal(1, _writes.Count);
        Assert.Equal("Original", entity.Name);
        Assert.Equal(EntityState.Unchanged, _context.Entry(entity).State);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CreateAndUpdateAsync_OnBoundaryText_PreservesExactValues(bool optionalNulls)
    {
        var name = " " + new string('X', 198) + " ";
        var description = optionalNulls ? null : new string('d', 2000);
        var cover = optionalNulls ? null : new string('c', 500);
        var result = await _service.CreateAsync(new CreateGameSystemRequest
        {
            Name = name,
            Description = description,
            CoverImageUrl = cover
        });
        Assert.Equal(name, result.Name);
        Assert.Equal(description, result.Description);
        Assert.Equal(cover, result.CoverImageUrl);

        var updated = await _service.UpdateAsync(result.Id, new UpdateGameSystemRequest
        {
            Name = name,
            Description = description,
            CoverImageUrl = cover
        });
        Assert.Equal(name, updated!.Name);
        Assert.Equal(description, updated.Description);
        Assert.Equal(cover, updated.CoverImageUrl);
    }

    public void Dispose() => _context.Dispose();

    private sealed class WriteCounter : SaveChangesInterceptor
    {
        public int Count { get; private set; }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            Count++;
            return ValueTask.FromResult(result);
        }
    }
}
