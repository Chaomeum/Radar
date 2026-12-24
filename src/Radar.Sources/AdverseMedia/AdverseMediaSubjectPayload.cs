using Radar.Contracts;
using Radar.Sources.Classification;

namespace Radar.Sources.AdverseMedia;

/// <param name="Name">Name as received.</param>
/// <param name="SearchName">Name searched in the news (without the legal form of companies).</param>
/// <param name="Type">Company or Person.</param>
/// <param name="Country">Country of the subject.</param>
public sealed record AdverseMediaSubjectPayload(string Name, string SearchName, SubjectType Type, string? Country);
