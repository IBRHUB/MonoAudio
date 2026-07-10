using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace MonoAudio.App.Interop;

internal static partial class NativeMethods
{
    internal const string LibraryName = "MonoAudio.Native.dll";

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
    internal static partial int UpdateTrayIcon(string tooltip, uint monoEnabled, uint followDefault);

    [LibraryImport(LibraryName, EntryPoint = "MonoAudio_DestroyTrayIcon")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    internal static partial void DestroyTrayIcon();

    [StructLayout(LayoutKind.Sequential)]
    internal struct RouterSnapshot
    {
        internal uint State;
        internal int LastError;
        internal ulong CapturedFrames;
        internal ulong RenderedFrames;
        internal ulong UnderrunFrames;
        internal ulong OverrunFrames;
        internal uint RingFillFrames;
        internal uint SampleRate;
    }

    [LibraryImport(LibraryName, EntryPoint = "MonoAudio_RouterStart", StringMarshalling = StringMarshalling.Utf16)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    internal static partial int RouterStart(string sourceEndpointId, string targetEndpointId);

    [LibraryImport(LibraryName, EntryPoint = "MonoAudio_RouterStop")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    internal static partial void RouterStop();

    [LibraryImport(LibraryName, EntryPoint = "MonoAudio_RouterSetParameters")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    internal static partial void RouterSetParameters(uint monoEnabled, float balance);

    [LibraryImport(LibraryName, EntryPoint = "MonoAudio_RouterGetSnapshot")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    internal static partial RouterSnapshot RouterGetSnapshot();
}
