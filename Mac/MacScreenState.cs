using Foundation;
using ObjCRuntime;
using System.Runtime.InteropServices;

namespace AiBurgerClock;

internal static class MacScreenState
{
    private const string CoreGraphicsPath = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";

    [DllImport(CoreGraphicsPath)]
    private static extern int CGGetOnlineDisplayList(uint maximum, [Out] uint[] displays, out uint count);

    [DllImport(CoreGraphicsPath)]
    private static extern uint CGDisplayIsAsleep(uint display);

    [DllImport(CoreGraphicsPath)]
    private static extern IntPtr CGSessionCopyCurrentDictionary();

    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
    private static extern void CFRelease(IntPtr handle);

    // A display is on, and this user's session is the one shown and not locked. A state that cannot be read counts as
    // visible, which is the behaviour before this check.
    internal static bool IsVisible()
    {
        var displays = new uint[16];
        if (CGGetOnlineDisplayList((uint)displays.Length, displays, out uint count) == 0 &&
            displays.Take((int)count).All(display => CGDisplayIsAsleep(display) != 0)) return false;
        IntPtr handle = CGSessionCopyCurrentDictionary();
        if (handle == IntPtr.Zero) return true;
        try { return IsShown(Runtime.GetNSObject<NSDictionary>(handle)!); }
        finally { CFRelease(handle); }
    }

    internal static bool IsShown(NSDictionary session) =>
        !Flag(session, "CGSSessionScreenIsLocked", false) && Flag(session, "kCGSSessionOnConsoleKey", true);

    private static bool Flag(NSDictionary session, string key, bool missing) =>
        session[key] is NSNumber value ? value.BoolValue : missing;
}
