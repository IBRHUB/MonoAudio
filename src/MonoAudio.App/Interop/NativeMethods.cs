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

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        internal int X;
        internal int Y;
    }

    [LibraryImport("user32.dll", EntryPoint = "GetCursorPos")]
    private static partial int GetCursorPos(out NativePoint point);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(nint window, uint attribute,
                                                      ref uint value, uint valueSize);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static partial nint GetWindowLongPtr(nint window, int index);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static partial nint SetWindowLongPtr(nint window, int index, nint value);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(nint window, nint insertAfter, int x, int y,
                                              int width, int height, uint flags);

    internal static void GetCursorPosition(out Windows.Graphics.PointInt32 point)
    {
        point = GetCursorPos(out NativePoint native) != 0
            ? new Windows.Graphics.PointInt32(native.X, native.Y)
            : default;
    }

    internal static void UseRoundedWindowCorners(nint window)
    {
        const int WindowStyle = -16;
        const long Caption = 0x00C00000;
        const long ThickFrame = 0x00040000;
        const long Popup = unchecked((long)0x80000000);
        const uint FrameChangedNoMoveOrResize = 0x0037;
        const uint DwmWindowCornerPreference = 33;
        const uint DwmBorderColor = 34;
        const uint Round = 2;
        const uint ColorNone = 0xFFFFFFFE;

        long style = GetWindowLongPtr(window, WindowStyle).ToInt64();
        style = (style & ~(Caption | ThickFrame)) | Popup;
        _ = SetWindowLongPtr(window, WindowStyle, (nint)style);
        _ = SetWindowPos(window, 0, 0, 0, 0, 0, FrameChangedNoMoveOrResize);

        uint preference = Round;
        _ = DwmSetWindowAttribute(window, DwmWindowCornerPreference, ref preference, sizeof(uint));
        uint borderColor = ColorNone;
        _ = DwmSetWindowAttribute(window, DwmBorderColor, ref borderColor, sizeof(uint));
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
    internal static partial int UpdateTrayIcon(string tooltip, uint active, uint enabled);

    [LibraryImport(LibraryName, EntryPoint = "MonoAudio_DestroyTrayIcon")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvStdcall)])]
    internal static partial void DestroyTrayIcon();
}
