using Radar.ArchitectureTests.Support;

namespace Radar.ArchitectureTests.Architecture;

/// <summary>The portal's nginx serves the agreed security headers, throttles the API, compresses text and caches hashed files for good while index.html is never cached.</summary>
public sealed class PortalNginxTests
{
    private static string Read(string file) => File.ReadAllText(Path.Combine(SourceFiles.RepositoryRoot(), "web", file));

    [Theory]
    [InlineData("Content-Security-Policy")]
    [InlineData("X-Content-Type-Options")]
    [InlineData("X-Frame-Options")]
    [InlineData("Referrer-Policy")]
    [InlineData("Strict-Transport-Security")]
    public void the_portal_sends_the_security_header(string header)
    {
        Assert.Contains($"add_header {header} ", Read("security-headers.conf"));
    }

    [Fact]
    public void every_location_that_adds_a_header_repeats_the_security_headers()
    {
        // nginx drops the headers of the server block in a location that has its own add_header.
        var template = Read("nginx.conf.template");
        var locations = template.Split("location ", StringSplitOptions.RemoveEmptyEntries).Skip(1);

        Codebase.AssertNone(
            locations.Where(block => block.Contains("add_header", StringComparison.Ordinal) && !block.Contains("security-headers.conf", StringComparison.Ordinal)).Select(block => block.Split('{')[0].Trim()),
            "these locations set a header and would lose the security headers");
    }

    [Fact]
    public void the_api_is_rate_limited_with_429_and_the_static_files_are_compressed_and_cached()
    {
        var template = Read("nginx.conf.template");

        Assert.Contains("limit_req_status 429;", template);
        Assert.Contains("gzip on;", template);
        Assert.Contains("immutable", template);
        Assert.Contains("add_header Cache-Control \"no-cache\"", template);
    }

    [Fact]
    public void only_the_static_mockups_may_be_framed_and_only_by_the_portal()
    {
        var template = Read("nginx.conf.template");
        var headers = Read("security-headers.conf");

        Assert.Contains("add_header X-Frame-Options $radar_frame_options always;", headers);
        Assert.Contains("frame-ancestors $radar_frame_ancestors;", headers);
        Assert.Contains("map $uri $radar_frame_options {\n    default        DENY;\n    ~^/maquetas/   SAMEORIGIN;\n}", template.ReplaceLineEndings("\n"));
        Assert.Contains("map $uri $radar_frame_ancestors {\n    default        \"'none'\";\n    ~^/maquetas/   \"'self'\";\n}", template.ReplaceLineEndings("\n"));
    }

    [Fact]
    public void the_dockerfile_ships_the_headers_the_template_includes()
    {
        Assert.Contains("security-headers.conf /etc/nginx/radar/security-headers.conf", Read("Dockerfile"));
        Assert.Contains("include /etc/nginx/radar/security-headers.conf;", Read("nginx.conf.template"));
    }
}
