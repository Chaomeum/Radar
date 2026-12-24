namespace Radar.Api.Infrastructure.Security;

/// <summary>
/// Opens an action to callers that authenticate with an API key (ADR 0013). Without it every action answers 403
/// <c>API_KEY_NOT_ALLOWED</c> to a key. Only mark actions whose data is already limited to the application of the key.
/// </summary>
[AttributeUsage(AttributeTargets.Method, Inherited = false)]
public sealed class ApiKeyAccessAttribute : Attribute;
