using System.Text;
using FvIntegrityAi.Chassis.Errors;
using Radar.Api;
using Radar.Api.Admin;

namespace Radar.UnitTests.Admin;

public sealed class TenantLogoImageTests
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D];
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46];
    private static readonly byte[] WebP = [.. "RIFF"u8, 0x24, 0x00, 0x00, 0x00, .. "WEBPVP8 "u8];

    public static TheoryData<byte[], string?, string> Accepted() => new()
    {
        { Png, "image/png", "image/png" },
        { Jpeg, "image/jpeg", "image/jpeg" },
        { Jpeg, "image/jpg", "image/jpeg" },
        { WebP, "image/webp", "image/webp" },
        { Png, "application/octet-stream", "image/png" },
        { WebP, null, "image/webp" },
        { Png, "IMAGE/PNG; charset=binary", "image/png" },
    };

    public static TheoryData<byte[], string?> Unsupported() => new()
    {
        { Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\"/>"), "image/svg+xml" },
        { Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\"/>"), "image/png" },
        { "GIF89a\u0001\u0000"u8.ToArray(), "image/gif" },
        { [.. "RIFF"u8, 0x24, 0x00, 0x00, 0x00, .. "WAVEfmt "u8], "image/webp" },
        { Png[..4], "image/png" },
        { Png, "image/jpeg" },
        { Jpeg, "text/html" },
    };

    [Theory]
    [MemberData(nameof(Accepted))]
    public void the_type_comes_from_the_magic_bytes_and_agrees_with_the_declared_one(byte[] content, string? declared, string expected)
    {
        Assert.Equal(expected, TenantLogoImage.ContentType(content, declared));
    }

    [Theory]
    [MemberData(nameof(Unsupported))]
    public void content_that_is_not_png_jpeg_or_webp_or_contradicts_its_declared_type_is_rejected(byte[] content, string? declared)
    {
        var error = Assert.Throws<DomainException>(() => TenantLogoImage.ContentType(content, declared));

        Assert.Equal(RadarErrors.TenantLogoUnsupported, error.Error);
    }

    [Fact]
    public void an_empty_logo_is_rejected()
    {
        var error = Assert.Throws<DomainException>(() => TenantLogoImage.ContentType([], "image/png"));

        Assert.Equal(RadarErrors.TenantLogoInvalid, error.Error);
    }

    [Fact]
    public void a_logo_of_exactly_the_limit_is_accepted_and_one_byte_more_is_too_large()
    {
        var atLimit = new byte[TenantLogoImage.MaxBytes];
        Png.CopyTo(atLimit, 0);
        var overLimit = new byte[TenantLogoImage.MaxBytes + 1];
        Png.CopyTo(overLimit, 0);

        Assert.Equal("image/png", TenantLogoImage.ContentType(atLimit, "image/png"));
        var error = Assert.Throws<DomainException>(() => TenantLogoImage.ContentType(overLimit, "image/png"));
        Assert.Equal(RadarErrors.TenantLogoTooLarge, error.Error);
        Assert.Equal(RadarErrors.TenantLogoTooLarge, Assert.Throws<DomainException>(() => TenantLogoImage.CheckLength(TenantLogoImage.MaxBytes + 1)).Error);
    }

    [Fact]
    public void the_version_is_the_sha256_of_the_content_in_lowercase_hex()
    {
        var version = TenantLogoImage.Version(Png);

        Assert.Equal(64, version.Length);
        Assert.Equal(version, TenantLogoImage.Version([.. Png]));
        Assert.NotEqual(version, TenantLogoImage.Version(Jpeg));
        Assert.Equal(version.ToLowerInvariant(), version);
    }
}
