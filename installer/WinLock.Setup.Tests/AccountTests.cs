using Xunit;

namespace WinLock.Setup.Tests;

public class AccountTests
{
    private const string User = "S-1-5-21-1-2-3-1001";
    private const string Other = "S-1-5-21-1-2-3-500";

    [Theory]
    [InlineData("S-1-5-21-1004336348-1177238915-682003330-1001")]
    [InlineData("S-1-12-1-1004336348-1177238915-4294967295-0")]
    public void AcceptsTheAccountOfAPerson(string sid) => Assert.True(Account.IsUser(sid));

    [Theory]
    [InlineData("")]
    [InlineData("S-1-5-18")]
    [InlineData("S-1-5-32-544")]
    [InlineData("S-1-1-0")]
    [InlineData("S-1-5-21-1-2-3")]
    [InlineData("S-1-5-21-1-2-3-4-5")]
    [InlineData("S-1-5-21-1-2-3-01001")]
    [InlineData("S-1-5-21-1-2-3-1001\n")]
    [InlineData("S-1-5-21-1-2-3-1001\" -y")]
    [InlineData("S-1-5-21-1-2-3-1001</UserId>")]
    [InlineData("s-1-5-21-1-2-3-1001")]
    [InlineData("S-1-5-21-1-2-3-\u0661001")]
    public void RefusesAnythingElse(string sid) => Assert.False(Account.IsUser(sid));

    [Fact]
    public void AcceptsTheAdministratorOfTheSession() => Account.Check(User, User, [User], isAdministrator: true);

    [Fact]
    public void RefusesAnOrdinaryAccount() =>
        Refusals.Expect(ExitCode.NotAdministrator, () => Account.Check(User, User, [User], isAdministrator: false));

    [Fact]
    public void RefusesTheAccountTypedInTheUacPrompt()
    {
        Refusals.Expect(ExitCode.WrongAccount, () => Account.Check(Other, Other, [User], isAdministrator: true));
        Refusals.Expect(ExitCode.WrongAccount, () => Account.Check(Other, User, [User], isAdministrator: true));
        Refusals.Expect(ExitCode.WrongAccount, () => Account.Check("S-1-5-18", "S-1-5-18", ["S-1-5-18"], isAdministrator: true));
    }

    [Fact]
    public void ElevatedStepsRefuseAUserWithoutASession()
    {
        Account.Validate(User, [Other, User]);
        Refusals.Expect(ExitCode.WrongAccount, () => Account.Validate(User, [Other]));
        Refusals.Expect(ExitCode.WrongAccount, () => Account.Validate("", [""]));
    }
}
