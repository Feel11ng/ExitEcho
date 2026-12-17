using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace ExitEcho.Core;

public enum SignatureState { Unavailable, Missing, Unverified, Verified }

public sealed record FileReport(string? Description, string? Company, string? Version,
    string? Signer, SignatureState Signature)
{
    public static FileReport Inspect(string? path)
    {
        var unavailable = new FileReport(null, null, null, null, SignatureState.Unavailable);
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) ||
            path.StartsWith(@"\\") || !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return unavailable;
        try
        {
            if (new DriveInfo(Path.GetPathRoot(path)!).DriveType == DriveType.Network) return unavailable;
            using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            var info = FileVersionInfo.GetVersionInfo(path);
            var result = Trust(path, stream.SafeFileHandle.DangerousGetHandle(), out var signer);
            var state = result == 0 ? SignatureState.Verified :
                result == unchecked((int)0x800B0100) && signer == null ? SignatureState.Missing : SignatureState.Unverified;
            return new(Clean(info.FileDescription) ?? Clean(info.ProductName), Clean(info.CompanyName),
                Clean(info.FileVersion), Clean(signer), state);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or
            System.ComponentModel.Win32Exception or NotSupportedException or BadImageFormatException or CryptographicException or InvalidOperationException)
        { return unavailable; }
    }

    private static string? Clean(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        return new string(input.Where(c => !char.IsControl(c) && char.GetUnicodeCategory(c) !=
            System.Globalization.UnicodeCategory.Format).Take(240).ToArray()).Trim();
    }

    // Embedded Authenticode only. No UI, online retrieval or revocation requests.
    private static int Trust(string path, nint handle, out string? signer)
    {
        var policy = new Guid("00AAC56B-CD44-11D0-8CC2-00C04FC295EE");
        var file = new FileData { Size = (uint)Marshal.SizeOf<FileData>(), Handle = handle };
        var data = new TrustData { Size = (uint)Marshal.SizeOf<TrustData>(), Ui = 2,
            Choice = 1, Action = 1, Flags = 0x1000 | 0x10, File = Marshal.AllocHGlobal(Marshal.SizeOf<FileData>()) };
        try
        {
            file.Path = Marshal.StringToHGlobalUni(path);
            Marshal.StructureToPtr(file, data.File, false);
            signer = null;
            var result = WinVerifyTrust(-1, ref policy, ref data);
            var provider = data.State == 0 ? 0 : WTHelperProvDataFromStateData(data.State);
            var chain = provider == 0 ? 0 : WTHelperGetProvSignerFromChain(provider, 0, false, 0);
            var cert = chain == 0 ? 0 : WTHelperGetProvCertFromChain(chain, 0);
            // CRYPT_PROVIDER_CERT starts with cbStruct followed by a CERT_CONTEXT pointer.
            var context = cert == 0 ? 0 : Marshal.ReadIntPtr(cert, IntPtr.Size);
            if (context != 0)
            {
                using var leaf = new X509Certificate2(context);
                signer = leaf.GetNameInfo(X509NameType.SimpleName, false);
                var org = leaf.SubjectName.EnumerateRelativeDistinguishedNames()
                    .FirstOrDefault(n => !n.HasMultipleElements && n.GetSingleElementType().Value == "2.5.4.10")?.GetSingleElementValue();
                if (!string.IsNullOrWhiteSpace(org) && org != signer) signer = org + " · " + signer;
            }
            return result;
        }
        finally
        {
            if (data.State != 0)
            {
                data.Action = 2;
                WinVerifyTrust(-1, ref policy, ref data);
            }
            Marshal.FreeHGlobal(file.Path);
            Marshal.FreeHGlobal(data.File);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileData { public uint Size; public nint Path, Handle, Subject; }

    [StructLayout(LayoutKind.Sequential)]
    private struct TrustData
    {
        public uint Size;
        public nint Policy, Sip;
        public uint Ui, Revocation, Choice;
        public nint File;
        public uint Action;
        public nint State, Url;
        public uint Flags, Context;
        public nint Settings;
    }

    [DllImport("wintrust")] private static extern nint WTHelperProvDataFromStateData(nint state);
    [DllImport("wintrust")] private static extern nint WTHelperGetProvSignerFromChain(nint provider, uint index, bool counter, uint counterIndex);
    [DllImport("wintrust")] private static extern nint WTHelperGetProvCertFromChain(nint chain, uint index);
    [DllImport("wintrust", ExactSpelling = true)]
    private static extern int WinVerifyTrust(nint window, ref Guid policy, ref TrustData data);
}
