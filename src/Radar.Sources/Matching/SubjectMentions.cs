using System.Text.RegularExpressions;
using Radar.Contracts;

namespace Radar.Sources.Matching;

/// <param name="Score">Score of the best window, from 0 to 1.</param>
/// <param name="Snippets">Sentences or lines that reach the minimum score.</param>
public sealed record SubjectMentions(decimal Score, IReadOnlyList<string> Snippets)
{
    public static SubjectMentions None { get; } = new(0, []);
}
