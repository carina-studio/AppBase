using CarinaStudio.Native;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace CarinaStudio
{
    /// <summary>
    /// Utility class to provide platform specific functions.
    /// </summary>
    public static class Platform
    {
		// Constants.
		const int DBusCallingTimeout = 5000;


		// Fields.
		static bool? isOpeningFileManagerSupported;
		static bool? isOpeningLinkSupported;
		static LinuxDesktop? linuxDesktop;
		static LinuxDistribution? linuxDistribution;
		static Regex? runtimeVersionRegex;
		static WindowsVersion? windowsVersion;
		static readonly Lock syncLock = new();


		/// <summary>
		/// Get the latest version of .NET Runtime installed on device.
		/// </summary>
		/// <param name="stableVersionOnly">True to include stable version only.</param>
		/// <returns>Installed .NET Runtime version, or null if .NET Runtime is not installed on device.</returns>
		public static Version? GetInstalledRuntimeVersion(bool stableVersionOnly = true)
        {
			try
			{
				using var process = Process.Start(new ProcessStartInfo
				{
					Arguments = "--list-runtimes",
					CreateNoWindow = true,
					FileName = "dotnet",
					RedirectStandardOutput = true,
					UseShellExecute = false,
				});
				if (process != null)
				{
					var latestVersion = (Version?)null;
					var targetRuntime = IsWindows ? "Microsoft.WindowsDesktop.App" : "Microsoft.NETCore.App";
					var line = process.StandardOutput.ReadLine();
					runtimeVersionRegex ??= new Regex("^(?<Runtime>[^\\s]+)[\\s]+(?<Version>[\\d]+(\\.[\\d]+)*)(?<VersionPostfix>\\-.+)?");
					while (line != null)
					{
						try
						{
							var match = runtimeVersionRegex.Match(line);
							if (match.Success)
							{
								if (match.Groups["Runtime"].Value != targetRuntime)
									continue;
								if (match.Groups["VersionPostfix"].Success && stableVersionOnly)
									continue;
								if (Version.TryParse(match.Groups["Version"].Value, out var version))
                                {
									if (latestVersion == null || latestVersion < version)
										latestVersion = version;
                                }
							}
						}
						finally
						{
							line = process.StandardOutput.ReadLine();
						}
					}
					return latestVersion;
				}
			}
			catch
			{ /* best effort */ }
			return null;
		}


		/// <summary>
		/// Get the latest version of .NET Runtime installed on device
		/// </summary>
		/// <param name="stableVersionOnly">True to include stable version only.</param>
		/// <returns>Task of getting version. The result will be null if .NET Runtime is not installed on device.</returns>
		public static Task<Version?> GetInstalledRuntimeVersionAsync(bool stableVersionOnly = true) =>
			GetInstalledRuntimeVersionAsync(stableVersionOnly, new CancellationToken());


		/// <summary>
		/// Get the latest version of .NET Runtime installed on device
		/// </summary>
		/// <param name="cancellationToken">Cancellation token.</param>
		/// <param name="stableVersionOnly">True to include stable version only.</param>
		/// <returns>Task of getting version. The result will be null if .NET Runtime is not installed on device.</returns>
		public static async Task<Version?> GetInstalledRuntimeVersionAsync(bool stableVersionOnly, CancellationToken cancellationToken) =>
			await Task.Run(() => GetInstalledRuntimeVersion(stableVersionOnly), cancellationToken);


		// Group full paths of files or directories by their parent directories, in the order which the directories first appear.
		internal static IList<(string DirectoryPath, IList<string> Paths)> GroupPathsByDirectory(IEnumerable<string> paths)
		{
			// group paths
			var groups = new List<(string DirectoryPath, IList<string> Paths)>();
			var groupIndices = new Dictionary<string, int>(IsWindows ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
			foreach (var path in paths)
			{
				// get full path and directory
				string fullPath;
				string? directoryPath;
				try
				{
					fullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
					directoryPath = Path.GetDirectoryName(fullPath);
				}
				catch
				{
					continue;
				}
				if (string.IsNullOrEmpty(directoryPath))
					continue;

				// add to group
				if (groupIndices.TryGetValue(directoryPath, out var groupIndex))
					groups[groupIndex].Paths.Add(fullPath);
				else
				{
					groupIndices[directoryPath] = groups.Count;
					groups.Add((directoryPath, new List<string> { fullPath }));
				}
			}
			return groups;
		}


		/// <summary>
		/// Check whether current operating system is Android of not.
		/// </summary>
		public static bool IsAndroid { get; } = OperatingSystem.IsAndroid();


		/// <summary>
		/// Check whether the desktop environment is GNOME or not if current operating system is Linux.
		/// </summary>
		[Obsolete("Use LinuxDesktop instead.")]
		public static bool IsGnome => LinuxDesktop == LinuxDesktop.Gnome;


		/// <summary>
		/// Check whether current operating system is iOS of not.
		/// </summary>
		public static bool IsIOS { get; } = OperatingSystem.IsIOS();


		/// <summary>
		/// Check whether current operating system is Linux of not.
		/// </summary>
		/// <remarks>Please noted that the value is also True on Android platform.</remarks>
		public static bool IsLinux { get; } = OperatingSystem.IsLinux() || IsAndroid;


		/// <summary>
		/// Check whether current operating system is macOS of not.
		/// </summary>
		public static bool IsMacOS { get; } = OperatingSystem.IsMacOS();
		
		
		/// <summary>
		/// Check whether current operating system is not Android of not.
		/// </summary>
		public static bool IsNotAndroid => !IsAndroid;
		
		
		/// <summary>
		/// Check whether current operating system is not iOS of not.
		/// </summary>
		public static bool IsNotIOS => !IsIOS;


		/// <summary>
		/// Check whether current operating system is not Linux of not.
		/// </summary>
		public static bool IsNotLinux => !IsLinux;


		/// <summary>
		/// Check whether current operating system is not macOS of not.
		/// </summary>
		public static bool IsNotMacOS => !IsMacOS;


		/// <summary>
		/// Check whether current operating system is not Windows of not.
		/// </summary>
		public static bool IsNotWindows => !IsWindows;


		/// <summary>
		/// Check whether opening system file manager is supported or not.
		/// </summary>
		public static bool IsOpeningFileManagerSupported
        {
			get
            {
				if (isOpeningFileManagerSupported.HasValue)
					return isOpeningFileManagerSupported.Value;
				lock (syncLock)
				{
					if (isOpeningFileManagerSupported.HasValue)
						return isOpeningFileManagerSupported.Value;
					if (IsWindows || IsMacOS || (IsLinux && IsNotAndroid))
						isOpeningFileManagerSupported = true;
					else
						isOpeningFileManagerSupported = false;
				}
				return isOpeningFileManagerSupported.Value;
			}
        }


		/// <summary>
		/// Check whether opening URI by default browser is supported on current platform or not.
		/// </summary>
		public static bool IsOpeningLinkSupported
		{
			get
			{
				if (isOpeningLinkSupported.HasValue)
					return isOpeningLinkSupported.Value;
				lock (syncLock)
					isOpeningLinkSupported = (IsWindows || IsMacOS || (IsLinux && IsNotAndroid));
				return isOpeningLinkSupported.Value;
			}
		}


		/// <summary>
		/// Check whether current operating system is Windows of not.
		/// </summary>
		public static bool IsWindows { get; } = OperatingSystem.IsWindows();


		/// <summary>
		/// Check whether the version of Windows is Windows 10+ or not.
		/// </summary>
		public static bool IsWindows10OrAbove => WindowsVersion >= WindowsVersion.Windows10;


		/// <summary>
		/// Check whether the version of Windows is Windows 11+ or not.
		/// </summary>
		public static bool IsWindows11OrAbove => WindowsVersion >= WindowsVersion.Windows11;


		/// <summary>
		/// Check whether the version of Windows is Windows 8+ or not.
		/// </summary>
		public static bool IsWindows8OrAbove => WindowsVersion >= WindowsVersion.Windows8;


		/// <summary>
		/// Get current desktop environment running on Linux.
		/// </summary>
		public static LinuxDesktop LinuxDesktop
		{
			get
			{
				if (linuxDesktop.HasValue)
					return linuxDesktop.Value;
				lock (syncLock)
				{
					if (linuxDesktop.HasValue)
						return linuxDesktop.Value;
					if (IsLinux)
					{
						var env = Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP")?.ToLower(CultureInfo.InvariantCulture) ?? "";
						if (env.Contains("gnome"))
							linuxDesktop = LinuxDesktop.Gnome;
						else if (env.Contains("kde"))
							linuxDesktop = LinuxDesktop.KDE;
						else if (env.Contains("unity"))
							linuxDesktop = LinuxDesktop.Unity;
						else
							linuxDesktop = LinuxDesktop.Unknown;
					}
					else
						linuxDesktop = LinuxDesktop.Unknown;
				}
				return linuxDesktop.Value;
			}
		}


		/// <summary>
		/// Get Linux distribution if current operating system is Linux.
		/// </summary>
		public static LinuxDistribution LinuxDistribution
        {
			get
            {
				if (linuxDistribution.HasValue)
					return linuxDistribution.Value;
				lock (syncLock)
				{
					if (linuxDistribution.HasValue)
						return linuxDistribution.Value;
					if (IsLinux && IsNotAndroid)
					{
						try
						{
							using var reader = new StreamReader("/proc/version", Encoding.UTF8);
							linuxDistribution = reader.ReadLine()?.Let(data =>
							{
								if (data.Contains("(Alpine"))
									return LinuxDistribution.Alpine;
								if (data.Contains("(Debian"))
									return LinuxDistribution.Debian;
								// ReSharper disable once StringLiteralTypo
								if (data.Contains("(Fedora") || data.Contains(".fedoraproject.org") || Regex.IsMatch(data, "\\.fc\\d+\\."))
									return LinuxDistribution.Fedora;
								if (data.Contains("(Red Hat") || data.Contains(".redhat.com"))
								{
									try
									{
										using var redHatReleaseReader = new StreamReader("/etc/redhat-release", Encoding.UTF8);
										var release = redHatReleaseReader.ReadLine();
										if (release is not null)
										{
											if (release.StartsWith("CentOS", StringComparison.InvariantCultureIgnoreCase))
												return LinuxDistribution.CentOS;
											if (release.StartsWith("Fedora", StringComparison.InvariantCultureIgnoreCase))
												return LinuxDistribution.Fedora;
										}
									}
									catch
									{ /* best effort */ }
									return LinuxDistribution.RedHat;
								}
								if (data.Contains("(Ubuntu"))
									return LinuxDistribution.Ubuntu;
								return LinuxDistribution.Unknown;
							}) ?? LinuxDistribution.Unknown;
						}
						catch
						{
							linuxDistribution = LinuxDistribution.Unknown;
						}
					}
					else
						linuxDistribution = LinuxDistribution.Unknown;
				}
				return linuxDistribution.Value;
			}
        }


		/// <summary>
		/// Open system file manager and show given file or directory.
		/// </summary>
		/// <param name="path">Path of file or directory to show.</param>
		public static void OpenFileManager(string path) => Task.Run(() =>
		{
			// check whether path is directory or not
			var isDirectory = false;
			try
			{
				isDirectory = Directory.Exists(path);
			}
			catch
			{ /* best effort */ }

			// open file manager
			using var process = new Process();
			if (IsWindows)
			{
				process.StartInfo.Let(it =>
				{
					it.FileName = "Explorer";
					it.Arguments = isDirectory
						? $"\"{path}\""
						: $"/select, \"{path}\"";
				});
			}
			else if (IsMacOS)
			{
				process.StartInfo.Let(it =>
				{
					it.FileName = "open";
					it.Arguments = isDirectory
						? $"-a finder \"{path}\""
						: $"-a finder -R \"{path}\"";
				});
			}
			else if (LinuxDesktop == LinuxDesktop.Gnome || LinuxDesktop == LinuxDesktop.Unity)
			{
				process.StartInfo.Let(it =>
				{
					it.FileName = "nautilus";
					it.Arguments = $"--browser \"{path}\"";
				});
			}
			else if (IsLinux && IsNotAndroid)
			{
				process.StartInfo.Let(it =>
				{
					it.FileName = "xdg-open";
					it.Arguments = isDirectory ? path : (Path.GetDirectoryName(path) ?? "");
				});
			}
			else
				return;
			try
			{
				process.Start();
			}
			catch
			{ 
				// Fallback to xdg-open on Gnome
				if (LinuxDesktop == LinuxDesktop.Gnome || LinuxDesktop == LinuxDesktop.Unity)
				{
					try
					{
						Process.Start(new ProcessStartInfo()
						{
							FileName = "xdg-open",
							Arguments = isDirectory ? path : (Path.GetDirectoryName(path) ?? ""),
						});
					}
					catch
					{ /* best effort */ }
				}
			}
		});


		/// <summary>
		/// Open system file manager and select given files or directories.
		/// </summary>
		/// <param name="paths">Paths of files or directories to select.</param>
		/// <remarks>
		/// All items are selected in Finder on macOS, in File Explorer on Windows, and on Linux in the file manager which implements the org.freedesktop.FileManager1 D-Bus interface.
		/// Items in different directories are shown in one window per directory. When items cannot be selected, the first item is shown by <see cref="OpenFileManager(string)"/> instead.
		/// A single path is also shown by <see cref="OpenFileManager(string)"/>, which opens a directory rather than selecting it.
		/// </remarks>
		public static void OpenFileManager(IEnumerable<string> paths)
		{
			// show single item
			ArgumentNullException.ThrowIfNull(paths);
			var pathArray = paths.ToArray();
			if (pathArray.Length == 0)
				return;
			if (pathArray.Length == 1)
			{
				OpenFileManager(pathArray[0]);
				return;
			}

			// show items
			Task.Run(() =>
			{
				// group items by directory
				var groups = GroupPathsByDirectory(pathArray);
				if (groups.Count == 0)
					return;

				// select items
				try
				{
					if (IsWindows)
						OpenFileManagerOnWindows(groups);
					else if (IsMacOS)
						OpenFileManagerOnMacOS(groups);
					else if (IsLinux && IsNotAndroid)
						OpenFileManagerOnLinux(groups);
					return;
				}
				catch
				{ /* best effort */ }

				// fall back to showing the first item
				OpenFileManager(groups[0].Paths[0]);
			});
		}


		// Select items in the file manager through the org.freedesktop.FileManager1 D-Bus interface.
		static void OpenFileManagerOnLinux(IList<(string DirectoryPath, IList<string> Paths)> groups)
		{
			// build URIs of items
			var uris = string.Join(',', groups.SelectMany(it => it.Paths).Select(it => "file://" + string.Join('/', it.Split('/').Select(Uri.EscapeDataString))));

			// call ShowItems
			using var process = Process.Start(new ProcessStartInfo("dbus-send")
			{
				ArgumentList =
				{
					"--session",
					"--print-reply",
					"--dest=org.freedesktop.FileManager1",
					"--type=method_call",
					"/org/freedesktop/FileManager1",
					"org.freedesktop.FileManager1.ShowItems",
					$"array:string:{uris}",
					"string:",
				},
				RedirectStandardError = true,
				RedirectStandardOutput = true,
				UseShellExecute = false,
			}) ?? throw new InvalidOperationException("Unable to start dbus-send.");

			// check result
			if (!process.WaitForExit(DBusCallingTimeout))
			{
				try
				{
					process.Kill();
				}
				catch
				{ /* best effort */ }
				throw new TimeoutException("Timeout calling org.freedesktop.FileManager1.ShowItems.");
			}
			if (process.ExitCode != 0)
				throw new InvalidOperationException($"Unable to call org.freedesktop.FileManager1.ShowItems, exit code: {process.ExitCode}.");
		}


		// Select items in Finder through NSWorkspace.
		static void OpenFileManagerOnMacOS(IList<(string DirectoryPath, IList<string> Paths)> groups)
		{
			// load AppKit
			if (!NativeLibrary.TryLoad(LibObjC.AppKitLib, out _))
				throw new DllNotFoundException("Unable to load AppKit.");

			// select items
			var pool = LibObjC.objc_autoreleasePoolPush();
			try
			{
				// create array of URLs
				var urls = LibObjC.objc_msgSend(LibObjC.objc_getClass("NSMutableArray"), LibObjC.sel_registerName("array"));
				if (urls == IntPtr.Zero)
					throw new InvalidOperationException("Unable to create array of URLs.");
				var nsStringClass = LibObjC.objc_getClass("NSString");
				var nsUrlClass = LibObjC.objc_getClass("NSURL");
				var addObjectSelector = LibObjC.sel_registerName("addObject:");
				var fileUrlWithPathSelector = LibObjC.sel_registerName("fileURLWithPath:");
				var stringWithUtf8StringSelector = LibObjC.sel_registerName("stringWithUTF8String:");
				foreach (var path in groups.SelectMany(it => it.Paths))
				{
					var nsPath = LibObjC.objc_msgSend(nsStringClass, stringWithUtf8StringSelector, path);
					var url = nsPath != IntPtr.Zero
						? LibObjC.objc_msgSend(nsUrlClass, fileUrlWithPathSelector, nsPath)
						: IntPtr.Zero;
					if (url == IntPtr.Zero)
						throw new InvalidOperationException($"Unable to create URL of '{path}'.");
					LibObjC.objc_msgSend(urls, addObjectSelector, url);
				}

				// select items in Finder
				var workspace = LibObjC.objc_msgSend(LibObjC.objc_getClass("NSWorkspace"), LibObjC.sel_registerName("sharedWorkspace"));
				if (workspace == IntPtr.Zero)
					throw new InvalidOperationException("Unable to get shared NSWorkspace.");
				LibObjC.objc_msgSend(workspace, LibObjC.sel_registerName("activateFileViewerSelectingURLs:"), urls);
			}
			finally
			{
				LibObjC.objc_autoreleasePoolPop(pool);
			}
		}


		// Select items in File Explorer, with one window per directory.
		static void OpenFileManagerOnWindows(IList<(string DirectoryPath, IList<string> Paths)> groups)
		{
			// initialize COM
			var isComInitialized = Win32.CoInitializeEx(IntPtr.Zero, Win32.COINIT_MULTITHREADED) >= 0;

			// select items in each directory
			try
			{
				foreach (var (directoryPath, paths) in groups)
				{
					try
					{
						SelectItemsInDirectoryOnWindows(directoryPath, paths);
					}
					catch
					{
						OpenFileManager(paths[0]);
					}
				}
			}
			finally
			{
				if (isComInitialized)
					Win32.CoUninitialize();
			}
		}


		/// <summary>
		/// Open given URI by default browser.
		/// </summary>
		/// <param name="uri">URI to open.</param>
		/// <returns>True if URI opened successfully.</returns>
		public static bool OpenLink(string uri) => OpenLink(new Uri(uri));


		/// <summary>
		/// Open given <see cref="Uri"/> by default browser.
		/// </summary>
		/// <param name="uri"><see cref="Uri"/> to open.</param>
		/// <returns>True if URI opened successfully.</returns>
		public static bool OpenLink(Uri uri)
		{
			try
			{
				if (IsWindows)
				{
					Process.Start(new ProcessStartInfo("cmd", $"/c start {uri.AbsoluteUri}")
					{
						CreateNoWindow = true
					});
				}
				else if (IsLinux && IsNotAndroid)
					Process.Start("xdg-open", uri.AbsoluteUri);
				else if (IsMacOS)
					Process.Start("open", uri.AbsoluteUri);
				return true;
			}
			catch
			{
				return false;
			}
		}


		// Open the directory in File Explorer and select the items in it through SHOpenFolderAndSelectItems.
		static void SelectItemsInDirectoryOnWindows(string directoryPath, IList<string> paths)
		{
			// get ID list of directory
			var result = Win32.SHParseDisplayName(directoryPath, IntPtr.Zero, out var directoryIdList, 0, out _);
			if (result != 0 || directoryIdList == IntPtr.Zero)
				throw new InvalidOperationException($"Unable to get ID list of '{directoryPath}', error: 0x{result:X}.");

			// select items
			var itemIdLists = new List<IntPtr>(paths.Count);
			try
			{
				// get ID lists of items, relative to the directory
				var relativeItemIdLists = new List<IntPtr>(paths.Count);
				foreach (var path in paths)
				{
					if (Win32.SHParseDisplayName(path, IntPtr.Zero, out var itemIdList, 0, out _) != 0 || itemIdList == IntPtr.Zero)
						continue;
					itemIdLists.Add(itemIdList);
					relativeItemIdLists.Add(Win32.ILFindLastID(itemIdList));
				}
				if (relativeItemIdLists.Count == 0)
					throw new InvalidOperationException($"Unable to get ID lists of items in '{directoryPath}'.");

				// open directory and select items
				result = Win32.SHOpenFolderAndSelectItems(directoryIdList, (uint)relativeItemIdLists.Count, relativeItemIdLists.ToArray(), 0);
				if (result != 0)
					throw new InvalidOperationException($"Unable to select items in '{directoryPath}', error: 0x{result:X}.");
			}
			finally
			{
				// release ID lists
				foreach (var itemIdList in itemIdLists)
					Win32.ILFree(itemIdList);
				Win32.ILFree(directoryIdList);
			}
		}


		/// <summary>
		/// Get version of Windows currently running on.
		/// </summary>
		public static WindowsVersion WindowsVersion
		{
			get
			{
				if (windowsVersion.HasValue)
					return windowsVersion.GetValueOrDefault();
				lock (syncLock)
				{
					if (windowsVersion.HasValue)
						return windowsVersion.GetValueOrDefault();
					if (IsWindows)
					{
						windowsVersion = Environment.OSVersion.Version.Let(version =>
						{
							return version.Major switch
							{
								6 => version.Minor.Let(it =>
								{
									if (it >= 2)
										return WindowsVersion.Windows8;
									if (it == 1)
										return WindowsVersion.Windows7;
									return WindowsVersion.Unknown;
								}),
								10 => version.Build.Let(it =>
								{
									if (version.Minor > 0)
										return WindowsVersion.Above;
									if (it < 22000)
										return WindowsVersion.Windows10;
									return WindowsVersion.Windows11;
								}),
								_ => version.Major > 10 ? WindowsVersion.Above : WindowsVersion.Unknown,
							};
						});
					}
					else
						windowsVersion = WindowsVersion.Unknown;
				}
				return windowsVersion.GetValueOrDefault();
			}
		}
	}
}
