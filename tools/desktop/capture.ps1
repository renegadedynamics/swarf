param(
    [Parameter(Mandatory)][string]$Exe,     # Swarf.exe, for example a Release build or a published folder's
    [string]$File = "",                     # a .swarf sheet to open; none opens an empty one
    [Parameter(Mandatory)][string]$Out,     # the screenshot (.png)
    [double]$ClickX = -1,                   # optional click, as fractions of the window (0..1), for example 0.66 0.42
    [double]$ClickY = -1,
    [int]$WaitSeconds = 5                   # how long Swarf has to start and evaluate before anything happens
)
# Opens the desktop app in a real window, optionally clicks once in it, captures the window, and closes Swarf.
# For checking a change in the real app (the owner allows real windows for testing; close them afterwards).
#
# Synthetic input goes to Swarf's window only: before the click it checks that Swarf is the foreground window, and stops
# if it isn't (a test once typed into another app). Window fractions are of physical pixels: the process is made
# DPI-aware so Windows doesn't scale the coordinates.
#
#   powershell -File tools/desktop/capture.ps1 -Exe src\Kerf.Swarf.Desktop\bin\Release\net10.0\Swarf.exe `
#       -File examples\bracket.swarf -Out shot.png -ClickX 0.66 -ClickY 0.42
Add-Type -AssemblyName System.Drawing
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class SwarfWindow {
  [StructLayout(LayoutKind.Sequential)] public struct R { public int L, T, Rt, B; }
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out R r);
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
  [DllImport("user32.dll")] public static extern void mouse_event(uint f, uint x, uint y, uint d, UIntPtr e);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
}
'@
[SwarfWindow]::SetProcessDPIAware() | Out-Null
$arguments = if ($File) { "`"$File`"" } else { "" }
$p = if ($arguments) { Start-Process -FilePath $Exe -ArgumentList $arguments -WorkingDirectory (Split-Path $Exe) -PassThru }
     else { Start-Process -FilePath $Exe -WorkingDirectory (Split-Path $Exe) -PassThru }
try {
  $deadline = (Get-Date).AddSeconds(30)
  do { Start-Sleep -Milliseconds 500; $p.Refresh() } while ($p.MainWindowHandle -eq 0 -and (Get-Date) -lt $deadline)
  $h = $p.MainWindowHandle
  if ($h -eq 0) { throw "Swarf's window didn't appear within 30 s." }
  Start-Sleep -Seconds $WaitSeconds
  $r = New-Object SwarfWindow+R; [SwarfWindow]::GetWindowRect($h, [ref]$r) | Out-Null

  if ($ClickX -ge 0 -and $ClickY -ge 0) {
    [SwarfWindow]::SetForegroundWindow($h) | Out-Null
    Start-Sleep -Milliseconds 500
    $x = [int]($r.L + ($r.Rt - $r.L) * $ClickX); $y = [int]($r.T + ($r.B - $r.T) * $ClickY)
    if ([SwarfWindow]::GetForegroundWindow() -ne $h) { throw "Swarf isn't the foreground window: stopped before clicking." }
    [SwarfWindow]::SetCursorPos($x, $y) | Out-Null; Start-Sleep -Milliseconds 300
    if ([SwarfWindow]::GetForegroundWindow() -ne $h) { throw "Swarf isn't the foreground window: stopped before clicking." }
    [SwarfWindow]::mouse_event(2, 0, 0, 0, [UIntPtr]::Zero); Start-Sleep -Milliseconds 60
    [SwarfWindow]::mouse_event(4, 0, 0, 0, [UIntPtr]::Zero)
    Start-Sleep -Seconds 2
  }

  # PrintWindow with PW_RENDERFULLCONTENT (2) captures the window even if something covers it.
  $bmp = New-Object System.Drawing.Bitmap ($r.Rt - $r.L), ($r.B - $r.T)
  $g = [System.Drawing.Graphics]::FromImage($bmp); $dc = $g.GetHdc()
  [SwarfWindow]::PrintWindow($h, $dc, 2) | Out-Null
  $g.ReleaseHdc($dc); $g.Dispose(); $bmp.Save($Out); $bmp.Dispose()
  "Saved $Out"
}
finally { Stop-Process -Id $p.Id -ErrorAction SilentlyContinue }
