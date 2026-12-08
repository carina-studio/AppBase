using System;
using System.Runtime.InteropServices;

namespace CarinaStudio.Native;

/// <summary>
/// Minimal binding of Shell and COM functions of Windows for <see cref="Platform"/>.
/// </summary>
static class Win32
{
	/// <summary>
	/// Initialize COM library for use by the calling thread as a multi-threaded apartment.
	/// </summary>
	public const uint COINIT_MULTITHREADED = 0x0;
	/// <summary>
	/// Path of COM library.
	/// </summary>
	public const string Ole32Lib = "Ole32";
	/// <summary>
	/// Path of Shell library.
	/// </summary>
	public const string Shell32Lib = "Shell32";


	[DllImport(Ole32Lib)]
	public static extern int CoInitializeEx(IntPtr pvReserved, uint dwCoInit);


	[DllImport(Ole32Lib)]
	public static extern void CoUninitialize();


	[DllImport(Shell32Lib)]
	public static extern IntPtr ILFindLastID(IntPtr pidl);


	[DllImport(Shell32Lib)]
	public static extern void ILFree(IntPtr pidl);


	[DllImport(Shell32Lib)]
	public static extern int SHOpenFolderAndSelectItems(IntPtr pidlFolder, uint cidl, IntPtr[] apidl, uint dwFlags);


	[DllImport(Shell32Lib, CharSet = CharSet.Unicode)]
	public static extern int SHParseDisplayName(string pszName, IntPtr pbc, out IntPtr ppidl, uint sfgaoIn, out uint psfgaoOut);
}
