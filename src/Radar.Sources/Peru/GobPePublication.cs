namespace Radar.Sources.Peru;

/// <summary>One result of the gob.pe search: a news release, resolution, regulation or report.</summary>
/// <param name="Id">Identifier of the result on gob.pe.</param>
/// <param name="Title">Title of the publication.</param>
/// <param name="Path">Path of the publication on gob.pe (or an absolute address).</param>
/// <param name="Institution">Institution that published it.</param>
/// <param name="Kind">Kind of publication, e.g. <c>Resoluciones</c> or <c>Nota de prensa</c>.</param>
/// <param name="PublishedOn">Publication date, when it could be read.</param>
/// <param name="Excerpt">Fragment of the text that gob.pe shows in the result.</param>
public sealed record GobPePublication(string Id, string Title, string Path, string? Institution, string? Kind, DateOnly? PublishedOn, string? Excerpt)
{
    /// <summary>Absolute address of the publication.</summary>
    public string Url(string baseUrl) => Path.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? Path : baseUrl + (Path.StartsWith('/') ? Path : "/" + Path);
}
