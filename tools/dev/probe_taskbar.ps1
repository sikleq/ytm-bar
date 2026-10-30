Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class W {
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
  [DllImport("user32.dll")] public static extern IntPtr FindWindow(string c, string n);
  [DllImport("user32.dll")] public static extern IntPtr FindWindowEx(IntPtr p, IntPtr a, string c, string n);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr h);
}
"@
$tb = [W]::FindWindow("Shell_TrayWnd", $null)
$r = New-Object W+RECT; [void][W]::GetWindowRect($tb, [ref]$r)
"taskbar: $($r.L),$($r.T) - $($r.R),$($r.B)  dpi=$([W]::GetDpiForWindow($tb))"
$tn = [W]::FindWindowEx($tb, [IntPtr]::Zero, "TrayNotifyWnd", $null)
if ($tn -ne [IntPtr]::Zero) { [void][W]::GetWindowRect($tn, [ref]$r); "TrayNotifyWnd: $($r.L),$($r.T) - $($r.R),$($r.B)" } else { "TrayNotifyWnd: none" }

Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$root = [System.Windows.Automation.AutomationElement]::FromHandle($tb)
$all = $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition)
foreach ($e in $all) {
  $c = $e.Current
  if ($c.AutomationId -match 'TaskbarFrame|SystemTrayIcon|NotifyItemIcon|Chevron|WidgetsButton|StartButton|TaskbarEndAccessory|ShowDesktop' -or $c.ClassName -match 'TaskbarFrame|SystemTray|Taskbar\.') {
    $b = $c.BoundingRectangle
    "{0,-34} {1,-40} {2}" -f $c.AutomationId, $c.ClassName, ("{0},{1} {2}x{3}" -f [int]$b.X, [int]$b.Y, [int]$b.Width, [int]$b.Height)
  }
}
