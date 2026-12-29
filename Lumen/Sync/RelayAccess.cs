using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;

namespace Lumen;

public sealed record RelayAccess(string Server,string Room,string Remove)
{
    internal const string Invalid="Проверьте HTTPS-адрес сервера и код доступа.";
    internal const string Unavailable="Сервер недоступен. Проверьте адрес и соединение.";
    internal static readonly HttpClient Http=new(new SocketsHttpHandler
    {
        AllowAutoRedirect=false,UseCookies=false,AutomaticDecompression=DecompressionMethods.None,
        PooledConnectionLifetime=TimeSpan.FromMinutes(5)
    }){Timeout=TimeSpan.FromSeconds(25)};

    internal static string Address(string value,bool loopback)
    {
        if(value.Length>180||!Uri.TryCreate(value.Trim(),UriKind.Absolute,out var address)||
            address.UserInfo!=""||address.Fragment!=""||address.Query!=""||address.AbsolutePath!="/"||
            address.Scheme!=Uri.UriSchemeHttps&&!(loopback&&address.Scheme==Uri.UriSchemeHttp&&address.IsLoopback)||
            loopback&&!address.IsLoopback)throw new InvalidDataException(Invalid);
        return address.GetLeftPart(UriPartial.Authority);
    }

    internal static bool ValidToken(string? value)=>value?.Length==64&&value.All(char.IsAsciiHexDigitLower);
    internal bool Valid(bool loopback)=>Address(Server,loopback)==Server&&ValidToken(Room)&&(Remove==""||ValidToken(Remove));

    internal HttpRequestMessage Request(HttpMethod method,string path)
    {
        var request=new HttpRequestMessage(method,Server+path);
        request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",Room);
        request.Headers.CacheControl=new CacheControlHeaderValue{NoStore=true};
        return request;
    }

    internal static async Task<RelayAccess> CreateAsync(string url,string setup,bool family,bool loopback,CancellationToken cancel)
    {
        string server=Address(url,loopback);
        setup=setup.Trim();
        if(setup.Length is <32 or >256||setup.Any(c=>c<'!'||c>'~'))throw new InvalidDataException(Invalid);
        using var request=new HttpRequestMessage(HttpMethod.Post,server+"/v1/create/"+(family?"family":"journal"));
        request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",setup);
        using var result=await Http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,cancel);
        if(!result.IsSuccessStatusCode)throw new InvalidDataException(Invalid);
        var bytes=await ReadAsync(result,129,cancel);
        string[] pair=Encoding.ASCII.GetString(bytes).Split(' ');
        if(pair.Length!=2||!ValidToken(pair[0])||!ValidToken(pair[1]))throw new InvalidDataException(Invalid);
        return new RelayAccess(server,pair[0],pair[1]);
    }

    internal static async Task<byte[]> ReadAsync(HttpResponseMessage response,int max,CancellationToken cancel)
    {
        if(response.Content.Headers.ContentLength>max)throw new InvalidDataException(Invalid);
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(cancel);
        deadline.CancelAfter(TimeSpan.FromSeconds(20));
        await using var input=await response.Content.ReadAsStreamAsync(deadline.Token);
        using var output=new MemoryStream();
        var chunk=new byte[Math.Min(max,65536)];
        int read;
        while((read=await input.ReadAsync(chunk,deadline.Token))>0)
        {
            if(output.Length+read>max)throw new InvalidDataException(Invalid);
            output.Write(chunk,0,read);
        }
        return output.ToArray();
    }

    internal async Task DeleteAsync(CancellationToken cancel)
    {
        if(!ValidToken(Remove))throw new InvalidOperationException(Invalid);
        using var request=Request(HttpMethod.Delete,"/v1/room");
        request.Headers.TryAddWithoutValidation("Lumen-Owner",Remove);
        using var response=await Http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,cancel);
        if(!response.IsSuccessStatusCode&&response.StatusCode!=HttpStatusCode.NotFound)throw new IOException(Unavailable);
    }

    // Avoid accidental exposure in exceptions and logging.
    public override string ToString()=>"RelayAccess (private)";
}
