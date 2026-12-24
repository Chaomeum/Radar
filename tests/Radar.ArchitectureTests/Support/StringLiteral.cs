namespace Radar.ArchitectureTests.Support;

/// <summary>A string literal of a C# file, with the line where it starts and whether it is the message of a logging call.</summary>
internal sealed record StringLiteral(int Line, string Text, bool IsLogMessage);
