using Radar.Api.Email;

namespace Radar.UnitTests.Email;

/// <summary>Covers the content of the invitation email.</summary>
public sealed class UserInvitedEmailTemplateTests
{
    private const string Portal = "https://portal.example.test/radar";

    private static EmailContent Build(string name = "Ana Ruiz", string role = "Operator") =>
        new UserInvitedEmailTemplate().Build(new UserInvited(Guid.Parse("0199a1b2-0000-7000-8000-000000000001"), "ana@example.test", name, role), Portal);

    [Fact]
    public void the_invitation_links_only_to_the_portal_and_carries_no_secret()
    {
        var content = Build();

        Assert.Contains("https://portal.example.test/radar/", content.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("token", content.Html, StringComparison.OrdinalIgnoreCase);
        var links = System.Text.RegularExpressions.Regex.Matches(content.Html, "href=\"([^\"]+)\"").Select(match => match.Groups[1].Value);
        Assert.All(links, link => Assert.StartsWith("https://portal.example.test/radar/", link, StringComparison.Ordinal));
    }

    [Fact]
    public void the_invitation_names_the_role_in_spanish_and_encodes_the_name()
    {
        var content = Build("<script>alert(1)</script>", "Client");

        Assert.Contains("perfil de cliente", content.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("<script>", content.Html, StringComparison.Ordinal);
        Assert.Contains("&lt;script&gt;", content.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void the_dedup_key_is_stable_per_user()
    {
        var id = Guid.NewGuid();

        Assert.Equal(new UserInvited(id, "a@example.test", "A", "Admin").DedupKey, new UserInvited(id, "b@example.test", "B", "Client").DedupKey);
        Assert.NotEqual(new UserInvited(id, "a@example.test", "A", "Admin").DedupKey, new UserInvited(Guid.NewGuid(), "a@example.test", "A", "Admin").DedupKey);
    }
}
