using Mercora.Application.Tests.Fakes;
using Mercora.Application.Users.RegisterUser;
using Mercora.Domain.Common;
using Mercora.Domain.Enums;
using Shouldly;

namespace Mercora.Application.Tests.Users.RegisterUser;

public class RegisterUserHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 5, 12, 0, 0, TimeSpan.Zero);

    private static (RegisterUserHandler Handler, FakeOrganizationRepository Orgs) CreateHandler(FakeUserRepository users)
    {
        var orgs = new FakeOrganizationRepository();
        var handler = new RegisterUserHandler(new RegisterUserValidator(), users, orgs, new FakePasswordHasher(), new FixedTimeProvider(Now));
        return (handler, orgs);
    }

    [Fact]
    public async Task Registers_a_valid_user_and_auto_provisions_organization_as_owner()
    {
        var users = new FakeUserRepository();
        var (handler, orgs) = CreateHandler(users);

        var result = await handler.HandleAsync(
            new RegisterUserCommand("kian@example.com", "Kian", "correct-horse-battery"),
            CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Email.ShouldBe("kian@example.com");
        result.Value.DisplayName.ShouldBe("Kian");
        result.Value.CreatedAt.ShouldBe(Now);

        users.Added.Count.ShouldBe(1);
        users.Added[0].PasswordHash.ShouldBe("hashed:correct-horse-battery");
        orgs.Organizations.Count.ShouldBe(1);
        users.Added[0].OrganizationId.ShouldBe(orgs.Organizations[0].Id);
        users.Added[0].Role.ShouldBe(UserRole.Owner);
        orgs.Organizations[0].BillingEmail.ShouldBe("kian@example.com");
    }

    [Fact]
    public async Task Normalizes_email_before_persisting()
    {
        var users = new FakeUserRepository();
        var (handler, _) = CreateHandler(users);

        var result = await handler.HandleAsync(
            new RegisterUserCommand("  KIAN@Example.COM ", null, "correct-horse-battery"),
            CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        users.Added[0].Email.ShouldBe("kian@example.com");
    }

    [Fact]
    public async Task Rejects_an_email_that_is_already_registered()
    {
        var users = new FakeUserRepository("kian@example.com");
        var (handler, orgs) = CreateHandler(users);

        var result = await handler.HandleAsync(
            new RegisterUserCommand("KIAN@example.com", "Kian", "correct-horse-battery"),
            CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(ErrorCodes.Conflict);
        users.Added.ShouldBeEmpty();
        orgs.Organizations.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-an-email")]
    public async Task Rejects_an_invalid_email(string? email)
    {
        var users = new FakeUserRepository();
        var (handler, _) = CreateHandler(users);

        var result = await handler.HandleAsync(
            new RegisterUserCommand(email, "Kian", "correct-horse-battery"),
            CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(ErrorCodes.Invalid);
        users.Added.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("short")]
    public async Task Rejects_a_weak_password(string? password)
    {
        var users = new FakeUserRepository();
        var (handler, _) = CreateHandler(users);

        var result = await handler.HandleAsync(
            new RegisterUserCommand("kian@example.com", "Kian", password),
            CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(ErrorCodes.Invalid);
        users.Added.ShouldBeEmpty();
    }

    [Fact]
    public async Task Accepts_a_missing_display_name()
    {
        var users = new FakeUserRepository();
        var (handler, orgs) = CreateHandler(users);

        var result = await handler.HandleAsync(
            new RegisterUserCommand("kian@example.com", "   ", "correct-horse-battery"),
            CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.DisplayName.ShouldBeNull();
        orgs.Organizations.Count.ShouldBe(1);
    }
}
