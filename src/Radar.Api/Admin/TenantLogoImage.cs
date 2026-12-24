using System.Security.Cryptography;
using FvIntegrityAi.Chassis.Errors;

namespace Radar.Api.Admin;

/// <summary>
/// Checks an uploaded client logo: PNG, JPEG or WebP recognised by its magic bytes (the declared type alone is not trusted,
/// and SVG is never accepted because it can carry script), up to <see cref="MaxBytes"/>.
/// </summary>
public static class TenantLogoImage
{
    /// <summary>The largest logo accepted, in bytes (256 KB).</summary>
    public const int MaxBytes = 256 * 1024;

    public const string Png = "image/png";
    public const string Jpeg = "image/jpeg";
    public const string WebP = "image/webp";

    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] JpegSignature = [0xFF, 0xD8, 0xFF];

    /// <summary>Rejects a size over the limit before the content is read.</summary>
    /// <param name="length">The size in bytes.</param>
    /// <exception cref="DomainException">The logo is larger than <see cref="MaxBytes"/> (<c>TENANT_LOGO_TOO_LARGE</c>).</exception>
    public static void CheckLength(long length)
    {
        if (length > MaxBytes)
        {
            throw new DomainException(RadarErrors.TenantLogoTooLarge, $"The logo is larger than {MaxBytes / 1024} KB.");
        }
    }

    /// <summary>The media type of the logo, read from its first bytes.</summary>
    /// <param name="content">The file.</param>
    /// <param name="declaredContentType">The type the caller sent; when it names an image type it must agree with the content.</param>
    /// <returns><see cref="Png"/>, <see cref="Jpeg"/> or <see cref="WebP"/>.</returns>
    /// <exception cref="DomainException">The logo is empty, too large, of another format, or contradicts its declared type.</exception>
    public static string ContentType(ReadOnlySpan<byte> content, string? declaredContentType)
    {
        if (content.IsEmpty)
        {
            throw new DomainException(RadarErrors.TenantLogoInvalid, "The logo is empty.");
        }

        CheckLength(content.Length);
        var detected = Detect(content)
            ?? throw new DomainException(RadarErrors.TenantLogoUnsupported, "The logo must be a PNG, JPEG or WebP image.");

        var declared = Declared(declaredContentType);
        if (declared is not null && declared != detected)
        {
            throw new DomainException(RadarErrors.TenantLogoUnsupported, $"The file was sent as '{declared}' but its content is {detected}.");
        }

        return detected;
    }

    /// <summary>The version of a logo: the lowercase hex SHA-256 of its bytes, also its <c>ETag</c>.</summary>
    /// <param name="content">The file.</param>
    /// <returns>64 hexadecimal characters.</returns>
    public static string Version(ReadOnlySpan<byte> content) => Convert.ToHexStringLower(SHA256.HashData(content));

    private static string? Detect(ReadOnlySpan<byte> content)
    {
        if (content.StartsWith(PngSignature))
        {
            return Png;
        }

        if (content.StartsWith(JpegSignature))
        {
            return Jpeg;
        }

        return content.Length >= 12 && content[..4].SequenceEqual("RIFF"u8) && content[8..12].SequenceEqual("WEBP"u8) ? WebP : null;
    }

    // Null when the caller did not say (or sent a generic binary type); otherwise the declared media type, normalised.
    private static string? Declared(string? contentType)
    {
        var mediaType = contentType?.Split(';')[0].Trim().ToLowerInvariant();
        return mediaType switch
        {
            null or "" or "application/octet-stream" => null,
            "image/jpg" or "image/pjpeg" => Jpeg,
            _ => mediaType,
        };
    }
}
