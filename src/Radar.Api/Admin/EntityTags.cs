using FvIntegrityAi.Chassis.Errors;

namespace Radar.Api.Admin;

/// <summary>
/// Entity tags of the administration resources: the row version is the strong <c>ETag</c> and <c>If-Match</c> is an optional
/// precondition (without it the change goes through, as before), so two administrators do not overwrite each other silently.
/// </summary>
public static class EntityTags
{
    /// <summary>The version of a row as the text the views carry.</summary>
    /// <param name="rowVersion">The <c>rowversion</c> of the row.</param>
    /// <returns>Lowercase hexadecimal.</returns>
    public static string Version(byte[] rowVersion)
    {
        ArgumentNullException.ThrowIfNull(rowVersion);
        return Convert.ToHexStringLower(rowVersion);
    }

    /// <summary>The value of the <c>ETag</c> header for a version.</summary>
    /// <param name="version">The version of a view.</param>
    /// <returns>The quoted tag.</returns>
    public static string Header(string version) => $"\"{version}\"";

    /// <summary>Checks the <c>If-Match</c> header against the current version of the row.</summary>
    /// <param name="ifMatch">The header; null, empty or <c>*</c> mean no precondition.</param>
    /// <param name="currentVersion">The <c>rowversion</c> as loaded.</param>
    /// <returns>Whether the caller sent a precondition.</returns>
    /// <exception cref="DomainException">The tag does not match the current version (412).</exception>
    public static bool Check(string? ifMatch, byte[] currentVersion)
    {
        var tag = ifMatch?.Trim();
        if (string.IsNullOrEmpty(tag) || tag == "*")
        {
            return false;
        }

        var expected = tag.StartsWith("W/", StringComparison.Ordinal) ? tag[2..] : tag;
        if (expected.Trim('"') != Version(currentVersion))
        {
            throw Stale(precondition: true);
        }

        return true;
    }

    /// <summary>The error for a row that changed since it was read.</summary>
    /// <param name="precondition">Whether the caller sent <c>If-Match</c>.</param>
    /// <returns>412 when there was a precondition, 409 otherwise (two changes raced).</returns>
    public static DomainException Stale(bool precondition) => precondition
        ? new DomainException(RadarErrors.PreconditionFailed, "The resource changed since you read it: read it again and retry with its new ETag.")
        : new DomainException(RadarErrors.CodeConflict, "Another request changed the resource at the same time; try again.");
}
