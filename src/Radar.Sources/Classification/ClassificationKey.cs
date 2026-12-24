using System.Security.Cryptography;
using System.Text.Json;
using Radar.Contracts;

namespace Radar.Sources.Classification;

/// <summary>
/// The key of a classification (ADR 0012, point 4): the SHA-256 of everything the classifier receives except the screening
/// date (the subject as received, the article and its fragments), of the version of the classifier and of the fingerprint of
/// the taxonomy sent. Two requests with the same key get the same classification, unless a five-year limit of the criteria
/// falls between their screening dates.
/// </summary>
public static class ClassificationKey
{
    /// <summary>The key of <paramref name="request"/> for the classifier <paramref name="classifierVersion"/>, as 64 lowercase hex digits.</summary>
    public static string Compute(RiskClassificationRequest request, string classifierVersion)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(classifierVersion);
        var input = new
        {
            classifier = classifierVersion,
            taxonomy = TaxonomyFingerprint(request.Categories),
            subject = request.Subject,
            article = request.Article,
        };
        return Hash(JsonSerializer.SerializeToUtf8Bytes(input, ContractJson.Options));
    }

    /// <summary>The SHA-256 of the risk taxonomy sent to the classifier, with its terms.</summary>
    public static string TaxonomyFingerprint(IReadOnlyList<RiskCategoryDescriptor> categories) =>
        Hash(JsonSerializer.SerializeToUtf8Bytes(categories, ContractJson.Options));

    private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
}
