using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace ExitEcho.Update;

// The trusted updater is installed separately. A release cannot replace it,
// add new file names, change channels, run commands or supply a destination.
internal sealed class Bundle
{
    internal static readonly string[] Common = ["ExitEcho.UI.exe","D3DCompiler_47_cor3.dll",
        "PenImc_cor3.dll","PresentationNative_cor3.dll","wpfgfx_cor3.dll","vcruntime140_cor3.dll",
        "README.md","LICENSE","CHANGELOG.md","THIRD_PARTY_NOTICES.md"];
    private readonly string[] files;
    private readonly string home, data, arch;
    internal Bundle(string folder,string platform)
    {
        home=folder;
        data=Path.Combine(home,"Maintenance");
        arch=platform;
        files=arch switch
        {
            "x64"=>[..Common,"ExitEcho.Motion.dll","ExitEcho.exe"],
            "x86"=>[..Common,"ExitEcho.exe"],
            _=>throw new InvalidDataException()
        };
    }

    internal string Local(string name)=>Path.Combine(data,name);
    internal bool Enabled=>File.Exists(Local("enabled"));
    internal bool Ready=>File.Exists(Local("ready.txt"));
    private static Version Installed(string file)
    {
        var info=FileVersionInfo.GetVersionInfo(file);
        return new Version(info.FileMajorPart,info.FileMinorPart,info.FileBuildPart);
    }

    internal (Version version,string digest) Verify(string text)
    {
        var p=text.Trim().Split('|');
        if(text.Length>2048 || p.Length!=5 || p[0]!="ExitEcho-bundle-v1" || p[2]!=arch ||
            !Version.TryParse(p[1],out var v) || v.Build<0 || v.Revision!=-1 || p[1]!=v.ToString() ||
            p[3].Length!=64 || !p[3].All(char.IsAsciiHexDigit)) throw new InvalidDataException();
        using var key=RSA.Create();
        using var input=new StreamReader(typeof(Bundle).Assembly.GetManifestResourceStream("UpdateKey")!);
        key.ImportSubjectPublicKeyInfo(Convert.FromBase64String(input.ReadToEnd()),out _);
        if(!key.VerifyData(Encoding.ASCII.GetBytes(string.Join("|",p,0,4)),Convert.FromBase64String(p[4]),
            HashAlgorithmName.SHA256,RSASignaturePadding.Pss)) throw new InvalidDataException();
        return (v,p[3]);
    }

    private Version Current=>Installed(Path.Combine(home,"ExitEcho.exe"));
    private const int MaxDownload=256*1024*1024;
    internal async Task Check(HttpClient client,CancellationToken cancel)
    {
        if(!Enabled || Ready) return;
        var stamp=Local("checked");
        var age=DateTime.UtcNow-File.GetLastWriteTimeUtc(stamp);
        if(age>=TimeSpan.Zero && age<TimeSpan.FromHours(23)) return;
        const string url="https://github.com/Feel11ng/ExitEcho/releases/latest/download/ExitEcho-";
        client.MaxResponseContentBufferSize=2048;
        client.DefaultRequestHeaders.UserAgent.ParseAdd("ExitEcho-Maintenance");
        var manifest=await client.GetStringAsync($"{url}{arch}.bundle",cancel);
        var (version,digest)=Verify(manifest);
        if(version>Current && Enabled)
        {
            using var response=await client.GetAsync($"{url}{arch}.zip",HttpCompletionOption.ResponseHeadersRead,cancel);
            response.EnsureSuccessStatusCode();
            using var source=await response.Content.ReadAsStreamAsync(cancel);
            string tmp=Local("package.tmp");
            try
            {
                using(var output=new FileStream(tmp,FileMode.Create,FileAccess.ReadWrite,FileShare.None))
                {
                    byte[] buffer=new byte[65536];
                    int n;
                    while((n=await source.ReadAsync(buffer,cancel))>0)
                    {
                        if(output.Length+n>MaxDownload || !Enabled) throw new InvalidDataException();
                        await output.WriteAsync(buffer.AsMemory(0,n),cancel);
                    }
                    output.Position=0;
                    if(Convert.ToHexString(SHA256.HashData(output))!=digest) throw new InvalidDataException();
                }
                if(!Enabled)return;
                File.Move(tmp,Local("package.zip"),true);
                File.WriteAllText(Local("ready.tmp"),manifest);
                File.Move(Local("ready.tmp"),Local("ready.txt"),true);
            }
            finally { File.Delete(tmp); }
        }
        File.WriteAllText(stamp,version.ToString());
    }

    internal void Recover()
    {
        if(!File.Exists(Local("transaction")))return;
        foreach(var name in files.Reverse())
        {
            string backup=Local(name+".old");
            if(File.Exists(backup)) File.Move(backup,Path.Combine(home,name),true);
        }
        File.Delete(Local("transaction"));
    }

    internal void Apply()
    {
        Recover();
        if(!Enabled || !Ready)return;
        if(new FileInfo(Local("ready.txt")).Length>2048)throw new InvalidDataException();
        var (version,hash)=Verify(File.ReadAllText(Local("ready.txt")));
        if(version<=Current){Discard();return;}
        try
        {
            using(var stream=File.OpenRead(Local("package.zip")))
            {
                if(stream.Length>MaxDownload || Convert.ToHexString(SHA256.HashData(stream))!=hash)
                    throw new InvalidDataException();
                stream.Position=0;
                using var zip=new ZipArchive(stream,ZipArchiveMode.Read);
                var allowed=files.ToHashSet(StringComparer.Ordinal);
                long remaining=512L*1024*1024;
                foreach(var entry in zip.Entries)
                {
                    if(!allowed.Remove(entry.FullName) || entry.Length>remaining)throw new InvalidDataException();
                    remaining-=entry.Length;
                    entry.ExtractToFile(Local(entry.FullName+".new"),true);
                }
                if(allowed.Count!=0 || Installed(Local("ExitEcho.exe.new"))!=version ||
                    Installed(Local("ExitEcho.UI.exe.new"))!=version)throw new InvalidDataException();
            }
            if(!Enabled)return;
            foreach(var name in files) File.Delete(Local(name+".old"));
            File.WriteAllText(Local("transaction"),version.ToString());
            try
            {
                foreach(var name in files)
                {
                    if(!Enabled)throw new OperationCanceledException();
                    File.Replace(Local(name+".new"),Path.Combine(home,name),Local(name+".old"));
                }
                File.Delete(Local("transaction"));
            }
            catch { Recover();throw; }
            Discard();
            foreach(var name in files)File.Delete(Local(name+".old"));
        }
        finally { foreach(var name in files) File.Delete(Local(name+".new")); }
    }

    internal void Discard()
    {
        File.Delete(Local("ready.txt"));
        File.Delete(Local("package.zip"));
        File.Delete(Local("checked"));
    }
}
