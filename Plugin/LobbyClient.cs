using System.Net.Http.Json;
using Poolshark.Core;

namespace Poolshark;

internal sealed class LobbyClient : IDisposable
{
    private readonly HttpClient http=new() {Timeout=TimeSpan.FromSeconds(50)};
    private static Uri Address(string root,string path)
    {
        if(!Uri.TryCreate(root,UriKind.Absolute,out var uri) ||
           !(uri.Scheme=="wss" || uri.Scheme=="ws"&&uri.IsLoopback) ||
           uri.UserInfo.Length>0 || uri.Query.Length>0 || uri.Fragment.Length>0)
            throw new InvalidOperationException("Invalid relay URL.");
        var builder=new UriBuilder(uri) { Scheme=uri.Scheme=="wss"?"https":"http",
            Port=uri.IsDefaultPort?-1:uri.Port,Path=uri.AbsolutePath.TrimEnd('/')+path };
        return builder.Uri;
    }

    public async Task<LobbyTable[]> List(string root) =>
        await http.GetFromJsonAsync<LobbyTable[]>(Address(root,"/lobby")) ?? [];

    public async Task<GuestTicket> Enter(string root,string? code,LobbyRequest input)
    {
        if(code is not null && (code.Length!=16||!code.All(Uri.IsHexDigit)))
            throw new InvalidOperationException("Invalid table code.");
        using var response=await http.PostAsJsonAsync(Address(root,code is null?"/lobby":$"/lobby/{code.ToLowerInvariant()}/join"),input);
        if(response.StatusCode==System.Net.HttpStatusCode.Conflict) throw new InvalidOperationException("This role is full. Try spectating.");
        if(response.StatusCode==System.Net.HttpStatusCode.NotFound) throw new InvalidOperationException("Table expired or public lobby is not enabled on this relay.");
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<GuestTicket>() ?? throw new InvalidOperationException("No guest ticket received.");
    }
    public void Dispose()=>http.Dispose();
}
