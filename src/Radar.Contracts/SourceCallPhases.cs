namespace Radar.Contracts;

/// <summary>The step of an attempt of a <see cref="SourceCallEvent"/> at which it failed.</summary>
public static class SourceCallPhases
{
    public const string Dns = "Dns";
    public const string Connect = "Connect";
    public const string Tls = "Tls";

    /// <summary>Sending the request and waiting for the first byte of the answer.</summary>
    public const string Request = "Request";

    /// <summary>Reading the answer, or its HTTP status.</summary>
    public const string Response = "Response";

    /// <summary>Interpreting the answer.</summary>
    public const string Parse = "Parse";
}
