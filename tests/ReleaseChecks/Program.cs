using System.IO;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;

var type=typeof(ExitEcho.App.App).Assembly.GetType("ExitEcho.App.ReleaseCheck")!;
const BindingFlags flags=BindingFlags.Static|BindingFlags.NonPublic;
var verify=type.GetMethod("Verify",flags)!;
var latest=type.GetMethod("Latest",flags)!;
var root=args[0];
foreach(var arch in new[]{"x64","x86"})
{
    var feed=File.ReadAllText(Path.Combine(root,$"ExitEcho-{arch}.feed")).Trim();
    using var file=File.OpenRead(Path.Combine(root,$"ExitEcho-Setup-{arch}.exe"));
    if(feed.Split('|')[2]!=Convert.ToHexString(SHA256.HashData(file))) throw new Exception("package hash");
    var expected=(Version)verify.Invoke(null,[feed,arch])!;
    Console.WriteLine($"PASS {arch} version {expected} signature and package SHA-256");
    void Reject(string data,string machine)
    {
        try { verify.Invoke(null,[data,machine]); }
        catch(TargetInvocationException ex) when(ex.InnerException is InvalidDataException or FormatException){return;}
        throw new Exception("accepted tampered data");
    }
    Reject("9.9.9"+feed[feed.IndexOf('|')..],arch);
    Reject(feed,arch=="x64"?"x86":"x64");
    Reject(feed[..^8]+"!!!!!!!!",arch);
    Console.WriteLine("PASS tampered version, architecture and signature refused");
    if(arch!=(Environment.Is64BitProcess?"x64":"x86"))continue;
    var handler=new Mock(feed);
    var cache=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".feed");
    try
    {
        for(int i=0;i<2;i++)
        {
            using var client=new HttpClient(handler,false);
            var result=await (Task<Version?>)latest.Invoke(null,[client,cache])!;
            var current=type.Assembly.GetName().Version!;
            bool newer=expected>new Version(current.Major,current.Minor,current.Build);
            if(result!=(newer ? expected : null))throw new Exception("comparison failed");
        }
        if(handler.Calls!=1)throw new Exception("cache failed");
        Console.WriteLine("PASS version comparison and cache, one simulated request");
    }
    finally {File.Delete(cache);}
}
sealed class Mock(string body) : HttpMessageHandler
{
    internal int Calls;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancel)
    {
        if(request.RequestUri!.Host!="github.com" || request.RequestUri.Scheme!="https") throw new Exception("endpoint");
        Calls++;
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content=new StringContent(body) });
    }
}
