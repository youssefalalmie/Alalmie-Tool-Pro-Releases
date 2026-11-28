using System.Net.Http;
using System.Net.Http.Json;
namespace Alalmie.Tool.Licensing;
public sealed class LicenseClient(HttpClient http, Uri endpoint)
{
    public sealed record Entitlement(bool Active, DateTimeOffset? ExpiresAt, string? Plan);
    public async Task<Entitlement> CheckAsync(string accessToken, string installationId, CancellationToken ct=default)
    {
        if(endpoint.Scheme!="https") throw new InvalidOperationException("HTTPS required.");
        using var request=new HttpRequestMessage(HttpMethod.Post,endpoint);
        request.Headers.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",accessToken);
        request.Content=JsonContent.Create(new { installationId });
        using var response=await http.SendAsync(request,ct);
        response.EnsureSuccessStatusCode();
        var result=await response.Content.ReadFromJsonAsync<Entitlement>(cancellationToken:ct);
        if(result is null || !result.Active || result.ExpiresAt is null || result.ExpiresAt <= DateTimeOffset.UtcNow) return new(false,null,null);
        return result;
    }
}