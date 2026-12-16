# Sets the title, font and size of the current console window, so recordings of it are readable.
Add-Type @"
using System; using System.Runtime.InteropServices;
public static class ChaosLabConsoleFont {
  [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
  public struct CONSOLE_FONT_INFOEX { public uint cbSize; public uint nFont; public short X; public short Y; public int FontFamily; public int FontWeight;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst=32)] public string FaceName; }
  [DllImport("kernel32.dll")] public static extern IntPtr GetStdHandle(int n);
  [DllImport("kernel32.dll", CharSet=CharSet.Unicode)] public static extern bool SetCurrentConsoleFontEx(IntPtr h, bool max, ref CONSOLE_FONT_INFOEX f);
  public static bool Set(string face, short size) {
    var f = new CONSOLE_FONT_INFOEX(); f.cbSize = (uint)Marshal.SizeOf(f); f.Y = size; f.FontFamily = 54; f.FontWeight = 400; f.FaceName = face;
    return SetCurrentConsoleFontEx(GetStdHandle(-11), false, ref f);
  }
}
"@

function Set-ConsoleWindow {
    param([string] $Title, [int] $Columns = 140, [int] $Rows = 42)
    $raw = $Host.UI.RawUI
    $raw.WindowTitle = $Title
    [void][ChaosLabConsoleFont]::Set('Cascadia Mono', 18)
    $raw.BufferSize = [System.Management.Automation.Host.Size]::new($Columns, 3000)
    $max = $raw.MaxPhysicalWindowSize
    $raw.WindowSize = [System.Management.Automation.Host.Size]::new([Math]::Min($Columns, $max.Width), [Math]::Min($Rows, $max.Height))
}
