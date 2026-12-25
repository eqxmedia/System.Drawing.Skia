#if !BROWSER && !ANDROID && !IOS && !MACCATALYST && !TVOS && !WINDOWS && !MACOS
using System.Diagnostics;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace System.Drawing.Internals;

/// <summary>
/// Captures the desktop screen on Wayland sessions (Linux and FreeBSD: GNOME, KDE Plasma, wlroots/Sway/Hyprland)
/// natively via <c>libdbus-1.so.3</c> and <c>org.freedesktop.portal.Screenshot</c> with zero CLI subprocesses.
/// </summary>
internal static unsafe class WaylandScreenCapture
{
    private const int DbusBusSession = 0;
    private const int DbusMessageTypeSignal = 4;
    private const int DbusTypeInvalid = 0;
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

        if (!DbusApi.TryLoad(lib, out DbusApi api))
        {
            throw new PlatformNotSupportedException("Required libdbus-1 exports are unavailable for Wayland screen capture.");
        }

        DbusError err = default;
        api.ErrorInit(&err);

        nint conn = api.BusGetPrivate(DbusBusSession, &err);
        if (conn == 0)
        {
            api.ErrorFree(&err);
            throw new PlatformNotSupportedException("Failed to connect to the D-Bus session bus for Wayland screen capture.");
        }

        try
        {
            nint uniqueNamePtr = api.BusGetUniqueName(conn);
            string uniqueName = uniqueNamePtr != 0 ? (Marshal.PtrToStringUTF8(uniqueNamePtr) ?? string.Empty) : string.Empty;
            string senderToken = uniqueName.TrimStart(':').Replace('.', '_');
            string handleToken = $"skia_{Guid.NewGuid():N}";
            string requestPath = $"/org/freedesktop/portal/desktop/request/{senderToken}/{handleToken}";

            string matchRule = $"type='signal',interface='org.freedesktop.portal.Request',member='Response',path='{requestPath}'";
            AddMatch(api, conn, matchRule, &err);

            nint reply = SendScreenshotRequest(api, conn, handleToken, &err);
            if (reply == 0)
            {
                api.ErrorFree(&err);
                throw new PlatformNotSupportedException("org.freedesktop.portal.Screenshot call failed.");
            }

            api.MessageUnref(reply);

            string? uri = WaitForScreenshotResponseUri(api, conn, requestPath, timeoutMs: 15000);
            if (string.IsNullOrWhiteSpace(uri))
            {
                throw new InvalidOperationException("Wayland screenshot portal did not return an image URI (canceled or timed out).");
            }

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
        finally
        {
            api.ErrorFree(&err);
            api.ConnectionClose(conn);
            api.ConnectionUnref(conn);
        }
    }

    private static void AddMatch(DbusApi api, nint conn, string rule, DbusError* err)
    {
        nint rulePtr = Marshal.StringToCoTaskMemUTF8(rule);
        try
        {
            api.BusAddMatch(conn, rulePtr, err);
            api.ConnectionFlush(conn);
        }
        finally
        {
            Marshal.FreeCoTaskMem(rulePtr);
        }
    }

    private static nint SendScreenshotRequest(DbusApi api, nint conn, string handleToken, DbusError* err)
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
            msg = api.MessageNewMethodCall(destPtr, pathPtr, ifacePtr, methodPtr);
            if (msg == 0)
            {
                return 0;
            }

            DbusMessageIter iter = default;
            api.MessageIterInitAppend(msg, &iter);

            // Argument 1: parent_window = ""
            nint parentWin = emptyStrPtr;
            api.MessageIterAppendBasic(&iter, DbusTypeString, &parentWin);

            // Argument 2: options = a{sv}
            DbusMessageIter arrayIter = default;
            api.MessageIterOpenContainer(&iter, DbusTypeArray, dictSigPtr, &arrayIter);

            // "handle_token": variant(string)
            AppendDictString(&api, &arrayIter, keyTokenPtr, sigStringPtr, valTokenPtr);

            // "interactive": variant(bool false)
            AppendDictBool(&api, &arrayIter, keyInteractivePtr, sigBoolPtr, 0);

            api.MessageIterCloseContainer(&iter, &arrayIter);

