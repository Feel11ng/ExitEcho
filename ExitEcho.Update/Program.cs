using ExitEcho.Update;
using System.Diagnostics;
using System.Security.Cryptography;

if(args is not (["check"] or ["recover"] or ["apply",_])) return 2;
var root=Directory.GetParent(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory))!;
var bundle=new Bundle(root.FullName,Environment.Is64BitProcess?"x64":"x86");
try
{
    if(args is ["apply",var text])
    {
        if(!int.TryParse(text,out var pid))return 2;
        try
        {
            using var host=Process.GetProcessById(pid);
            if(!host.WaitForExit(15000))return 3;
        }
        catch(ArgumentException) { }
    }
    using var maintenance=new Mutex(true,@"Local\ExitEcho.Maintenance",out bool first);
    if(!first)return 3;
    if(args[0]=="check")
    {
        using var limit=new CancellationTokenSource(TimeSpan.FromMinutes(5));
        using var http=new HttpClient();
        bundle.Check(http,limit.Token).GetAwaiter().GetResult();
    }
    else
    {
        using var idle=new Mutex(true,@"Local\ExitEcho.Gui",out bool free);
        if(!free)return 3;
        if(args[0]=="recover") bundle.Recover();
        else bundle.Apply();
    }
    File.Delete(bundle.Local("error.txt"));
    return 0;
}
catch(Exception ex) when(ex is IOException or InvalidDataException or CryptographicException or FormatException
    or InvalidOperationException or UnauthorizedAccessException or HttpRequestException or OperationCanceledException
    or System.ComponentModel.Win32Exception or ArgumentException)
{
    try
    {
        if(ex is InvalidDataException or CryptographicException or FormatException) bundle.Discard();
        File.WriteAllText(bundle.Local("error.txt"),ex.GetType().Name);
    }
    catch(Exception) { }
    return 1;
}
