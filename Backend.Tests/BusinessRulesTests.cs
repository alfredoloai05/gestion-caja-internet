namespace Caja.Tests;

public sealed class BusinessRulesTests
{
    private static ClientInput Client() => new(" Ana ", " Paz ", " 0912345678 ", " ana@example.test ",
        " 0991234567 ", " Avenida central frente al parque ", " Reja azul de la plaza central ");

    [Fact]
    public void ClientNormalizationTrimsEveryFieldAndKeepsDocumentLeadingZero()
    {
        var result = BusinessRules.Normalize(Client());

        Assert.Equal(new ClientInput("Ana", "Paz", "0912345678", "ana@example.test", "0991234567",
            "Avenida central frente al parque", "Reja azul de la plaza central"), result);
    }

    [Theory]
    [InlineData(20)]
    [InlineData(100)]
    public void AcceptsAddressReferencesAtBothLengthBoundaries(int length)
    {
        var reference = new string('a', length);

        Assert.Equal(reference, BusinessRules.Normalize(Client() with { AddressReference = reference }).AddressReference);
    }

    [Theory]
    [InlineData(19)]
    [InlineData(101)]
    public void RejectsReferenceLengthsOutsideBounds(int length)
    {
        var input = Client() with { AddressReference = new string('a', length) };
        Assert.Equal(DomainRuleKind.Invalid, Assert.Throws<DomainRuleException>(() => BusinessRules.Normalize(input)).Kind);
    }

    [Fact]
    public void RejectsInvalidDocumentPhoneAndEmail()
    {
        var input = Client();
        Assert.Equal(DomainRuleKind.Invalid,
            Assert.Throws<DomainRuleException>(() => BusinessRules.Normalize(input with { Identification = "123456789" })).Kind);
        Assert.Equal(DomainRuleKind.Invalid,
            Assert.Throws<DomainRuleException>(() => BusinessRules.Normalize(input with { Phone = "0191234567" })).Kind);
        Assert.Equal(DomainRuleKind.Invalid,
            Assert.Throws<DomainRuleException>(() => BusinessRules.Normalize(input with { Email = "incorrecto" })).Kind);
    }

    [Fact]
    public void ServiceRequiresPositiveSpeedAndNormalizesItsText()
    {
        var service = new ServiceInput(" Fibra ", " Plan residencial ", " Router ", 100, 15.50m);

        Assert.Equal(new ServiceInput("Fibra", "Plan residencial", "Router", 100, 15.50m), BusinessRules.Normalize(service));
        Assert.Equal(DomainRuleKind.Invalid,
            Assert.Throws<DomainRuleException>(() => BusinessRules.Normalize(service with { SpeedMbps = 0 })).Kind);
    }

    [Fact]
    public void MoneyMustFitPositiveNumericTwelveWithTwoDecimals()
    {
        BusinessRules.Money(0.01m);
        BusinessRules.Money(9999999999.99m);
        Assert.Equal(DomainRuleKind.Invalid, Assert.Throws<DomainRuleException>(() => BusinessRules.Money(0)).Kind);
        Assert.Equal(DomainRuleKind.Invalid, Assert.Throws<DomainRuleException>(() => BusinessRules.Money(1.001m)).Kind);
        Assert.Equal(DomainRuleKind.Invalid, Assert.Throws<DomainRuleException>(() => BusinessRules.Money(10000000000m)).Kind);
    }
}
