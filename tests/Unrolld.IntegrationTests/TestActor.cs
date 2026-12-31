namespace Unrolld.IntegrationTests;

internal sealed class TestActor(long id, string userName, string email, string password)
{
    public long Id { get; } = id;
    public string UserName { get; } = userName;
    public string Email { get; } = email;
    public string Password { get; } = password;
}
