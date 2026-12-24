using System.Text.Json;
using Radar.Api.Domain.Screening;
using Radar.Contracts;

namespace Radar.Api.Screening;

/// <summary>What one source answered for the subject.</summary>
public sealed record SourceResultView(
    string Source,
    string SourceName,
    string Category,
    SearchStatus Status,
    bool FromCache,
    string? ErrorCode,
    string? ErrorMessage,
    ResultView? Result);
