using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Net.Http.Headers;

namespace Radar.Api.Admin;

/// <summary>Adds the <c>ETag</c> header to the responses that carry a versioned administration view.</summary>
public sealed class EntityTagFilter : IResultFilter
{
    /// <inheritdoc />
    public void OnResultExecuting(ResultExecutingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var version = (context.Result as Microsoft.AspNetCore.Mvc.ObjectResult)?.Value switch
        {
            TenantAdminView view => view.Version,
            ApplicationAdminView view => view.Version,
            SourceAdminView view => view.Version,
            UserView view => view.Version,
            _ => null,
        };
        if (!string.IsNullOrEmpty(version))
        {
            context.HttpContext.Response.Headers[HeaderNames.ETag] = EntityTags.Header(version);
        }
    }

    /// <inheritdoc />
    public void OnResultExecuted(ResultExecutedContext context)
    {
    }
}
