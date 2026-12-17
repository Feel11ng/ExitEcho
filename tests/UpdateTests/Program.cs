using ExitEcho.Update;
using System.Net;
using System.Security.Cryptography;

static string Hash(string path)
{
    using var file=File.OpenRead(path);
    return Convert.ToHexString(SHA256.HashData(file));
}
static void Pass(bool ok,string label)
{
    if(!ok) throw new Exception(label);
    Console.WriteLine("PASS "+label);
}
foreach(var arch in new[]{"x64","x86"})
{
    var home=Path.Combine("work","stage-"+Guid.NewGuid().ToString("N"));
    var previous=Path.Combine("release","ExitEcho-v0.9.18-win-"+arch);
    var current=Path.Combine("release","ExitEcho-v1.0.0-win-"+arch);
    Directory.CreateDirectory(Path.Combine(home,"Maintenance"));
    var originals=Directory.GetFiles(previous).ToDictionary(p=>Path.GetFileName(p),Hash);
    foreach(var name in originals.Keys) File.Copy(Path.Combine(previous,name),Path.Combine(home,name));
    bool Original()=>originals.All(p=>Hash(Path.Combine(home,p.Key))==p.Value);
    var b=new Bundle(home,arch);
    var manifest=File.ReadAllText($"release/setup-1.0.0/ExitEcho-{arch}.bundle").Trim();
    var zip=$"release/setup-1.0.0/ExitEcho-{arch}.zip";
    async Task<int> Check(string text,string path)
    {
        var mock=new Delivery(text,path,arch);
        using var client=new HttpClient(mock);
        await b.Check(client,default);
        return mock.Calls;
    }
    Console.WriteLine(arch);
    Pass(await Check(manifest,zip)==0,"no network without consent");
    File.WriteAllText(b.Local("enabled"),"1");
    foreach(var bad in new[]{manifest.Replace("|1.0.0|","|2.0.0|"),manifest.Replace(arch,"arm64"),"bad"})
    {
        try{b.Verify(bad);throw new Exception("accepted tampered data");}catch(InvalidDataException){}
    }
    Pass(Original(),"bad version signature, wrong platform and malformed manifest rejected");
    try{await Check(manifest,Path.Combine(home,"LICENSE"));throw new Exception("bad hash");}
    catch(InvalidDataException){}
    Pass(!b.Ready && Original(),"damaged download rejected");
    Pass(await Check(manifest,zip)==2 && b.Ready && Original(),"signed download staged without live replacement");
    File.Delete(b.Local("enabled"));
    b.Apply();
    Pass(Original(),"withdrawn consent blocks commit");
    File.WriteAllText(b.Local("enabled"),"1");
    using(var file=File.OpenWrite(b.Local("package.zip")))file.SetLength(1024);
    try{b.Apply();throw new Exception("changed package");}catch(InvalidDataException){}
    Pass(Original(),"staged bytes reverified at commit");
    b.Discard();
    await Check(manifest,zip);
    using(var held=File.Open(Path.Combine(home,"D3DCompiler_47_cor3.dll"),FileMode.Open,FileAccess.Read,FileShare.None))
    {
        try{b.Apply();throw new Exception("lock not detected");}catch(IOException){}
    }
    Pass(Original() && !File.Exists(b.Local("transaction")),"rollback after second file locked");
    var fileName="README.md";
    File.WriteAllText(b.Local("transaction"),"test");
    File.Move(Path.Combine(home,fileName),b.Local(fileName+".old"));
    File.WriteAllText(Path.Combine(home,fileName),"partial");
    b.Recover();
    Pass(Original(),"recovered interrupted transaction");
    b.Apply();
    Pass(!b.Ready && Directory.GetFiles(current).All(p=>Hash(p)==Hash(Path.Combine(home,Path.GetFileName(p)))),"0.9.18 -> 1.0.0 every installed file verified");
    Pass(await Check(manifest,zip)==1 && !b.Ready && await Check(manifest,zip)==0,"no reinstall and no repeated fetch");
}
sealed class Delivery(string text,string zip,string arch):HttpMessageHandler
{
    internal int Calls;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken cancel)
    {
        string suffix=++Calls==1?"bundle":"zip";
        if(req.RequestUri!.AbsoluteUri!=$"https://github.com/Feel11ng/ExitEcho/releases/latest/download/ExitEcho-{arch}.{suffix}")throw new Exception("unexpected URL");
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content=Calls==1?new StringContent(text):new StreamContent(File.OpenRead(zip))
        });
    }
}
