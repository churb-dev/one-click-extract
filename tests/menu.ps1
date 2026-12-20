# Lists a file's real right-click menu in order, with separators (---) and submenus.
# Run in a fresh Windows PowerShell each time, because Windows reads the list of hidden menus once per program.
param([string]$File)
Add-Type @'
using System; using System.Text; using System.Runtime.InteropServices;
public static class RightClick {
  [ComImport, Guid("000214E6-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  interface IShellFolder { void a(); void b(); void c(); void d(); void e(); void f(); void g();
    [PreserveSig] int GetUIObjectOf(IntPtr w, uint n, [MarshalAs(UnmanagedType.LPArray)] IntPtr[] items, ref Guid id, IntPtr r, out IntPtr o); }
  [ComImport, Guid("000214e4-0000-0000-c000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
  interface IContextMenu { [PreserveSig] int QueryContextMenu(IntPtr menu, uint at, uint first, uint last, uint flags); }
  [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)] struct Item { public int size; public uint mask, type, state, id; public IntPtr sub, c, u, data, text; public uint len; public IntPtr bmp; }
  [DllImport("shell32.dll", CharSet=CharSet.Unicode, PreserveSig=false)] static extern void SHParseDisplayName(string n, IntPtr b, out IntPtr pidl, uint i, out uint o);
  [DllImport("shell32.dll", PreserveSig=false)] static extern void SHBindToParent(IntPtr pidl, ref Guid id, out IShellFolder f, out IntPtr last);
  [DllImport("user32.dll")] static extern IntPtr CreatePopupMenu();
  [DllImport("user32.dll")] static extern int GetMenuItemCount(IntPtr m);
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern bool GetMenuItemInfo(IntPtr m, uint i, bool pos, ref Item x);
  public static string List(string file) {
    IntPtr pidl, last, o; uint x; IShellFolder folder; Guid f = typeof(IShellFolder).GUID, c = typeof(IContextMenu).GUID;
    SHParseDisplayName(file, IntPtr.Zero, out pidl, 0, out x); SHBindToParent(pidl, ref f, out folder, out last);
    int hr = folder.GetUIObjectOf(IntPtr.Zero, 1, new[] { last }, ref c, IntPtr.Zero, out o); if (hr != 0) return "error " + hr;
    var menu = (IContextMenu)Marshal.GetObjectForIUnknown(o); IntPtr m = CreatePopupMenu(); menu.QueryContextMenu(m, 0, 1, 0x7fff, 0x4 | 0x10 | 0x400);
    var r = new StringBuilder();
    for (uint i = 0; i < GetMenuItemCount(m); i++) {
      var t = new Item(); t.size = Marshal.SizeOf(t); t.mask = 0x40 | 0x100 | 0x4; t.text = Marshal.AllocHGlobal(1000); t.len = 400; Marshal.WriteInt16(t.text, 0);
      GetMenuItemInfo(m, i, true, ref t); string s = Marshal.PtrToStringUni(t.text);
      r.AppendLine((t.type & 0x800) != 0 ? "---" : (s == "" ? "(drawn by the app)" : s.Replace("&", "")) + (t.sub != IntPtr.Zero ? "  >" : ""));
    }
    return r.ToString();
  }
}
'@
[RightClick]::List($File)
