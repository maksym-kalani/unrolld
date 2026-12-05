namespace Unrolld.IntegrationTests.Infrastructure;

internal sealed class TestActor(string id, string userName, string email, string password)
{
    public string Id { get; } = id;
    public string UserName { get; } = userName;
    public string Email { get; } = email;
    public string Password { get; } = password;
}
