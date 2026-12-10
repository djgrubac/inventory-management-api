using Inventory_Management.Application.Common.Interfaces;

namespace Inventory_Management.Application.IntegrationTests.Testing;

// The caller's Auth0 "sub", as CurrentUser would read it from the token.
public class TestUser : IUser
{
    public TestUser(string? id) => Id = id;

    public string? Id { get; }
}
