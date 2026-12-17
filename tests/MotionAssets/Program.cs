using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ExitEcho.App;

// Run from the repository root with --write to regenerate the checked-in layers.
static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        const BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic;
        var wave = typeof(SignalArt).GetMethod("RenderWave", flags)!;
        var sprite = typeof(SignalArt).GetMethod("Sprite", flags)!;
        var canvas = new RenderTargetBitmap(1056,440,192,192,PixelFormats.Pbgra32);
        for (int mode=0; mode<3; mode++)
        for (int i=0; i<(mode==0?4:mode==1?6:5); i++)
        {
            canvas.Clear();
            BitmapSource image = canvas;
            if (i<4) wave.Invoke(null,[canvas,mode,i]);
            else image = (BitmapSource)sprite.Invoke(null,[mode==2?2:i-4])!;
            int w=image.PixelWidth,h=image.PixelHeight;
            var raw = new int[w*h];
            image.CopyPixels(raw,4*w,0);
            int l=w,t=h,r=0,b=0;
            for (int y=0;y<h;y++)
            for (int x=0;x<w;x++) if(raw[y*w+x]!=0)
            {
                l=Math.Min(l,x); r=Math.Max(r,x+1);
                t=Math.Min(t,y); b=Math.Max(b,y+1);
            }
            // Transparent guard pixels for filtering along the new boundaries.
            l=Math.Max(0,l-4); t=Math.Max(0,t-4);
            r=Math.Min(w,r+4); b=Math.Min(h,b+4);
            var file=$"ExitEcho.App/Motion/{mode}-{i}.br";
            if(args is ["--write"])
            {
                using var output=new BinaryWriter(File.Create(file));
                output.Write(l); output.Write(t); output.Write(r-l); output.Write(b-t);
                using var encoder=new BrotliStream(output.BaseStream,CompressionLevel.Optimal);
                for(int y=t;y<b;y++) encoder.Write(System.Runtime.InteropServices.MemoryMarshal.AsBytes(raw.AsSpan(y*w+l,r-l)));
            }
            using var input=new BinaryReader(File.OpenRead(file));
            if(input.ReadInt32()!=l || input.ReadInt32()!=t || input.ReadInt32()!=r-l || input.ReadInt32()!=b-t) throw new InvalidDataException(file);
            using var decoder=new BrotliStream(input.BaseStream,CompressionMode.Decompress);
            var restored=new byte[w*h*4];
            for(int y=t;y<b;y++) decoder.ReadExactly(restored.AsSpan((y*w+l)*4,(r-l)*4));
            if(!System.Runtime.InteropServices.MemoryMarshal.AsBytes(raw.AsSpan()).SequenceEqual(restored)) throw new InvalidDataException(file);
            Console.WriteLine($"{mode}-{i} {Convert.ToHexString(SHA256.HashData(restored))} {w*h} {(r-l)*(b-t)}");
        }
    }
}
