using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CarinaStudio.MacOS.AppKit;
using CarinaStudio.MacOS.ObjectiveC;
using CarinaStudio.Threading;
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;

namespace CarinaStudio.Controls;

/// <summary>
/// Extended <see cref="Avalonia.Controls.Window"/>.
/// </summary>
public class Window : Avalonia.Controls.Window, ISynchronizable
{
	/// <summary>
	/// Property of <see cref="HasDialogs"/>.
	/// </summary>
	public static readonly DirectProperty<Window, bool> HasDialogsProperty = AvaloniaProperty.RegisterDirect<Window, bool>(nameof(HasDialogs), w => w.hasDialogs);
	/// <summary>
	/// Property of <see cref="IsClosed"/>.
	/// </summary>
	public static readonly DirectProperty<Window, bool> IsClosedProperty = AvaloniaProperty.RegisterDirect<Window, bool>(nameof(IsClosed), w => w.isClosed);
	/// <summary>
	/// Property of <see cref="IsOpened"/>.
	/// </summary>
	public static readonly DirectProperty<Window, bool> IsOpenedProperty = AvaloniaProperty.RegisterDirect<Window, bool>(nameof(IsOpened), w => w.isOpened);
	/// <summary>
	/// Property of <see cref="IsShownAsDialog"/>.
	/// </summary>
	public static readonly DirectProperty<Window, bool> IsShownAsDialogProperty = AvaloniaProperty.RegisterDirect<Window, bool>(nameof(IsShownAsDialog), w => w.isShownAsDialog);


	// Constants.
	const int InitSizeCorrectionTimeout = 100;
	const ulong NSEventTypeLeftMouseDown = 1;
	const long NSWindowOrderingModeAbove = 1;


	// Static fields.
	static Selector? AddChildWindowSelector;
	static Selector? BoundsSelector;
	static Selector? ContentViewSelector;
	static Selector? ConvertPointFromViewSelector;
	static Selector? CurrentEventSelector;
	static Selector? EventTypeSelector;
	static Selector? EventWindowSelector;
	static PropertyInfo? GotInputWhenDisabledProperty;
	static Selector? IsFlippedSelector;
	static Selector? LocationInWindowSelector;
	static readonly ConditionalWeakTable<Avalonia.Controls.Window, StrongBox<Action?>> OriginalGotInputWhenDisabledHandlers = new();
	static Selector? ParentWindowSelector;
	static Selector? PerformWindowDragSelector;
	static Selector? RemoveChildWindowSelector;
	static MethodInfo? SetEnabledMethod;
	static Selector? SetMovableSelector;
	static MethodInfo? SetParentMethod;


	// Fields.
	readonly ScheduledAction activateLastDialogAction;
	readonly IList<(Avalonia.Controls.Window, bool)> children;
	readonly ScheduledAction clearInitSizeObserversAction;
	int dialogCount;
	PixelPoint? expectedInitPosition;
	Size? expectedInitSize;
	WindowStartupLocation desiredStartupLocation = WindowStartupLocation.Manual;
	bool hasDialogs;
	readonly IDisposable initHeightObserverToken;
	readonly IDisposable initWidthObserverToken;
	bool isClosed;
	bool isFirstMeasurementBeforeOpening = true;
	bool isOpened;
	bool isShownAsDialog;


	// Static initializer.
	static Window()
	{
		// track child windows of all kinds of Avalonia windows, including the ones which are not derived from this class
		OwnerProperty.Changed.AddClassHandler<Avalonia.Controls.Window>((window, e) =>
		{
			// detach from native parent window if the window is no longer owned
			if (e.NewValue is null)
				AttachToNativeParentWindow(window, null);

			// update chains of dialogs, including the one which contains the owner because Avalonia may enable the owner again
			if (e.OldValue is Avalonia.Controls.Window oldOwner)
			{
				UpdateDialogChain(oldOwner);
				if (oldOwner.Owner is Avalonia.Controls.Window ownerOfOldOwner)
					UpdateDialogChain(ownerOfOldOwner);
			}
			if (e.NewValue is Avalonia.Controls.Window newOwner)
			{
				UpdateDialogChain(newOwner);
				if (newOwner.Owner is Avalonia.Controls.Window ownerOfNewOwner)
					UpdateDialogChain(ownerOfNewOwner);
			}

			// notify owners
			(e.OldValue as Window)?.OnChildWindowRemoved();
			(e.NewValue as Window)?.OnChildWindowAdded();
		});
	}


