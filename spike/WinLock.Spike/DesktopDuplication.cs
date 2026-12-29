using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace WinLock.Spike;

/// <summary>
/// Capture d'un moniteur par DXGI Desktop Duplication, appelé par index de vtable :
/// trois appels COM ne justifient pas une dépendance.
/// </summary>
internal static unsafe class DesktopDuplication
{
    private const int WaitTimeout = unchecked((int)0x887A0027);
    private const int NotFound = unchecked((int)0x887A0002);

    private static readonly Guid Factory1Id = new("770aae78-f26f-4dba-a829-253c83d1b387");
    private static readonly Guid Output1Id = new("00cddea8-939b-4b83-a340-a685226666cc");
    private static readonly Guid Texture2DId = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c");

    [StructLayout(LayoutKind.Sequential)]
    private struct OutputDescription
    {
        public fixed char DeviceName[32];
        public NativeMethods.Rect Coordinates;
        public int AttachedToDesktop;
        public int Rotation;
        public nint Monitor;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FrameInfo
    {
        public long LastPresentTime;
        public long LastMouseUpdateTime;
        public uint AccumulatedFrames;
        public int RectsCoalesced;
        public int ProtectedContentMaskedOut;
        public NativeMethods.Point PointerPosition;
        public int PointerVisible;
        public uint TotalMetadataBufferSize;
        public uint PointerShapeBufferSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TextureDescription
    {
        public uint Width;
        public uint Height;
        public uint MipLevels;
        public uint ArraySize;
        public uint Format;
        public uint SampleCount;
        public uint SampleQuality;
        public uint Usage;
        public uint BindFlags;
        public uint CpuAccessFlags;
        public uint MiscFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MappedData
    {
        public byte* Data;
        public uint RowPitch;
        public uint DepthPitch;
    }

    public static Bitmap Capture(nint monitor)
    {
        Check(NativeMethods.CreateDXGIFactory1(in Factory1Id, out var factory), "CreateDXGIFactory1");
        nint adapter = 0, output = 0, output1 = 0, device = 0, context = 0, duplication = 0;
        try
        {
            (adapter, output) = FindOutput(factory, monitor);
            output1 = QueryInterface(output, Output1Id);

            // La carte graphique doit être celle du moniteur, sinon DuplicateOutput échoue sur un PC hybride.
            Check(NativeMethods.D3D11CreateDevice(adapter, 0, 0, 0, 0, 0, 7, out device, out _, out context), "D3D11CreateDevice");
            nint created;
            Check(((delegate* unmanaged<nint, nint, nint*, int>)Method(output1, 22))(output1, device, &created), "DuplicateOutput");
            duplication = created;
            return CaptureFrame(duplication, device, context);
        }
        finally
        {
            Release(duplication);
            Release(context);
            Release(device);
            Release(output1);
            Release(output);
            Release(adapter);
            Release(factory);
        }
    }

    private static (nint Adapter, nint Output) FindOutput(nint factory, nint monitor)
    {
        for (uint a = 0; ; a++)
        {
            nint adapter;
            var result = ((delegate* unmanaged<nint, uint, nint*, int>)Method(factory, 12))(factory, a, &adapter);
            if (result == NotFound)
            {
                throw new InvalidOperationException("Moniteur introuvable dans DXGI.");
            }

            Check(result, "EnumAdapters1");
            for (uint o = 0; ; o++)
            {
                nint output;
                if (((delegate* unmanaged<nint, uint, nint*, int>)Method(adapter, 7))(adapter, o, &output) < 0)
                {
                    break;
                }

                OutputDescription description;
                var described = ((delegate* unmanaged<nint, OutputDescription*, int>)Method(output, 7))(output, &description);
                if (described >= 0 && description.Monitor == monitor)
                {
                    return (adapter, output);
                }

                Release(output);
            }

            Release(adapter);
        }
    }

    private static Bitmap CaptureFrame(nint duplication, nint device, nint context)
    {
        // La première image peut n'être qu'un déplacement de curseur : attendre une image présentée.
        for (var attempt = 0; attempt < 20; attempt++)
        {
            FrameInfo info;
            nint resource;
            var result = ((delegate* unmanaged<nint, uint, FrameInfo*, nint*, int>)Method(duplication, 8))(duplication, 100, &info, &resource);
            if (result == WaitTimeout)
            {
                continue;
            }

            Check(result, "AcquireNextFrame");
            try
            {
                if (info.LastPresentTime != 0)
                {
                    return CopyToBitmap(resource, device, context);
                }
            }
            finally
            {
                Release(resource);
                _ = ((delegate* unmanaged<nint, int>)Method(duplication, 14))(duplication);
            }
        }

        throw new TimeoutException("Aucune image présentée en 2 s.");
    }

    private static Bitmap CopyToBitmap(nint resource, nint device, nint context)
    {
        const uint usageStaging = 3;
        const uint cpuAccessRead = 0x20000;
        const uint mapRead = 1;

        nint staging = 0;
        var texture = QueryInterface(resource, Texture2DId);
        try
        {
            TextureDescription description;
            ((delegate* unmanaged<nint, TextureDescription*, void>)Method(texture, 10))(texture, &description);
            description.Usage = usageStaging;
            description.BindFlags = 0;
            description.CpuAccessFlags = cpuAccessRead;
            description.MiscFlags = 0;

            nint created;
            Check(((delegate* unmanaged<nint, TextureDescription*, void*, nint*, int>)Method(device, 5))(device, &description, null, &created), "CreateTexture2D");
            staging = created;
            ((delegate* unmanaged<nint, nint, nint, void>)Method(context, 47))(context, staging, texture);

            MappedData mapped;
            Check(((delegate* unmanaged<nint, nint, uint, uint, uint, MappedData*, int>)Method(context, 14))(context, staging, 0, mapRead, 0, &mapped), "Map");
            try
            {
                return ToBitmap(mapped, (int)description.Width, (int)description.Height);
            }
            finally
            {
                ((delegate* unmanaged<nint, nint, uint, void>)Method(context, 15))(context, staging, 0);
            }
        }
        finally
        {
            Release(staging);
            Release(texture);
        }
    }

    private static Bitmap ToBitmap(MappedData mapped, int width, int height)
    {
        var bitmap = new Bitmap(width, height, PixelFormat.Format32bppRgb);
        var bits = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
        try
        {
            for (var y = 0; y < height; y++)
            {
                var source = mapped.Data + ((long)y * mapped.RowPitch);
                var target = (byte*)bits.Scan0 + ((long)y * bits.Stride);
                Buffer.MemoryCopy(source, target, width * 4L, width * 4L);
            }
        }
        finally
        {
            bitmap.UnlockBits(bits);
        }

        return bitmap;
    }

    private static void* Method(nint instance, int index) => (*(void***)instance)[index];

    private static nint QueryInterface(nint instance, Guid id)
    {
        Check(Marshal.QueryInterface(instance, in id, out var result), "QueryInterface");
        return result;
    }

    private static void Release(nint instance)
    {
        if (instance != 0)
        {
            _ = Marshal.Release(instance);
        }
    }

    private static void Check(int result, string call)
    {
        if (result < 0)
        {
            throw new InvalidOperationException($"{call} a échoué (0x{result:X8}).");
        }
    }
}
