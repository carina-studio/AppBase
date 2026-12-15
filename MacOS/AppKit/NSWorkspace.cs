using CarinaStudio.MacOS.ObjectiveC;
using System;

namespace CarinaStudio.MacOS.AppKit;

/// <summary>
/// NSWorkspace.
/// </summary>
public class NSWorkspace : NSObject
{
    // Static fields.
    static NSString? ActiveSpaceDidChangeNotificationName;
    static NSNotificationCenter? NotificationCenterInstance;
    static Selector? NotificationCenterSelector;
    static readonly Class? NSWorkspaceClass;
    static NSWorkspace? SharedInstance;
    static Selector? SharedWorkspaceSelector;


    // Static initializer.
    static NSWorkspace()
    {
        if (Platform.IsNotMacOS)
            return;
        NSWorkspaceClass = Class.GetClass("NSWorkspace").AsNonNull();
    }


    /// <summary>
    /// Initialize new <see cref="NSWorkspace"/> instance.
    /// </summary>
    /// <param name="handle">Handle of instance.</param>
    /// <param name="verifyClass">True to verify whether instance is NSWorkspace or not.</param>
    /// <param name="ownsInstance">True to owns the instance.</param>
    protected NSWorkspace(IntPtr handle, bool verifyClass, bool ownsInstance) : base(handle, ownsInstance)
    {
        if (verifyClass)
            this.VerifyClass(NSWorkspaceClass!);
    }


    /// <summary>
    /// Initialize new <see cref="NSWorkspace"/> instance.
    /// </summary>
    /// <param name="cls">Class of instance.</param>
    /// <param name="handle">Handle of instance.</param>
    /// <param name="ownsInstance">True to owns the instance.</param>
    protected NSWorkspace(Class cls, IntPtr handle, bool ownsInstance) : base(cls, handle, ownsInstance)
    { }


    // Constructor.
    NSWorkspace(IntPtr handle, bool ownsInstance) : this(handle, true, ownsInstance)
    { }


    /// <summary>
    /// Get name of notification posted by <see cref="NotificationCenter"/> when the active space changes.
    /// </summary>
    public static NSString ActiveSpaceDidChangeNotification
    {
        get
        {
            ActiveSpaceDidChangeNotificationName ??= new NSString("NSWorkspaceActiveSpaceDidChangeNotification");
            return ActiveSpaceDidChangeNotificationName;
        }
    }


    /// <summary>
    /// Get the notification center for notifications posted by the workspace.
    /// </summary>
    public NSNotificationCenter NotificationCenter
    {
        get
        {
            if (NotificationCenterInstance is null)
            {
                NotificationCenterSelector ??= Selector.FromName("notificationCenter");
                NotificationCenterInstance = this.SendMessage<NSNotificationCenter>(NotificationCenterSelector);
            }
            return NotificationCenterInstance;
        }
    }


    /// <summary>
    /// Get the shared workspace.
    /// </summary>
    public static NSWorkspace Shared
    {
        get
        {
            if (SharedInstance is null)
            {
                SharedWorkspaceSelector ??= Selector.FromName("sharedWorkspace");
                SharedInstance = SendMessage<NSWorkspace>(NSWorkspaceClass!.Handle, SharedWorkspaceSelector);
            }
            return SharedInstance;
        }
    }
}