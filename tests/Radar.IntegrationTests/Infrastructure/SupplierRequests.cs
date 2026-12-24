using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace Radar.IntegrationTests.Infrastructure;

/// <summary>Builds the requests of the suppliers API as a development caller.</summary>
public static class SupplierRequests
{
    private const string XlsxType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    /// <summary>A multipart upload of an .xlsx file.</summary>
    public static HttpRequestMessage Import(string application, string tenant, byte[] file, string fileName = "suppliers.xlsx", string contentType = XlsxType)
    {
        var part = new ByteArrayContent(file);
        part.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/suppliers/import") { Content = new MultipartFormDataContent { { part, "file", fileName } } };
        AddCaller(request, application, tenant);
        return request;
    }

    /// <summary>A request with a JSON body.</summary>
    public static HttpRequestMessage Json(HttpMethod method, string application, string tenant, string path, object body, string? idempotencyKey = null)
    {
        var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
        AddCaller(request, application, tenant);
        if (idempotencyKey is not null)
        {
            request.Headers.Add("Idempotency-Key", idempotencyKey);
        }

        return request;
    }

    private static void AddCaller(HttpRequestMessage request, string application, string tenant)
    {
        request.Headers.Add("X-Radar-Application", application);
        request.Headers.Add("X-Radar-Tenant", tenant);
        request.Headers.Add("X-Radar-Roles", "Screenings.Create,Screenings.Read");
    }
}
