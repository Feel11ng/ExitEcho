using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO.Compression;
using System.Runtime.InteropServices;

namespace ExitEcho.App;

public sealed partial class SignalArt
{
    // Both WritePixels and UpdateSubresource copy synchronously.
    // Keep just one decoded image alive while constructing a scene.
    private sealed class Tile : IDisposable
    {
        internal readonly int Left, Top, Width, Height;
        internal readonly nint Pixels;

        internal unsafe Tile(int mode, int index)
        {
            using var input = new BinaryReader(typeof(SignalArt).Assembly
                .GetManifestResourceStream($"Motion.{mode}-{index}.br") ?? throw new InvalidDataException());
            Left = input.ReadInt32();
            Top = input.ReadInt32();
            Width = input.ReadInt32();
            Height = input.ReadInt32();
            if (Left < 0 || Top < 0 || Width <= 0 || Height <= 0 ||
                Width > (index < 4 ? 1056 : 600) - Left || Height > 440 - Top)
                throw new InvalidDataException();
            using var decoder = new BrotliStream(input.BaseStream, CompressionMode.Decompress);
            int length = Width * Height * 4;
            Pixels = Marshal.AllocHGlobal(length);
            try { decoder.ReadExactly(new Span<byte>((void*)Pixels, length)); }
            catch { Dispose(); throw; }
        }

        // WPF rounds fractional destination rectangles. Restore the original
        // transparent margin here so that bilinear sampling stays pixel-exact.
        internal BitmapSource WaveImage()
        {
            var result = new WriteableBitmap(1056,440,192,192,PixelFormats.Pbgra32,null);
            result.WritePixels(new Int32Rect(0,0,Width,Height),Pixels,Width*Height*4,Width*4,Left,Top);
            result.Freeze();
            return result;
        }

        public void Dispose() => Marshal.FreeHGlobal(Pixels);
    }
}