	/// <summary>
	/// Initialize new <see cref="Window"/> instance.
	/// </summary>
	public Window()
	{
		// get synchronization context
		this.SynchronizationContext = DispatcherSynchronizationContext.UIThread;

		// setup actions
		this.activateLastDialogAction = new(() =>
		{
			var lastDialog = (Avalonia.Controls.Window?)null;
			foreach (var (childWindow, isDialog) in this.children!)
			{
				if (isDialog)
					lastDialog = childWindow;
			}
			lastDialog?.Activate();
		});
		this.clearInitSizeObserversAction = new(() =>
		{
			this.initHeightObserverToken!.Dispose();
			this.initWidthObserverToken!.Dispose();
		});

		// get internal list of child windows
		this.children = GetInternalChildWindows(this) ?? Global.Run(() =>
		{
			System.Diagnostics.Debug.WriteLine("Unable to get list of child window");
			return Array.Empty<(Avalonia.Controls.Window, bool)>();
		});
		
		// attach to self
		this.initHeightObserverToken = this.GetObservable(HeightProperty).Subscribe(this.OnInitialHeightChanged);
		this.initWidthObserverToken = this.GetObservable(WidthProperty).Subscribe(this.OnInitialWidthChanged);
		this.AddHandler(PointerWheelChangedEvent, (_, e) =>
		{
			if (this.HasDialogs)
				e.Handled = true;
		}, Avalonia.Interactivity.RoutingStrategies.Tunnel);
		this.PositionChanged += this.OnInitialPositionChanged;
	}


	// Attach the window to the parent window as child window natively on macOS.
	static void AttachToNativeParentWindow(Avalonia.Controls.Window window, Avalonia.Controls.Window? parentWindow)
	{
		// get handles of windows
		if (Platform.IsNotMacOS)
			return;
		var handle = (window.TryGetPlatformHandle()?.Handle).GetValueOrDefault();
		if (handle == IntPtr.Zero)
			return;
		var parentHandle = parentWindow is null
			? IntPtr.Zero
			: (parentWindow.TryGetPlatformHandle()?.Handle).GetValueOrDefault();

		// check current parent window
		ParentWindowSelector ??= Selector.FromName("parentWindow");
		var currentParentHandle = NSObject.SendMessage<IntPtr>(handle, ParentWindowSelector);
		if (currentParentHandle == parentHandle)
			return;

		// detach from current parent window
		if (currentParentHandle != IntPtr.Zero)
		{
			RemoveChildWindowSelector ??= Selector.FromName("removeChildWindow:");
			NSObject.SendMessage(currentParentHandle, RemoveChildWindowSelector, handle);
		}

		// attach to new parent window
		if (parentHandle != IntPtr.Zero)
		{
			AddChildWindowSelector ??= Selector.FromName("addChildWindow:ordered:");
			NSObject.SendMessage(parentHandle, AddChildWindowSelector, handle, NSWindowOrderingModeAbove);
		}
	}


	// Find the dialog which was shown last by the window.
	static Avalonia.Controls.Window? FindLastDialog(Avalonia.Controls.Window window)
	{
		// get child windows
		var childWindows = window is Window csWindow
			? csWindow.children
			: GetInternalChildWindows(window);
		if (childWindows is null)
			return null;

		// find the last dialog
		var lastDialog = (Avalonia.Controls.Window?)null;
		foreach (var (childWindow, isDialog) in childWindows)
		{
			if (isDialog)
				lastDialog = childWindow;
		}
		return lastDialog;
	}


