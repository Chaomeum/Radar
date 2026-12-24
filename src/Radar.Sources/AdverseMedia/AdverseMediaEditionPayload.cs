using Radar.Contracts;
using Radar.Sources.Classification;

namespace Radar.Sources.AdverseMedia;

/// <param name="Country">Country the edition applies to; null for every country.</param>
/// <param name="Market">Market of the provider, e.g. <c>es-PE</c>.</param>
/// <param name="Language">Language of the articles.</param>
/// <param name="Url">URL of the first page consulted.</param>
/// <param name="Pages">Pages of results read.</param>
/// <param name="ArticleCount">Articles returned, all pages together.</param>
/// <param name="Error">Why the edition failed, if it did.</param>
/// <param name="Provider">One of <see cref="NewsProviders"/>.</param>
/// <param name="ErrorCode">The <see cref="SearchErrorCodes"/> code when the edition returned nothing, e.g. <c>RateLimited</c>.</param>
public sealed record AdverseMediaEditionPayload(string? Country, string Market, string Language, string Url, int Pages, int ArticleCount, string? Error, string Provider = NewsProviders.Bing, string? ErrorCode = null);
