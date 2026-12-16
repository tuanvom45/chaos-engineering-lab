# Captures a window, found by its exact title, into numbered PNG frames until the window closes.
# Uses PrintWindow, so other windows may cover it (it must not be minimised). Skipped time slots are filled with the
# previous frame, so the frames play back in real time. Runs in Windows PowerShell 5.1 (System.Drawing).
param(
    [Parameter(Mandatory)] [string] $Title,
    [Parameter(Mandatory)] [string] $OutDir,
    [int] $IntervalMilliseconds = 500,
    [int] $WaitSeconds = 120
)

$ErrorActionPreference = 'Stop'
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @"
using System; using System.Drawing; using System.Drawing.Imaging; using System.Runtime.InteropServices;
public static class ChaosLabWindowCapture {
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern IntPtr FindWindow(string c, string t);
  [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint f);
  [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int a, out RECT r, int s);
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
  public static IntPtr FindByTitle(string title) { return FindWindow(null, title); }
  public static bool Capture(IntPtr h, string path) {
    RECT w; if (!GetWindowRect(h, out w)) return false;
    RECT f; DwmGetWindowAttribute(h, 9, out f, Marshal.SizeOf(typeof(RECT)));
    int width = w.R - w.L, height = w.B - w.T;
    if (width <= 0 || height <= 0) return false;
    using (var bmp = new Bitmap(width, height)) {
      using (var g = Graphics.FromImage(bmp)) {
        IntPtr dc = g.GetHdc(); bool ok = PrintWindow(h, dc, 2); g.ReleaseHdc(dc);
        if (!ok) return false;
      }
      var crop = new Rectangle(f.L - w.L, f.T - w.T, f.R - f.L, f.B - f.T);
      if (crop.Width <= 0 || crop.Height <= 0 || crop.Right > width || crop.Bottom > height) crop = new Rectangle(0, 0, width, height);
      using (var c = bmp.Clone(crop, bmp.PixelFormat)) c.Save(path, ImageFormat.Png);
    }
    return true;
  }
}
"@
[void][ChaosLabWindowCapture]::SetProcessDPIAware()
New-Item -ItemType Directory -Force $OutDir | Out-Null

$deadline = (Get-Date).AddSeconds($WaitSeconds)
$handle = [IntPtr]::Zero
while ($handle -eq [IntPtr]::Zero -and (Get-Date) -lt $deadline) {
    $handle = [ChaosLabWindowCapture]::FindByTitle($Title)
    Start-Sleep -Milliseconds 200
}
if ($handle -eq [IntPtr]::Zero) { throw "Window '$Title' not found within $WaitSeconds s" }

$current = Join-Path $OutDir 'current.png'
$watch = [Diagnostics.Stopwatch]::StartNew()
$frame = 0
while ([ChaosLabWindowCapture]::IsWindow($handle)) {
    try { $captured = [ChaosLabWindowCapture]::Capture($handle, $current) } catch { $captured = $false }
    if ($captured) {
        $due = [int][Math]::Floor($watch.ElapsedMilliseconds / $IntervalMilliseconds)
        while ($frame -le $due) {
            $frame++
            Copy-Item $current (Join-Path $OutDir ('frame_{0:D5}.png' -f $frame))
        }
    }
    $wait = ($frame * $IntervalMilliseconds) - $watch.ElapsedMilliseconds
    if ($wait -gt 0) { Start-Sleep -Milliseconds $wait }
}
Remove-Item $current -ErrorAction SilentlyContinue
