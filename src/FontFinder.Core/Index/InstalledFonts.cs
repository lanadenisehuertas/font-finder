using System.Runtime.InteropServices;
using SharpGen.Runtime;
using Vortice.DirectWrite;

namespace FontFinder.Core.Index;

/// <summary>Asks Windows which fonts it has active for this user, including ones other apps have activated.</summary>
public static class InstalledFonts
{
    public static HashSet<string> Paths()
    {
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var factory = DWrite.DWriteCreateFactory<IDWriteFactory3>(FactoryType.Isolated);
        using var set = factory.SystemFontSet;
        for (var i = 0u; i < set.FontCount; i++)
        {
            try
            {
                using var face = set.GetFontFaceReference(i);
                if (face.Locality != Locality.Local) continue;
                using var file = face.FontFile;
                using var loader = file.Loader;
                using var local = (loader as ComObject)?.QueryInterfaceOrNull<IDWriteLocalFontFileLoader>();
                if (local is null) continue;
                var key = file.GetReferenceKey();
                unsafe
                {
                    fixed (byte* k = MemoryMarshal.AsBytes(key))
                    {
                        var length = local.GetFilePathLengthFromKey((IntPtr)k, (uint)key.Length);
                        var buffer = new char[length + 1];
                        fixed (char* b = buffer) local.GetFilePathFromKey((IntPtr)k, (uint)key.Length, (IntPtr)b, length + 1);
                        paths.Add(System.IO.Path.GetFullPath(new string(buffer, 0, (int)length)));
                    }
                }
            }
            catch (SharpGenException) { }
        }
        return paths;
    }
}
