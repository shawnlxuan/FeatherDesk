using System.Runtime.InteropServices;

namespace DeskBox.Platform;

internal static unsafe partial class DesktopIconPositionInterop
{
    // Explorer owns this preference. Read it first and modify FWF_NOICONS only.
    // Call from the main STA, never from the settings or thumbnail hosts.
    internal static bool ReadOrSetHidden(bool? hidden)
    {
        const uint noIcons = 0x1000;
        if (!TryAcquireDesktopFolderView(out var handles))
            throw new InvalidOperationException("Explorer desktop unavailable");
        nint view = 0;
        try
        {
            Guid iid = new("1af3a467-214f-4298-908e-06b03e0b39f9");
            Marshal.ThrowExceptionForHR(ComVtable.QueryInterface(handles.ShellView, ref iid, out view));
            if (view == 0) throw new InvalidOperationException("IFolderView2 unavailable");
            // IFolderView2::SetCurrentFolderFlags / GetCurrentFolderFlags (ShObjIdl_core.h).
            var table = *(nint**)view;
            var get = (delegate* unmanaged[Stdcall]<nint, uint*, int>)table[25];
            var set = (delegate* unmanaged[Stdcall]<nint, uint, uint, int>)table[24];
            uint flags = 0;
            Marshal.ThrowExceptionForHR(get(view, &flags));
            if (hidden is bool value && value != ((flags & noIcons) != 0))
            {
                Marshal.ThrowExceptionForHR(set(view, noIcons, value ? noIcons : 0));
                Marshal.ThrowExceptionForHR(get(view, &flags));
                if (value != ((flags & noIcons) != 0))
                    throw new InvalidOperationException("Explorer did not apply the desktop preference");
            }
            return (flags & noIcons) != 0;
        }
        finally
        {
            if (view != 0) Marshal.Release(view);
            handles.Release();
        }
    }
}