            return api.ConnectionSendWithReplyAndBlock(conn, msg, 10000, err);
        }
        finally
        {
            if (msg != 0)
            {
                api.MessageUnref(msg);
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

    private static void AppendDictString(DbusApi* api, DbusMessageIter* arrayIter, nint keyPtr, nint sigStringPtr, nint valPtr)
    {
        DbusMessageIter entryIter = default;
        DbusMessageIter variantIter = default;
        api->MessageIterOpenContainer(arrayIter, DbusTypeDictEntry, 0, &entryIter);
        nint k = keyPtr;
        api->MessageIterAppendBasic(&entryIter, DbusTypeString, &k);
        api->MessageIterOpenContainer(&entryIter, DbusTypeVariant, sigStringPtr, &variantIter);
        nint v = valPtr;
        api->MessageIterAppendBasic(&variantIter, DbusTypeString, &v);
        api->MessageIterCloseContainer(&entryIter, &variantIter);
        api->MessageIterCloseContainer(arrayIter, &entryIter);
    }

    private static void AppendDictBool(DbusApi* api, DbusMessageIter* arrayIter, nint keyPtr, nint sigBoolPtr, uint boolVal)
    {
        DbusMessageIter entryIter = default;
        DbusMessageIter variantIter = default;
        api->MessageIterOpenContainer(arrayIter, DbusTypeDictEntry, 0, &entryIter);
        nint k = keyPtr;
        api->MessageIterAppendBasic(&entryIter, DbusTypeString, &k);
        api->MessageIterOpenContainer(&entryIter, DbusTypeVariant, sigBoolPtr, &variantIter);
        uint v = boolVal;
        api->MessageIterAppendBasic(&variantIter, DbusTypeBoolean, &v);
        api->MessageIterCloseContainer(&entryIter, &variantIter);
        api->MessageIterCloseContainer(arrayIter, &entryIter);
    }

    private static string? WaitForScreenshotResponseUri(DbusApi api, nint conn, string expectedPath, int timeoutMs)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            if (api.ConnectionReadWrite(conn, 100) == 0)
            {
                return null;
            }

            while (true)
            {
                nint msg = api.ConnectionPopMessage(conn);
                if (msg == 0)
                {
                    break;
                }

                try
                {
                    if (api.MessageGetType(msg) != DbusMessageTypeSignal)
                    {
                        continue;
                    }

                    nint pathPtr = api.MessageGetPath(msg);
                    string? path = pathPtr != 0 ? Marshal.PtrToStringUTF8(pathPtr) : null;
                    if (!string.Equals(path, expectedPath, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    nint memberPtr = api.MessageGetMember(msg);
                    string? member = memberPtr != 0 ? Marshal.PtrToStringUTF8(memberPtr) : null;
                    if (!string.Equals(member, "Response", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    return ParsePortalResponseUri(api, msg);
                }
                finally
                {
                    api.MessageUnref(msg);
                }
            }
        }

        return null;
    }

    private static string? ParsePortalResponseUri(DbusApi api, nint msg)
    {
        DbusMessageIter iter = default;
        if (api.MessageIterInit(msg, &iter) == 0 || api.MessageIterGetArgType(&iter) != DbusTypeUint32)
        {
            return null;
        }

        uint responseCode = 1;
        api.MessageIterGetBasic(&iter, &responseCode);
        if (responseCode != 0 || api.MessageIterNext(&iter) == 0 || api.MessageIterGetArgType(&iter) != DbusTypeArray)
        {
            return null;
        }

        DbusMessageIter dictIter = default;
        api.MessageIterRecurse(&iter, &dictIter);
        while (api.MessageIterGetArgType(&dictIter) == DbusTypeDictEntry)
        {
            DbusMessageIter entryIter = default;
            api.MessageIterRecurse(&dictIter, &entryIter);

            if (api.MessageIterGetArgType(&entryIter) == DbusTypeString)
            {
                nint keyPtr = 0;
                api.MessageIterGetBasic(&entryIter, &keyPtr);
                string? key = keyPtr != 0 ? Marshal.PtrToStringUTF8(keyPtr) : null;
                if (string.Equals(key, "uri", StringComparison.Ordinal)
                    && api.MessageIterNext(&entryIter) != 0
                    && api.MessageIterGetArgType(&entryIter) == DbusTypeVariant)
                {
                    DbusMessageIter varIter = default;
                    api.MessageIterRecurse(&entryIter, &varIter);
                    if (api.MessageIterGetArgType(&varIter) == DbusTypeString)
                    {
                        nint uriPtr = 0;
                        api.MessageIterGetBasic(&varIter, &uriPtr);
                        return uriPtr != 0 ? Marshal.PtrToStringUTF8(uriPtr) : null;
                    }
                }
            }

            if (api.MessageIterNext(&dictIter) == 0)
            {
                break;
            }
        }

        return null;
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

    private struct DbusApi
    {
        public delegate* unmanaged[Cdecl]<DbusError*, void> ErrorInit;
        public delegate* unmanaged[Cdecl]<DbusError*, void> ErrorFree;
        public delegate* unmanaged[Cdecl]<int, DbusError*, nint> BusGetPrivate;
        public delegate* unmanaged[Cdecl]<nint, nint> BusGetUniqueName;
        public delegate* unmanaged[Cdecl]<nint, nint, DbusError*, void> BusAddMatch;
        public delegate* unmanaged[Cdecl]<nint, void> ConnectionFlush;
        public delegate* unmanaged[Cdecl]<nint, void> ConnectionClose;
        public delegate* unmanaged[Cdecl]<nint, void> ConnectionUnref;
        public delegate* unmanaged[Cdecl]<nint, int, uint> ConnectionReadWrite;
        public delegate* unmanaged[Cdecl]<nint, nint> ConnectionPopMessage;
        public delegate* unmanaged[Cdecl]<nint, nint, int, DbusError*, nint> ConnectionSendWithReplyAndBlock;
        public delegate* unmanaged[Cdecl]<nint, nint, nint, nint, nint> MessageNewMethodCall;
        public delegate* unmanaged[Cdecl]<nint, void> MessageUnref;
        public delegate* unmanaged[Cdecl]<nint, int> MessageGetType;
        public delegate* unmanaged[Cdecl]<nint, nint> MessageGetPath;
        public delegate* unmanaged[Cdecl]<nint, nint> MessageGetMember;
        public delegate* unmanaged[Cdecl]<nint, DbusMessageIter*, uint> MessageIterInit;
        public delegate* unmanaged[Cdecl]<nint, DbusMessageIter*, void> MessageIterInitAppend;
        public delegate* unmanaged[Cdecl]<DbusMessageIter*, int> MessageIterGetArgType;
        public delegate* unmanaged[Cdecl]<DbusMessageIter*, void*, void> MessageIterGetBasic;
        public delegate* unmanaged[Cdecl]<DbusMessageIter*, uint> MessageIterNext;
        public delegate* unmanaged[Cdecl]<DbusMessageIter*, DbusMessageIter*, void> MessageIterRecurse;
        public delegate* unmanaged[Cdecl]<DbusMessageIter*, int, void*, uint> MessageIterAppendBasic;
        public delegate* unmanaged[Cdecl]<DbusMessageIter*, int, nint, DbusMessageIter*, uint> MessageIterOpenContainer;
        public delegate* unmanaged[Cdecl]<DbusMessageIter*, DbusMessageIter*, uint> MessageIterCloseContainer;

        public static bool TryLoad(nint lib, out DbusApi api)
        {
            api = default;
            if (!NativeLibrary.TryGetExport(lib, "dbus_error_init", out nint p1)
                || !NativeLibrary.TryGetExport(lib, "dbus_error_free", out nint p2)
                || !NativeLibrary.TryGetExport(lib, "dbus_bus_get_private", out nint p3)
                || !NativeLibrary.TryGetExport(lib, "dbus_bus_get_unique_name", out nint p4)
                || !NativeLibrary.TryGetExport(lib, "dbus_bus_add_match", out nint p5)
                || !NativeLibrary.TryGetExport(lib, "dbus_connection_flush", out nint p6)
                || !NativeLibrary.TryGetExport(lib, "dbus_connection_close", out nint p7)
                || !NativeLibrary.TryGetExport(lib, "dbus_connection_unref", out nint p8)
                || !NativeLibrary.TryGetExport(lib, "dbus_connection_read_write", out nint p9)
                || !NativeLibrary.TryGetExport(lib, "dbus_connection_pop_message", out nint p10)
                || !NativeLibrary.TryGetExport(lib, "dbus_connection_send_with_reply_and_block", out nint p11)
                || !NativeLibrary.TryGetExport(lib, "dbus_message_new_method_call", out nint p12)
                || !NativeLibrary.TryGetExport(lib, "dbus_message_unref", out nint p13)
                || !NativeLibrary.TryGetExport(lib, "dbus_message_get_type", out nint p14)
                || !NativeLibrary.TryGetExport(lib, "dbus_message_get_path", out nint p15)
                || !NativeLibrary.TryGetExport(lib, "dbus_message_get_member", out nint p16)
                || !NativeLibrary.TryGetExport(lib, "dbus_message_iter_init", out nint p17)
                || !NativeLibrary.TryGetExport(lib, "dbus_message_iter_init_append", out nint p18)
                || !NativeLibrary.TryGetExport(lib, "dbus_message_iter_get_arg_type", out nint p19)
                || !NativeLibrary.TryGetExport(lib, "dbus_message_iter_get_basic", out nint p20)
                || !NativeLibrary.TryGetExport(lib, "dbus_message_iter_next", out nint p21)
                || !NativeLibrary.TryGetExport(lib, "dbus_message_iter_recurse", out nint p22)
                || !NativeLibrary.TryGetExport(lib, "dbus_message_iter_append_basic", out nint p23)
                || !NativeLibrary.TryGetExport(lib, "dbus_message_iter_open_container", out nint p24)
                || !NativeLibrary.TryGetExport(lib, "dbus_message_iter_close_container", out nint p25))
            {
                return false;
            }

            api = new DbusApi
            {
                ErrorInit = (delegate* unmanaged[Cdecl]<DbusError*, void>)p1,
                ErrorFree = (delegate* unmanaged[Cdecl]<DbusError*, void>)p2,
                BusGetPrivate = (delegate* unmanaged[Cdecl]<int, DbusError*, nint>)p3,
                BusGetUniqueName = (delegate* unmanaged[Cdecl]<nint, nint>)p4,
                BusAddMatch = (delegate* unmanaged[Cdecl]<nint, nint, DbusError*, void>)p5,
                ConnectionFlush = (delegate* unmanaged[Cdecl]<nint, void>)p6,
                ConnectionClose = (delegate* unmanaged[Cdecl]<nint, void>)p7,
                ConnectionUnref = (delegate* unmanaged[Cdecl]<nint, void>)p8,
                ConnectionReadWrite = (delegate* unmanaged[Cdecl]<nint, int, uint>)p9,
                ConnectionPopMessage = (delegate* unmanaged[Cdecl]<nint, nint>)p10,
                ConnectionSendWithReplyAndBlock = (delegate* unmanaged[Cdecl]<nint, nint, int, DbusError*, nint>)p11,
                MessageNewMethodCall = (delegate* unmanaged[Cdecl]<nint, nint, nint, nint, nint>)p12,
                MessageUnref = (delegate* unmanaged[Cdecl]<nint, void>)p13,
                MessageGetType = (delegate* unmanaged[Cdecl]<nint, int>)p14,
                MessageGetPath = (delegate* unmanaged[Cdecl]<nint, nint>)p15,
                MessageGetMember = (delegate* unmanaged[Cdecl]<nint, nint>)p16,
                MessageIterInit = (delegate* unmanaged[Cdecl]<nint, DbusMessageIter*, uint>)p17,
                MessageIterInitAppend = (delegate* unmanaged[Cdecl]<nint, DbusMessageIter*, void>)p18,
                MessageIterGetArgType = (delegate* unmanaged[Cdecl]<DbusMessageIter*, int>)p19,
                MessageIterGetBasic = (delegate* unmanaged[Cdecl]<DbusMessageIter*, void*, void>)p20,
                MessageIterNext = (delegate* unmanaged[Cdecl]<DbusMessageIter*, uint>)p21,
                MessageIterRecurse = (delegate* unmanaged[Cdecl]<DbusMessageIter*, DbusMessageIter*, void>)p22,
                MessageIterAppendBasic = (delegate* unmanaged[Cdecl]<DbusMessageIter*, int, void*, uint>)p23,
                MessageIterOpenContainer = (delegate* unmanaged[Cdecl]<DbusMessageIter*, int, nint, DbusMessageIter*, uint>)p24,
                MessageIterCloseContainer = (delegate* unmanaged[Cdecl]<DbusMessageIter*, DbusMessageIter*, uint>)p25,
            };
            return true;
        }
    }
}
#endif
