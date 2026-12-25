#if !BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !WINDOWS && !MACOS
using System.Diagnostics;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace System.Drawing.Internals;

/// <summary>
/// Captures the desktop screen on Wayland sessions (Linux and FreeBSD: GNOME, KDE Plasma, wlroots/Sway/Hyprland)
/// natively via <c>libdbus-1.so.3</c> and <c>org.freedesktop.portal.Screenshot</c> with zero CLI subprocesses.
/// </summary>
internal static class WaylandScreenCapture
{
    private const string DbusLib = "libdbus-1";
    private const int DbusBusSession = 0;
    private const int DbusMessageTypeSignal = 4;
    private const int DbusTypeBoolean = 'b';
    private const int DbusTypeUint32 = 'u';
    private const int DbusTypeString = 's';
    private const int DbusTypeVariant = 'v';
    private const int DbusTypeArray = 'a';
    private const int DbusTypeDictEntry = 'e';

    public static SKBitmap Capture(int sourceX, int sourceY, int width, int height)
    {
        ReadOnlySpan<string> dbusCandidates =
        [
            "libdbus-1.so.3",
            "libdbus-1.so",
        ];

        if (!UnixNativeLibraryResolver.TryLoadFirst(dbusCandidates, out nint lib))
        {
            throw new PlatformNotSupportedException("libdbus-1 is not available for Wayland screen capture.");
        }

        if (!HasRequiredExports(lib))
        {
            throw new PlatformNotSupportedException("Required libdbus-1 exports are unavailable for Wayland screen capture.");
        }

        UnixDllImportResolver.Register(DbusLib, lib);

        DbusError err = default;
        DbusErrorInit(ref err);

        nint conn = DbusBusGetPrivate(DbusBusSession, ref err);
        if (conn == 0)
        {
            DbusErrorFree(ref err);
            throw new PlatformNotSupportedException("Failed to connect to the D-Bus session bus for Wayland screen capture.");
        }

        try
        {
            nint uniqueNamePtr = DbusBusGetUniqueName(conn);
            string uniqueName = uniqueNamePtr != 0 ? (Marshal.PtrToStringUTF8(uniqueNamePtr) ?? string.Empty) : string.Empty;
            string senderToken = uniqueName.TrimStart(':').Replace('.', '_');
            string handleToken = $"skia_{Guid.NewGuid():N}";
            string requestPath = $"/org/freedesktop/portal/desktop/request/{senderToken}/{handleToken}";

            string matchRule = $"type='signal',interface='org.freedesktop.portal.Request',member='Response',path='{requestPath}'";
            AddMatch(conn, matchRule, ref err);

            nint reply = SendScreenshotRequest(conn, handleToken, ref err);
            if (reply == 0)
            {
                DbusErrorFree(ref err);
                throw new PlatformNotSupportedException("org.freedesktop.portal.Screenshot call failed.");
            }

            DbusMessageUnref(reply);

            string? uri = WaitForScreenshotResponseUri(conn, requestPath, timeoutMs: 15000);
            if (string.IsNullOrWhiteSpace(uri))
            {
                throw new InvalidOperationException("Wayland screenshot portal did not return an image URI (canceled or timed out).");
            }

            return DecodeAndCropScreenshot(uri, sourceX, sourceY, width, height);
        }
        finally
        {
            DbusErrorFree(ref err);
            DbusConnectionClose(conn);
            DbusConnectionUnref(conn);
        }
    }

    private static bool HasRequiredExports(nint lib)
    {
        ReadOnlySpan<string> requiredSymbols =
        [
            "dbus_error_init",
            "dbus_error_free",
            "dbus_bus_get_private",
            "dbus_bus_get_unique_name",
            "dbus_bus_add_match",
            "dbus_connection_flush",
            "dbus_connection_close",
            "dbus_connection_unref",
            "dbus_connection_read_write",
            "dbus_connection_pop_message",
            "dbus_connection_send_with_reply_and_block",
            "dbus_message_new_method_call",
            "dbus_message_unref",
            "dbus_message_get_type",
            "dbus_message_get_path",
            "dbus_message_get_member",
            "dbus_message_iter_init",
            "dbus_message_iter_init_append",
            "dbus_message_iter_get_arg_type",
            "dbus_message_iter_get_basic",
            "dbus_message_iter_next",
            "dbus_message_iter_recurse",
            "dbus_message_iter_append_basic",
            "dbus_message_iter_open_container",
            "dbus_message_iter_close_container",
        ];

        for (int i = 0; i < requiredSymbols.Length; i++)
        {
            if (!NativeLibrary.TryGetExport(lib, requiredSymbols[i], out _))
            {
                return false;
            }
        }

        return true;
    }

