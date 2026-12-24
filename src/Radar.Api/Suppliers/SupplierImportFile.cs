using FvIntegrityAi.Chassis.Errors;

namespace Radar.Api.Suppliers;

/// <summary>Checks an uploaded file before it is opened: name, media type and size.</summary>
public static class SupplierImportFile
{
    private static readonly string[] AcceptedContentTypes = [SupplierTemplate.ContentType, "application/octet-stream", "application/zip", "application/x-zip-compressed"];

    /// <summary>Rejects what is not an .xlsx file or exceeds the size limit.</summary>
    /// <param name="fileName">Name of the file.</param>
    /// <param name="contentType">Media type sent by the caller.</param>
    /// <param name="length">Size in bytes.</param>
    /// <param name="options">The limits.</param>
    /// <exception cref="DomainException">The file is not acceptable.</exception>
    public static void Check(string? fileName, string? contentType, long length, SupplierOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (string.IsNullOrWhiteSpace(fileName) || !fileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
        {
            throw new DomainException(RadarErrors.SupplierImportInvalid, "Send an Excel file with the .xlsx extension.");
        }

        var mediaType = contentType?.Split(';')[0].Trim();
        if (!AcceptedContentTypes.Contains(mediaType, StringComparer.OrdinalIgnoreCase))
        {
            throw new DomainException(RadarErrors.SupplierImportInvalid, $"The content type '{mediaType}' is not accepted; use {SupplierTemplate.ContentType}.");
        }

        if (length == 0)
        {
            throw new DomainException(RadarErrors.SupplierImportInvalid, "The file is empty.");
        }

        if (length > options.MaxImportFileBytes)
        {
            throw new DomainException(RadarErrors.SupplierImportTooLarge, $"The file is larger than {options.MaxImportFileBytes} bytes.");
        }
    }
}