	// Get internal list of child windows.
	static IList<(Avalonia.Controls.Window, bool)>? GetInternalChildWindows(Avalonia.Controls.Window window) =>
		typeof(Avalonia.Controls.Window).GetField("_children", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(window) as IList<ValueTuple<Avalonia.Controls.Window, bool>>;
	

	/// <summary>
	/// Get whether at least one dialog owned by this window is shown or not.
	/// </summary>
	public bool HasDialogs => this.hasDialogs;


	// Replace the handler of input received while the window is disabled on macOS.
	static void InstallGotInputWhenDisabledHandler(Avalonia.Controls.Window window)
	{
		// check state
		var platformImpl = window.PlatformImpl;
		if (platformImpl is null || OriginalGotInputWhenDisabledHandlers.TryGetValue(window, out _))
			return;

		// replace handler and keep the original one
		GotInputWhenDisabledProperty ??= typeof(Avalonia.Platform.IWindowImpl).GetProperty("GotInputWhenDisabled", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).AsNonNull();
		OriginalGotInputWhenDisabledHandlers.Add(window, new((Action?)GotInputWhenDisabledProperty.GetValue(platformImpl)));
		GotInputWhenDisabledProperty.SetValue(platformImpl, new Action(() => OnGotInputWhenDisabled(window)));
	}


	/// <summary>
	/// Check whether window is closed or not.
	/// </summary>
	public bool IsClosed => this.isClosed;


	// Check whether given window is shown as dialog or not.
	internal static bool IsDialogWindow(Avalonia.Controls.Window? parent, Avalonia.Controls.Window window)
	{
		if (parent == null)
			return WindowExtensions.IsDialogWindow(window);
		var childWindows = parent is Window csWindow
			? csWindow.children
			: GetInternalChildWindows(parent);
		if (childWindows == null || childWindows.Count == 0)
			return false;
		foreach (var (candidateWindow, isDialog) in childWindows)
		{
			if (candidateWindow == window)
				return isDialog;
		}
		return false;
	}


	/// <summary>
	/// Check whether window is opened or not.
	/// </summary>
	public bool IsOpened => this.isOpened;


	/// <summary>
	/// Check whether window is shown as dialog or not.
	/// </summary>
	public bool IsShownAsDialog => this.isShownAsDialog;


	/// <inheritdoc/>
	protected override Size MeasureCore(Size availableSize)
	{
		// raise Opening event
		var isFirstMeasurementBeforeOpening = this.isFirstMeasurementBeforeOpening;
		if (isFirstMeasurementBeforeOpening)
		{
			this.isFirstMeasurementBeforeOpening = false;
			this.OnOpening(EventArgs.Empty);
		}
		
		// measure
		var size = base.MeasureCore(availableSize);

		// handle first measurement
		if (isFirstMeasurementBeforeOpening && size.Width > 0 && size.Height > 0)
		{
			// notify
			this.OnFirstMeasurementCompleted(size);

			// [Workaround] move to actual center of owner/screen on Linux.
			this.desiredStartupLocation = this.WindowStartupLocation;
			if (Platform.IsLinux)
			{
				var titleBarHeightInPixels = WindowExtensions.GetTitleBarHeightInPixels();
				var width = size.Width;
				var height = size.Height;
				switch (this.WindowStartupLocation)
				{
					case WindowStartupLocation.CenterOwner:
					{
						this.expectedInitSize = new(width, height);
						break;
					}

					case WindowStartupLocation.CenterScreen:
					{
						var screen = this.Screens.ScreenFromWindow(this) ?? this.Screens.Primary;
						if (screen is null)
							break;
						var screenScale = screen.Scaling;
						var workingArea = screen.WorkingArea;
						var titleBarHeight = titleBarHeightInPixels / screenScale;
						var heightWithTitleBar = height + titleBarHeight;
						var offsetX = (int)((workingArea.Width - (width * screenScale)) / 2 + 0.5);
						var offsetY = (int)((workingArea.Height - (heightWithTitleBar * screenScale)) / 2 + 0.5);
						var position = new PixelPoint(workingArea.TopLeft.X + offsetX, workingArea.TopLeft.Y + offsetY);
						this.expectedInitPosition = position;
						this.expectedInitSize = new(width, height);
						this.WindowStartupLocation = WindowStartupLocation.Manual;
						break;
					}
				}
			}
		}

		// complete
		return size;
	}


	// Called when a child window has been added to this window.
	void OnChildWindowAdded()
	{
		this.UpdateDialogCount();
	}


	// Called when a child window has been removed from this window.
	void OnChildWindowRemoved()
	{
		var prevDialogCount = this.dialogCount;
		this.UpdateDialogCount();

		// [Workaround] Avalonia activates the owner when a modal dialog is closed, but on macOS the owner cannot become key window
		// while another modal dialog is still shown, so none of the windows becomes key window.
		// Activate the most recently opened dialog instead.
		if (Platform.IsMacOS && this.dialogCount > 0 && this.dialogCount < prevDialogCount)
			this.activateLastDialogAction.Schedule();
	}


	/// <summary>
	/// Called when window closed.
	/// </summary>
	/// <param name="e">Event data.</param>
	protected override void OnClosed(EventArgs e)
	{
		this.isFirstMeasurementBeforeOpening = true;
		this.SetAndRaise(IsOpenedProperty, ref this.isOpened, false);
		this.SetAndRaise(IsClosedProperty, ref this.isClosed, true);
		base.OnClosed(e);
	}
	
	
	/// <summary>
	/// Called when first measurement completed when opening Window.
	/// </summary>
	/// <param name="measuredSize">Measured size.</param>
	protected virtual void OnFirstMeasurementCompleted(Size measuredSize)
	{ }


	// Called when the window received input while it is disabled on macOS.
	static void OnGotInputWhenDisabled(Avalonia.Controls.Window window)
	{
		// move the window if the input is pressing on the area which moves the window
		TryPerformWindowDragWhenDisabled(window);

		// find the dialog which should receive input, which is the dialog shown last by the window or by the owner of the window
		var dialog = FindLastDialog(window);
		if (dialog is null && window.Owner is Avalonia.Controls.Window owner && IsDialogWindow(owner, window))
		{
			dialog = FindLastDialog(owner);
			if (ReferenceEquals(dialog, window))
				dialog = null;
		}

		// activate the dialog at the end of the chain
		if (dialog is not null)
		{
			var nextDialog = FindLastDialog(dialog);
			while (nextDialog is not null)
			{
				dialog = nextDialog;
				nextDialog = FindLastDialog(dialog);
			}
			dialog.Activate();
			return;
		}

		// use the original handler
		if (OriginalGotInputWhenDisabledHandlers.TryGetValue(window, out var handler))
			handler.Value?.Invoke();
	}


	// Called when initial height of window changed.
	void OnInitialHeightChanged(double height)
	{
		if (this.expectedInitSize.HasValue)
		{
			if (this.IsOpened)
			{
				var expectedSize = this.expectedInitSize.Value;
				if (Math.Abs(height - expectedSize.Height) <= 0.1)
					this.clearInitSizeObserversAction.Schedule(InitSizeCorrectionTimeout);
				else
				{
					this.Height = expectedSize.Height;
					this.clearInitSizeObserversAction.Reschedule(InitSizeCorrectionTimeout);
				}
			}
		}
		else if (this.IsOpened)
			this.clearInitSizeObserversAction.Execute();
	}


	// Called when initial position of window changed.
	void OnInitialPositionChanged(object? sender, PixelPointEventArgs e)
	{
		if (this.expectedInitPosition.HasValue)
		{
			if (this.IsOpened)
			{
				this.expectedInitPosition.Value.Let(it => 
				{
					Dispatcher.UIThread.Post(() => 
					{
						switch (this.desiredStartupLocation)
						{
							case WindowStartupLocation.CenterOwner:
								if (Math.Abs(e.Point.Y) < 1)
									this.Position = it;
								break;
							case WindowStartupLocation.CenterScreen:
								this.Position = it;
								break;
						}
					});
				});
				this.PositionChanged -= this.OnInitialPositionChanged;
				this.expectedInitPosition = null;
			}
		}
		else if (this.IsOpened)
			this.PositionChanged -= this.OnInitialPositionChanged;
	}


	// Called when initial width of window changed.
	void OnInitialWidthChanged(double width)
	{
		if (this.expectedInitSize.HasValue)
		{
			if (this.IsOpened)
			{
				var expectedSize = this.expectedInitSize.Value;
				if (Math.Abs(width - expectedSize.Width) <= 0.1)
					this.clearInitSizeObserversAction.Schedule(InitSizeCorrectionTimeout);
				else
				{
					this.Width = expectedSize.Width;
					this.clearInitSizeObserversAction.Reschedule(InitSizeCorrectionTimeout);
				}
			}
		}
		else if (this.IsOpened)
			this.clearInitSizeObserversAction.Execute();
	}


	/// <summary>
	/// Called when window opened.
	/// </summary>
	/// <param name="e">Event data.</param>
	protected override void OnOpened(EventArgs e)
	{
		// [Workaround] move to actual center of owner/screen on Linux.
		if (Platform.IsLinux 
			&& this.WindowStartupLocation == WindowStartupLocation.CenterOwner
			&& this.Owner is Avalonia.Controls.Window owner
			&& this.expectedInitSize.HasValue)
		{
			PixelPoint ownerPosition;
			Size ownerSize;
			var width = this.expectedInitSize.Value.Width;
			var height = this.expectedInitSize.Value.Height;
			var screenScale = this.Screens.ScreenFromVisual(this)?.Scaling ?? 1.0;
			var titleBarHeightInPixels = WindowExtensions.GetTitleBarHeightInPixels();
			var titleBarHeight = titleBarHeightInPixels / screenScale;
			if (owner is Window csWindow)
			{
				ownerPosition = csWindow.expectedInitPosition?.Let(it => new PixelPoint(it.X, it.Y + titleBarHeightInPixels)) ?? csWindow.Position;
				ownerSize = csWindow.expectedInitSize ?? new(csWindow.Width, csWindow.Height);
			}
			else
			{
				ownerPosition = owner.Position;
				ownerSize = new(owner.Width, owner.Height);
			}
			var offsetX = (int)((ownerSize.Width - width) / 2 * screenScale + 0.5);
			var offsetY = (int)((ownerSize.Height - height - titleBarHeight) / 2 * screenScale + 0.5 + titleBarHeightInPixels);
			var position = new PixelPoint(ownerPosition.X + offsetX, ownerPosition.Y + offsetY);
			this.expectedInitPosition = position;
			this.WindowStartupLocation = WindowStartupLocation.Manual;
		}

		// update state
		this.SetAndRaise(IsShownAsDialogProperty, ref this.isShownAsDialog, IsDialogWindow(this.Owner as Avalonia.Controls.Window, this));
		this.SetAndRaise(IsOpenedProperty, ref this.isOpened, true);

		// call base
		base.OnOpened(e);

		// [Workaround] move to actual center of owner/screen on Linux.
		if (Platform.IsNotLinux)
			this.clearInitSizeObserversAction.Execute();
	}


	/// <summary>
	/// Called to raise <see cref="Opening"/> event.
	/// </summary>
	/// <param name="e">Event data.</param>
	protected virtual void OnOpening(EventArgs e)
	{
		// raise event
		this.Opening?.Invoke(this, e);
	}


	/// <summary>
	/// Raised when opening window and before it can be seen by user.
	/// </summary>
	public event EventHandler? Opening;
	
	
	/// <summary>
	/// Get <see cref="DispatcherSynchronizationContext"/> of UI thread.
	/// </summary>
	[ThreadSafe]
	public DispatcherSynchronizationContext SynchronizationContext { get; }


	/// <inheritdoc/>
	[ThreadSafe]
	SynchronizationContext ISynchronizable.SynchronizationContext => this.SynchronizationContext;


	// Start moving the window natively if the left mouse button is being pressed on the area which moves the window.
	// Avalonia moves a window which extends its client area into the title bar by hit-testing the pressed point in
	// managed code, which never receives the input while the window is disabled.
	static void TryPerformWindowDragWhenDisabled(Avalonia.Controls.Window window)
	{
		// check state
		if (!window.IsExtendedIntoWindowDecorations)
			return;
		var handle = (window.TryGetPlatformHandle()?.Handle).GetValueOrDefault();
		var app = NSApplication.Current;
		if (handle == IntPtr.Zero || app is null)
			return;

		// get the event of pressing left mouse button on the window which is being handled
		CurrentEventSelector ??= Selector.FromName("currentEvent");
		EventTypeSelector ??= Selector.FromName("type");
		EventWindowSelector ??= Selector.FromName("window");
		var eventHandle = NSObject.SendMessage<IntPtr>(app.Handle, CurrentEventSelector);
		if (eventHandle == IntPtr.Zero)
			return;
		if (NSObject.SendMessage<ulong>(eventHandle, EventTypeSelector) != NSEventTypeLeftMouseDown)
			return;
		if (NSObject.SendMessage<IntPtr>(eventHandle, EventWindowSelector) != handle)
			return;

		// convert location of event to the coordinate of client area
		ContentViewSelector ??= Selector.FromName("contentView");
		var contentViewHandle = NSObject.SendMessage<IntPtr>(handle, ContentViewSelector);
		if (contentViewHandle == IntPtr.Zero)
			return;
		BoundsSelector ??= Selector.FromName("bounds");
		ConvertPointFromViewSelector ??= Selector.FromName("convertPoint:fromView:");
		IsFlippedSelector ??= Selector.FromName("isFlipped");
		LocationInWindowSelector ??= Selector.FromName("locationInWindow");
		var locationInWindow = NSObject.SendMessage<NSPoint>(eventHandle, LocationInWindowSelector);
		var location = NSObject.SendMessage<NSPoint>(contentViewHandle, ConvertPointFromViewSelector, locationInWindow, IntPtr.Zero);
		if (!NSObject.SendMessage<bool>(contentViewHandle, IsFlippedSelector))
			location.Y = NSObject.SendMessage<NSRect>(contentViewHandle, BoundsSelector).Size.Height - location.Y;

		// check whether the area moves the window or not in the same way as Avalonia does
		var visual = window.GetVisualAt(new Point(location.X, location.Y), it =>
			it is not IInputElement inputElement || (inputElement.IsHitTestVisible && inputElement.IsEffectivelyVisible));
		if (visual is not null && WindowDecorationProperties.GetElementRole(visual) != WindowDecorationsElementRole.TitleBar)
			return;

		// start moving the window
		PerformWindowDragSelector ??= Selector.FromName("performWindowDragWithEvent:");
		NSObject.SendMessage(handle, PerformWindowDragSelector, eventHandle);
	}


	// Update native parents and enabled states of dialogs owned by the window on macOS.
	static void UpdateDialogChain(Avalonia.Controls.Window owner)
	{
		// check state
		if (Platform.IsNotMacOS)
			return;
		var parent = owner.PlatformImpl;
		if (parent is null)
			return;
		var childWindows = owner is Window csWindow
			? csWindow.children
			: GetInternalChildWindows(owner);
		var lastDialog = FindLastDialog(owner);
		if (childWindows is null || lastDialog is null)
			return;

		// [Workaround] Avalonia activates a modal dialog again right after it becomes key window on macOS, so modal dialogs of the same owner
		// which become key window at the same time keep taking key window from each other. Make each dialog be the native child of the dialog
		// shown before it, so that only the dialog shown last can become key window and it is brought to front together with the others.
		// Dialogs shown before it are disabled, and input received by disabled windows is redirected to it.
		// Dialogs are also attached as child windows of AppKit so that the window server keeps them above their parents. Otherwise, the owner
		// is brought to front for a moment before Avalonia brings the dialogs to front again when clicking on it, which makes the windows flicker.
		// Since child windows of AppKit are moved with their parents, dialogs shown before the last one cannot be moved.
		SetEnabledMethod ??= typeof(Avalonia.Platform.IWindowImpl).GetMethod("SetEnabled", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).AsNonNull();
		SetParentMethod ??= typeof(Avalonia.Platform.IWindowImpl).GetMethod("SetParent", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).AsNonNull();
		InstallGotInputWhenDisabledHandler(owner);
		var parentWindow = owner;
		foreach (var (childWindow, isDialog) in childWindows)
		{
			if (!isDialog)
				continue;
			var platformImpl = childWindow.PlatformImpl;
			if (platformImpl is null)
				continue;
			var isActiveDialog = ReferenceEquals(childWindow, lastDialog) && FindLastDialog(childWindow) is null;
			InstallGotInputWhenDisabledHandler(childWindow);
			SetParentMethod.Invoke(platformImpl, [ parent ]);
			SetEnabledMethod.Invoke(platformImpl, [ isActiveDialog ]);
			AttachToNativeParentWindow(childWindow, parentWindow);
			var handle = (childWindow.TryGetPlatformHandle()?.Handle).GetValueOrDefault();
			if (handle != IntPtr.Zero)
			{
				SetMovableSelector ??= Selector.FromName("setMovable:");
				NSObject.SendMessage(handle, SetMovableSelector, isActiveDialog);
			}
			parent = platformImpl;
			parentWindow = childWindow;
		}
	}


	// Update number of dialogs owned by this window.
	void UpdateDialogCount()
	{
		var dialogCount = 0;
		foreach (var (_, isDialog) in this.children)
		{
			if (isDialog)
				++dialogCount;
		}
		this.dialogCount = dialogCount;
		this.SetAndRaise(HasDialogsProperty, ref this.hasDialogs, dialogCount > 0);
	}
}