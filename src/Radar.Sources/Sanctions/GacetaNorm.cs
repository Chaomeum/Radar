namespace Radar.Sources.Sanctions;

/// <summary>A norm of an official gazette as a search results page describes it.</summary>
/// <param name="Title">Type and number of the norm.</param>
/// <param name="Summary">Opening text of the norm.</param>
/// <param name="PublishedOn">Publication date.</param>
/// <param name="Url">Link to the norm.</param>
public sealed record GacetaNorm(string Title, string Summary, DateOnly? PublishedOn, string Url);
