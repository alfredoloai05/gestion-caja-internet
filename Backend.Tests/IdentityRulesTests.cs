namespace Caja.Tests;

public sealed class IdentityRulesTests
{
    [Fact]
    public void ValidatesAndNormalizesStaffFields()
    {
        var fields = IdentityRules.Validate(new(" gestor01 ", " gestor ", " 0912345678 ", " gestor@example.test "));

        Assert.Equal(new IdentityFields("gestor01", "GESTOR", "0912345678", "gestor@example.test"), fields);
    }

    [Theory]
    [InlineData("ABCDEFGH")]
    [InlineData("12345678")]
    [InlineData("abcd1")]
    public void UsernameRequiresLettersNumbersAndMinimumLength(string username)
    {
        var input = new IdentityFields(username, "CAJERO", "0912345678", "cajero@example.test");

        Assert.Equal(DomainRuleKind.Invalid, Assert.Throws<DomainRuleException>(() => IdentityRules.Validate(input)).Kind);
    }

    [Theory]
    [InlineData("normal12")]
    [InlineData("SinNumero")]
    [InlineData("A1corta")]
    public void PasswordRequiresUppercaseNumberAndMinimumLength(string password) =>
        Assert.Equal(DomainRuleKind.Invalid, Assert.Throws<DomainRuleException>(() => IdentityRules.Password(password)).Kind);

    [Fact]
    public void PendingStaffMustBeApprovedBeforeOtherStatusChanges()
    {
        IdentityRules.ChangeStaffStatus("PENDING", "ACTIVE", true);
        IdentityRules.ChangeStaffStatus("PENDING", "DELETED", false);
        Assert.Equal(DomainRuleKind.Conflict,
            Assert.Throws<DomainRuleException>(() => IdentityRules.ChangeStaffStatus("PENDING", "BLOCKED", false)).Kind);
        Assert.Equal(DomainRuleKind.Conflict,
            Assert.Throws<DomainRuleException>(() => IdentityRules.ChangeStaffStatus("ACTIVE", "ACTIVE", true)).Kind);
    }
}
