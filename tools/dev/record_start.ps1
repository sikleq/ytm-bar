# Запись на N секунд (по умолчанию 60), 5 раз в секунду: состояние кнопки «Пуск», где кнопка «Пуск» и первая
# кнопка приложения, где окно виджета YTM Bar. Пишет tools/dev/start_probe.log.
param([int]$Seconds = 60)
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class R {
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
  [DllImport("user32.dll")] public static extern IntPtr FindWindow(string c, string n);
  [DllImport("user32.dll")] public static extern IntPtr FindWindowEx(IntPtr p, IntPtr a, string c, string n);
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
}
"@
$out = Join-Path $PSScriptRoot "start_probe.log"
Remove-Item $out -ErrorAction SilentlyContinue
$tb = [R]::FindWindow("Shell_TrayWnd", $null)
$root = [System.Windows.Automation.AutomationElement]::FromHandle($tb)
$idCond = { param($id) New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty, $id) }
$clsCond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ClassNameProperty, "Taskbar.TaskListButtonAutomationPeer")
$end = (Get-Date).AddSeconds($Seconds)
while ((Get-Date) -lt $end) {
  $line = (Get-Date).ToString("HH:mm:ss.fff")
  try {
    $start = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, (& $idCond "StartButton"))
    $p = $null; $state = "?"
    if ($start -and $start.TryGetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern, [ref]$p)) { $state = $p.Current.ToggleState }
    $sb = if ($start) { $start.Current.BoundingRectangle } else { $null }
    $first = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $clsCond)
    $fb = if ($first) { $first.Current.BoundingRectangle } else { $null }
    $all = $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, [System.Windows.Automation.Condition]::TrueCondition).Count
    $line += " start=$state startX=$([int]$sb.X) firstAppX=$([int]$fb.X) elements=$all"
  } catch { $line += " uia-error=$($_.Exception.GetType().Name)" }
  foreach ($title in "YTM Bar Widget", "YTM Bar Volume Block", "YTM Bar Bars") {
    $h = [R]::FindWindowEx($tb, [IntPtr]::Zero, $null, $title)
    $r = New-Object R+RECT
    if ($h -ne [IntPtr]::Zero -and [R]::GetWindowRect($h, [ref]$r)) { $line += " [$title $($r.L)-$($r.R) vis=$([R]::IsWindowVisible($h))]" }
  }
  Add-Content -Path $out -Value $line -Encoding UTF8
  Start-Sleep -Milliseconds 200
}
