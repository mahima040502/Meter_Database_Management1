using System.Net.Http.Headers;
using System.Security.Claims;

namespace MDMS.Web.Services.ApiClient;

public sealed class JwtForwardingHandler(IHttpContextAccessor accessor) : DelegatingHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellationToken)
    {
        var token=accessor.HttpContext?.User.FindFirstValue("mdms_access_token");
        if(!string.IsNullOrWhiteSpace(token))request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",token);
        return base.SendAsync(request,cancellationToken);
    }
}
