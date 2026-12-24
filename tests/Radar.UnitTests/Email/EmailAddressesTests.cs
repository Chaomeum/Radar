using Radar.Api.Email;

namespace Radar.UnitTests.Email;

/// <summary>Covers the validation of the recipient list of a client.</summary>
public sealed class EmailAddressesTests
{
    [Fact]
    public void it_lower_cases_trims_and_removes_duplicates()
    {
        var clean = EmailAddresses.Validate([" Ana@Empresa.com ", "ana@empresa.com", "luis@empresa.com"], 5);

        Assert.Equal(["ana@empresa.com", "luis@empresa.com"], clean);
    }

    [Theory]
    [InlineData("sin-arroba")]
    [InlineData("a@b")]
    [InlineData("")]
    [InlineData("a@b.com;c@d.com")]
    [InlineData("Ana <ana@empresa.com>")]
    public void it_rejects_invalid_addresses(string address)
    {
        Assert.ThrowsAny<Exception>(() => EmailAddresses.Validate([address], 5));
    }

    [Fact]
    public void it_rejects_more_than_the_maximum()
    {
        Assert.ThrowsAny<Exception>(() => EmailAddresses.Validate(["a@x.com", "b@x.com", "c@x.com"], 2));
    }

    [Fact]
    public void the_stored_list_round_trips()
    {
        var stored = string.Join(EmailAddresses.Separator, EmailAddresses.Validate(["a@x.com", "b@x.com"], 5));

        Assert.Equal(["a@x.com", "b@x.com"], EmailAddresses.Split(stored));
        Assert.Empty(EmailAddresses.Split(null));
    }
}
