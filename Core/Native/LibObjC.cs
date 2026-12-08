using System;
using System.Runtime.InteropServices;

namespace CarinaStudio.Native;

/// <summary>
/// Minimal binding of the Objective-C runtime for <see cref="Platform"/>.
/// </summary>
/// <remarks>The full binding lives in CarinaStudio.AppBase.MacOS, which depends on this library and therefore cannot be used here.</remarks>
static class LibObjC
{
	/// <summary>
	/// Path of AppKit.
	/// </summary>
	public const string AppKitLib = "/System/Library/Frameworks/AppKit.framework/AppKit";
	/// <summary>
	/// Path of the Objective-C runtime.
	/// </summary>
	public const string ObjCLib = "/usr/lib/libobjc.dylib";


	[DllImport(ObjCLib)]
	public static extern IntPtr objc_autoreleasePoolPush();


	[DllImport(ObjCLib)]
	public static extern void objc_autoreleasePoolPop(IntPtr pool);


	[DllImport(ObjCLib)]
	public static extern IntPtr objc_getClass([MarshalAs(UnmanagedType.LPUTF8Str)] string name);


	[DllImport(ObjCLib)]
	public static extern IntPtr objc_msgSend(IntPtr receiver, IntPtr selector);


	[DllImport(ObjCLib)]
	public static extern IntPtr objc_msgSend(IntPtr receiver, IntPtr selector, IntPtr arg);


	[DllImport(ObjCLib)]
	public static extern IntPtr objc_msgSend(IntPtr receiver, IntPtr selector, [MarshalAs(UnmanagedType.LPUTF8Str)] string arg);


	[DllImport(ObjCLib)]
	public static extern IntPtr sel_registerName([MarshalAs(UnmanagedType.LPUTF8Str)] string name);
}