    private static SKBitmap DecodeAndCropScreenshot(string uri, int sourceX, int sourceY, int width, int height)
    {
        string filePath = uri.StartsWith("file://", StringComparison.OrdinalIgnoreCase)
            ? new Uri(uri).LocalPath
            : uri;

        using SKBitmap? full = SKBitmap.Decode(filePath);
        if (full is null)
        {
            throw new InvalidOperationException("Failed to decode Wayland portal screenshot.");
        }

        var cropped = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Opaque);
        using (var canvas = new SKCanvas(cropped))
        {
            canvas.Clear(SKColors.Black);
            var srcRect = new SKRect(sourceX, sourceY, sourceX + width, sourceY + height);
            var dstRect = new SKRect(0, 0, width, height);
            using var skImg = SKImage.FromBitmap(full);
            canvas.DrawImage(skImg, srcRect, dstRect, new SKSamplingOptions(SKFilterMode.Nearest));
        }

        return cropped;
    }

    private static void AddMatch(nint conn, string rule, ref DbusError err)
    {
        nint rulePtr = Marshal.StringToCoTaskMemUTF8(rule);
        try
        {
            DbusBusAddMatch(conn, rulePtr, ref err);
            DbusConnectionFlush(conn);
        }
        finally
        {
            Marshal.FreeCoTaskMem(rulePtr);
        }
    }

    private static nint SendScreenshotRequest(nint conn, string handleToken, ref DbusError err)
    {
        nint destPtr = Marshal.StringToCoTaskMemUTF8("org.freedesktop.portal.Desktop");
        nint pathPtr = Marshal.StringToCoTaskMemUTF8("/org/freedesktop/portal/desktop");
        nint ifacePtr = Marshal.StringToCoTaskMemUTF8("org.freedesktop.portal.Screenshot");
        nint methodPtr = Marshal.StringToCoTaskMemUTF8("Screenshot");
        nint emptyStrPtr = Marshal.StringToCoTaskMemUTF8(string.Empty);
        nint dictSigPtr = Marshal.StringToCoTaskMemUTF8("{sv}");
        nint keyTokenPtr = Marshal.StringToCoTaskMemUTF8("handle_token");
        nint valTokenPtr = Marshal.StringToCoTaskMemUTF8(handleToken);
        nint keyInteractivePtr = Marshal.StringToCoTaskMemUTF8("interactive");
        nint sigStringPtr = Marshal.StringToCoTaskMemUTF8("s");
        nint sigBoolPtr = Marshal.StringToCoTaskMemUTF8("b");

        nint msg = 0;
        try
        {
            msg = DbusMessageNewMethodCall(destPtr, pathPtr, ifacePtr, methodPtr);
            if (msg == 0)
            {
                return 0;
            }

            DbusMessageIterInitAppend(msg, out DbusMessageIter iter);

            // Argument 1: parent_window = ""
            nint parentWin = emptyStrPtr;
            _ = DbusMessageIterAppendBasicPtr(ref iter, DbusTypeString, ref parentWin);

            // Argument 2: options = a{sv}
            _ = DbusMessageIterOpenContainer(ref iter, DbusTypeArray, dictSigPtr, out DbusMessageIter arrayIter);

            // "handle_token": variant(string)
            AppendDictString(ref arrayIter, keyTokenPtr, sigStringPtr, valTokenPtr);

            // "interactive": variant(bool false)
            AppendDictBool(ref arrayIter, keyInteractivePtr, sigBoolPtr, 0);

            _ = DbusMessageIterCloseContainer(ref iter, ref arrayIter);

            return DbusConnectionSendWithReplyAndBlock(conn, msg, 10000, ref err);
        }
        finally
        {
            if (msg != 0)
            {
                DbusMessageUnref(msg);
            }

            Marshal.FreeCoTaskMem(sigBoolPtr);
            Marshal.FreeCoTaskMem(sigStringPtr);
            Marshal.FreeCoTaskMem(keyInteractivePtr);
            Marshal.FreeCoTaskMem(valTokenPtr);
            Marshal.FreeCoTaskMem(keyTokenPtr);
            Marshal.FreeCoTaskMem(dictSigPtr);
            Marshal.FreeCoTaskMem(emptyStrPtr);
            Marshal.FreeCoTaskMem(methodPtr);
            Marshal.FreeCoTaskMem(ifacePtr);
            Marshal.FreeCoTaskMem(pathPtr);
            Marshal.FreeCoTaskMem(destPtr);
        }
    }

    private static void AppendDictString(ref DbusMessageIter arrayIter, nint keyPtr, nint sigStringPtr, nint valPtr)
    {
        _ = DbusMessageIterOpenContainer(ref arrayIter, DbusTypeDictEntry, 0, out DbusMessageIter entryIter);
        nint key = keyPtr;
        _ = DbusMessageIterAppendBasicPtr(ref entryIter, DbusTypeString, ref key);
        _ = DbusMessageIterOpenContainer(ref entryIter, DbusTypeVariant, sigStringPtr, out DbusMessageIter variantIter);
        nint val = valPtr;
        _ = DbusMessageIterAppendBasicPtr(ref variantIter, DbusTypeString, ref val);
        _ = DbusMessageIterCloseContainer(ref entryIter, ref variantIter);
        _ = DbusMessageIterCloseContainer(ref arrayIter, ref entryIter);
    }

    private static void AppendDictBool(ref DbusMessageIter arrayIter, nint keyPtr, nint sigBoolPtr, uint boolVal)
    {
        _ = DbusMessageIterOpenContainer(ref arrayIter, DbusTypeDictEntry, 0, out DbusMessageIter entryIter);
        nint key = keyPtr;
        _ = DbusMessageIterAppendBasicPtr(ref entryIter, DbusTypeString, ref key);
        _ = DbusMessageIterOpenContainer(ref entryIter, DbusTypeVariant, sigBoolPtr, out DbusMessageIter variantIter);
        uint val = boolVal;
        _ = DbusMessageIterAppendBasicUInt32(ref variantIter, DbusTypeBoolean, ref val);
        _ = DbusMessageIterCloseContainer(ref entryIter, ref variantIter);
        _ = DbusMessageIterCloseContainer(ref arrayIter, ref entryIter);
    }

    private static string? WaitForScreenshotResponseUri(nint conn, string expectedPath, int timeoutMs)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            if (DbusConnectionReadWrite(conn, 100) == 0)
            {
                return null;
            }

            if (TryReadResponseFromQueuedMessages(conn, expectedPath, out string? uri))
            {
                return uri;
            }
        }

        return null;
    }

    private static bool TryReadResponseFromQueuedMessages(nint conn, string expectedPath, out string? uri)
    {
        while (true)
        {
            nint msg = DbusConnectionPopMessage(conn);
            if (msg == 0)
            {
                uri = null;
                return false;
            }

            try
            {
                if (IsMatchingPortalResponse(msg, expectedPath))
                {
                    uri = ParsePortalResponseUri(msg);
                    return true;
                }
            }
            finally
            {
                DbusMessageUnref(msg);
            }
        }
    }

    private static bool IsMatchingPortalResponse(nint msg, string expectedPath)
    {
        if (DbusMessageGetType(msg) != DbusMessageTypeSignal)
        {
            return false;
        }

        nint pathPtr = DbusMessageGetPath(msg);
        string? path = pathPtr != 0 ? Marshal.PtrToStringUTF8(pathPtr) : null;
        if (!string.Equals(path, expectedPath, StringComparison.Ordinal))
        {
            return false;
        }

        nint memberPtr = DbusMessageGetMember(msg);
        string? member = memberPtr != 0 ? Marshal.PtrToStringUTF8(memberPtr) : null;
        return string.Equals(member, "Response", StringComparison.Ordinal);
    }

    private static string? ParsePortalResponseUri(nint msg)
    {
        if (DbusMessageIterInit(msg, out DbusMessageIter iter) == 0
            || DbusMessageIterGetArgType(ref iter) != DbusTypeUint32)
        {
            return null;
        }

        DbusMessageIterGetBasicUInt32(ref iter, out uint responseCode);
        if (responseCode != 0
            || DbusMessageIterNext(ref iter) == 0
            || DbusMessageIterGetArgType(ref iter) != DbusTypeArray)
        {
            return null;
        }

        DbusMessageIterRecurse(ref iter, out DbusMessageIter dictIter);
        while (DbusMessageIterGetArgType(ref dictIter) == DbusTypeDictEntry)
        {
            if (TryReadUriFromDictEntry(ref dictIter, out string? uri))
            {
                return uri;
            }

            if (DbusMessageIterNext(ref dictIter) == 0)
            {
                break;
            }
        }

        return null;
    }

    private static bool TryReadUriFromDictEntry(ref DbusMessageIter dictIter, out string? uri)
    {
        uri = null;
        DbusMessageIterRecurse(ref dictIter, out DbusMessageIter entryIter);
        if (DbusMessageIterGetArgType(ref entryIter) != DbusTypeString)
        {
            return false;
        }

        DbusMessageIterGetBasicPtr(ref entryIter, out nint keyPtr);
        string? key = keyPtr != 0 ? Marshal.PtrToStringUTF8(keyPtr) : null;
        if (!string.Equals(key, "uri", StringComparison.Ordinal)
            || DbusMessageIterNext(ref entryIter) == 0
            || DbusMessageIterGetArgType(ref entryIter) != DbusTypeVariant)
        {
            return false;
        }

        DbusMessageIterRecurse(ref entryIter, out DbusMessageIter varIter);
        if (DbusMessageIterGetArgType(ref varIter) != DbusTypeString)
        {
            return false;
        }

        DbusMessageIterGetBasicPtr(ref varIter, out nint uriPtr);
        uri = uriPtr != 0 ? Marshal.PtrToStringUTF8(uriPtr) : null;
        return true;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DbusError
    {
        public nint Name;
        public nint Message;
        public uint Dummies;
        public nint Padding1;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DbusMessageIter
    {
        public nint Dummy1;
        public nint Dummy2;
        public uint Dummy3;
        public int Dummy4;
        public int Dummy5;
        public int Dummy6;
        public int Dummy7;
        public int Dummy8;
        public int Dummy9;
        public int Dummy10;
        public int Dummy11;
        public int Pad1;
        public nint Pad2;
        public nint Pad3;
    }

    [DllImport(DbusLib, EntryPoint = "dbus_error_init", CallingConvention = CallingConvention.Cdecl)]
    private static extern void DbusErrorInit(ref DbusError error);

    [DllImport(DbusLib, EntryPoint = "dbus_error_free", CallingConvention = CallingConvention.Cdecl)]
    private static extern void DbusErrorFree(ref DbusError error);

    [DllImport(DbusLib, EntryPoint = "dbus_bus_get_private", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint DbusBusGetPrivate(int type, ref DbusError error);

    [DllImport(DbusLib, EntryPoint = "dbus_bus_get_unique_name", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint DbusBusGetUniqueName(nint connection);

    [DllImport(DbusLib, EntryPoint = "dbus_bus_add_match", CallingConvention = CallingConvention.Cdecl)]
    private static extern void DbusBusAddMatch(nint connection, nint rule, ref DbusError error);

    [DllImport(DbusLib, EntryPoint = "dbus_connection_flush", CallingConvention = CallingConvention.Cdecl)]
    private static extern void DbusConnectionFlush(nint connection);

    [DllImport(DbusLib, EntryPoint = "dbus_connection_close", CallingConvention = CallingConvention.Cdecl)]
    private static extern void DbusConnectionClose(nint connection);

    [DllImport(DbusLib, EntryPoint = "dbus_connection_unref", CallingConvention = CallingConvention.Cdecl)]
    private static extern void DbusConnectionUnref(nint connection);

    [DllImport(DbusLib, EntryPoint = "dbus_connection_read_write", CallingConvention = CallingConvention.Cdecl)]
    private static extern uint DbusConnectionReadWrite(nint connection, int timeoutMilliseconds);

    [DllImport(DbusLib, EntryPoint = "dbus_connection_pop_message", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint DbusConnectionPopMessage(nint connection);

    [DllImport(DbusLib, EntryPoint = "dbus_connection_send_with_reply_and_block", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint DbusConnectionSendWithReplyAndBlock(nint connection, nint message, int timeoutMilliseconds, ref DbusError error);

    [DllImport(DbusLib, EntryPoint = "dbus_message_new_method_call", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint DbusMessageNewMethodCall(nint destination, nint path, nint iface, nint method);

    [DllImport(DbusLib, EntryPoint = "dbus_message_unref", CallingConvention = CallingConvention.Cdecl)]
    private static extern void DbusMessageUnref(nint message);

    [DllImport(DbusLib, EntryPoint = "dbus_message_get_type", CallingConvention = CallingConvention.Cdecl)]
    private static extern int DbusMessageGetType(nint message);

    [DllImport(DbusLib, EntryPoint = "dbus_message_get_path", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint DbusMessageGetPath(nint message);

    [DllImport(DbusLib, EntryPoint = "dbus_message_get_member", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint DbusMessageGetMember(nint message);

    [DllImport(DbusLib, EntryPoint = "dbus_message_iter_init", CallingConvention = CallingConvention.Cdecl)]
    private static extern uint DbusMessageIterInit(nint message, out DbusMessageIter iter);

    [DllImport(DbusLib, EntryPoint = "dbus_message_iter_init_append", CallingConvention = CallingConvention.Cdecl)]
    private static extern void DbusMessageIterInitAppend(nint message, out DbusMessageIter iter);

    [DllImport(DbusLib, EntryPoint = "dbus_message_iter_get_arg_type", CallingConvention = CallingConvention.Cdecl)]
    private static extern int DbusMessageIterGetArgType(ref DbusMessageIter iter);

    [DllImport(DbusLib, EntryPoint = "dbus_message_iter_get_basic", CallingConvention = CallingConvention.Cdecl)]
    private static extern void DbusMessageIterGetBasicUInt32(ref DbusMessageIter iter, out uint value);

    [DllImport(DbusLib, EntryPoint = "dbus_message_iter_get_basic", CallingConvention = CallingConvention.Cdecl)]
    private static extern void DbusMessageIterGetBasicPtr(ref DbusMessageIter iter, out nint value);

    [DllImport(DbusLib, EntryPoint = "dbus_message_iter_next", CallingConvention = CallingConvention.Cdecl)]
    private static extern uint DbusMessageIterNext(ref DbusMessageIter iter);

    [DllImport(DbusLib, EntryPoint = "dbus_message_iter_recurse", CallingConvention = CallingConvention.Cdecl)]
    private static extern void DbusMessageIterRecurse(ref DbusMessageIter iter, out DbusMessageIter sub);

    [DllImport(DbusLib, EntryPoint = "dbus_message_iter_append_basic", CallingConvention = CallingConvention.Cdecl)]
    private static extern uint DbusMessageIterAppendBasicPtr(ref DbusMessageIter iter, int type, ref nint value);

    [DllImport(DbusLib, EntryPoint = "dbus_message_iter_append_basic", CallingConvention = CallingConvention.Cdecl)]
    private static extern uint DbusMessageIterAppendBasicUInt32(ref DbusMessageIter iter, int type, ref uint value);

    [DllImport(DbusLib, EntryPoint = "dbus_message_iter_open_container", CallingConvention = CallingConvention.Cdecl)]
    private static extern uint DbusMessageIterOpenContainer(ref DbusMessageIter iter, int type, nint containedSignature, out DbusMessageIter sub);

    [DllImport(DbusLib, EntryPoint = "dbus_message_iter_close_container", CallingConvention = CallingConvention.Cdecl)]
    private static extern uint DbusMessageIterCloseContainer(ref DbusMessageIter iter, ref DbusMessageIter sub);
}
#endif
