using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace MonoAudio.App.Interop;

internal static partial class NativeMethods
{
    private const string LibraryName = "MonoAudio.Native.dll";

    [StructLayout(LayoutKind.Sequential)]
    internal struct EndpointInfo
    {
        internal nint Id;
        internal nint FriendlyName;
        internal uint State;
        internal uint ChannelCount;
        internal uint SampleRate;
        internal uint IsDefaultMultimedia;
        internal uint IsDefaultCommunications;
        internal uint SupportStatus;
    }

    [LibraryImport(LibraryName, EntryPoint = "MonoAudio_Initialize")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    internal static partial int Initialize(nint callback, nint context);

    [LibraryImport(LibraryName, EntryPoint = "MonoAudio_Shutdown")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    internal static partial void Shutdown();

    [LibraryImport(LibraryName, EntryPoint = "MonoAudio_EnumerateRenderEndpoints")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    internal static partial int EnumerateRenderEndpoints(out nint endpoints, out uint count);

    [LibraryImport(LibraryName, EntryPoint = "MonoAudio_FreeEndpointInfos")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    internal static partial void FreeEndpointInfos(nint endpoints, uint count);

    [LibraryImport(LibraryName, EntryPoint = "MonoAudio_CreateTrayIcon", StringMarshalling = StringMarshalling.Utf16)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    internal static partial int CreateTrayIcon(string tooltip, nint callback, nint context);

    [LibraryImport(LibraryName, EntryPoint = "MonoAudio_UpdateTrayIcon", StringMarshalling = StringMarshalling.Utf16)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    internal static partial int UpdateTrayIcon(string tooltip, uint active);

    [LibraryImport(LibraryName, EntryPoint = "MonoAudio_DestroyTrayIcon")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    internal static partial void DestroyTrayIcon();
}
