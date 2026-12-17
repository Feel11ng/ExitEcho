using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Windows;

namespace ExitEcho.App;

// Metadata only. A feed cannot supply a URL or command to the client.
internal static class ReleaseCheck
{
    internal const string Releases = "https://github.com/Feel11ng/ExitEcho/releases/latest";
    internal static string Arch => Environment.Is64BitProcess ? "x64" : "x86";

    internal static Version Verify(string text, string arch)
    {
        var fields=text.Trim().Split('|');
        if(fields.Length!=4 || fields[1]!=arch || fields[2].Length!=64 ||
            !fields[2].All(char.IsAsciiHexDigit) || !Version.TryParse(fields[0],out var version) ||
            version.Build<0 || version.Revision!=-1 || fields[0]!=version.ToString())
            throw new InvalidDataException();
        using var rsa=RSA.Create();
        using var source=new StreamReader(typeof(ReleaseCheck).Assembly.GetManifestResourceStream("UpdateKey")!);
        rsa.ImportSubjectPublicKeyInfo(Convert.FromBase64String(source.ReadToEnd()),out _);
        if (!rsa.VerifyData(Encoding.ASCII.GetBytes(string.Join("|",fields,0,3)),Convert.FromBase64String(fields[3]),
            HashAlgorithmName.SHA256,RSASignaturePadding.Pss)) throw new InvalidDataException();
        return version;
    }

    internal static async Task<string> FetchFeed(HttpClient client, CancellationToken token)
    {
        for (int attempt = 0; ; attempt++)
        {
            try { return await client.GetStringAsync($"{Releases}/download/ExitEcho-{Arch}.feed", token); }
            catch (OperationCanceledException) when (!token.IsCancellationRequested && attempt < 2)
            {
                await Task.Delay(TimeSpan.FromSeconds(attempt == 0 ? 1 : 3), token);
            }
        }
    }

    internal static async Task<Version?> Latest(HttpClient client, string path, CancellationToken token = default)
    {
        var cache=new FileInfo(path);
        string text;
        if(cache.Exists && cache.Length<=4096 && cache.LastWriteTimeUtc<=DateTime.UtcNow &&
            cache.LastWriteTimeUtc>DateTime.UtcNow.AddDays(-1))
        {
            text=await File.ReadAllTextAsync(path);
        }
        else
        {
            client.MaxResponseContentBufferSize=4096;
            client.DefaultRequestHeaders.UserAgent.ParseAdd("ExitEcho-ReleaseCheck");
            text=await FetchFeed(client, token);
            Verify(text,Arch);
            Directory.CreateDirectory(cache.DirectoryName!);
            await File.WriteAllTextAsync(path,text);
        }
        var latest=Verify(text,Arch);
        var current=typeof(ReleaseCheck).Assembly.GetName().Version!;
        return latest>new Version(current.Major,current.Minor,current.Build) ? latest : null;
    }
}

public partial class App
{
    private static string MaintenanceFile(string name) => Path.Combine(AppContext.BaseDirectory,"Maintenance",name);
    internal bool CanAutoUpdate => _host.Native && File.Exists(MaintenanceFile("ExitEcho.Update.exe"));
    internal bool AutoUpdateEnabled => File.Exists(MaintenanceFile("enabled"));
    internal void SetAutoUpdate(bool enabled)
    {
        if(!CanAutoUpdate)return;
        try
        {
            if(enabled)
            {
                File.WriteAllText(MaintenanceFile("enabled"),"1");
                NativeChannel.Send("A");
            }
            else
            {
                foreach(var file in new[]{"enabled","ready.txt","checked","package.zip"})
                    File.Delete(MaintenanceFile(file));
            }
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
        {
            System.Windows.MessageBox.Show(Localization.Loc.Format("SettingsSaveFailed",ex.Message),"ExitEcho");
        }
    }

    private CancellationTokenSource? _feedRequest;
    private bool _checking;
    private DateTime _nextCheck;
    internal Version? Available {get; private set;}

    internal void SetChecks(bool value)
    {
        _settings.CheckUpdates=value;
        SaveSettings();
        if (!value) { Available=null; _feedRequest?.Cancel(); }
        _nextCheck=default;
        CheckReleases();
    }

    private async void CheckReleases()
    {
        if (_settings.CheckUpdates && !_checking && DateTime.UtcNow>=_nextCheck)
        {
            _checking=true;
            _nextCheck=DateTime.UtcNow.AddHours(1);
            try
            {
                using var http=new HttpClient { Timeout=TimeSpan.FromSeconds(10) };
                _feedRequest=new CancellationTokenSource();
                var found=await ReleaseCheck.Latest(http,SettingsStore.ReleaseCache,_feedRequest.Token);
                if (_settings.CheckUpdates) Available=found;
            }
            catch(Exception e) when (e is IOException or UnauthorizedAccessException or HttpRequestException
                or OperationCanceledException or InvalidDataException or FormatException or CryptographicException)
            { System.Diagnostics.Debug.WriteLine(e.Message); }
            finally { _feedRequest?.Dispose(); _feedRequest=null; _checking=false; }
        }
        if(_main!=null) _main.ReleaseDot.Visibility=Available==null ? Visibility.Collapsed : Visibility.Visible;
        _settingsWindow?.RefreshRelease();
    }
}
