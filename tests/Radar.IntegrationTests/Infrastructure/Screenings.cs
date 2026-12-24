using System.Net.Http.Json;

namespace Radar.IntegrationTests.Infrastructure;

/// <summary>Builds the requests of the screenings API as a development caller (application and tenant by header).</summary>
public static class Screenings
{
    /// <summary>A <c>POST /api/v1/screenings</c> of a company in Peru.</summary>
    public static HttpRequestMessage Create(string application, string tenant, string name, string externalReference, string type = "Company")
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/screenings")
        {
            Content = JsonContent.Create(new
            {
                externalReference,
                subject = new { name, type, country = "PE", taxId = "20100070970" },
            }),
        };
        AddCaller(request, application, tenant);
        return request;
    }

    /// <summary>A GET as the application, acting for the tenant.</summary>
    public static HttpRequestMessage Get(string application, string tenant, string path)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        AddCaller(request, application, tenant);
        return request;
    }

    private static void AddCaller(HttpRequestMessage request, string application, string tenant)
    {
        request.Headers.Add("X-Radar-Application", application);
        request.Headers.Add("X-Radar-Tenant", tenant);
        // A consumer application, without Tenants.Manage: it can only act for the tenants linked to it.
        request.Headers.Add("X-Radar-Roles", "Screenings.Create,Screenings.Read");
    }
}
