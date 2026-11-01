# Presses the widget's Next button through UI Automation and reports when the widget title changes.
# Output: JSON with epoch milliseconds. No mouse or keyboard involved.
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$A = [System.Windows.Automation.AutomationElement]
$T = [System.Windows.Automation.TreeScope]
$P = [System.Windows.Automation.PropertyCondition]
Add-Type -MemberDefinition '[DllImport("user32.dll")] public static extern IntPtr FindWindow(string c, string n);' -Name W -Namespace Native
$proc = Get-Process YtmBar | Select-Object -First 1
$tb = $A::FromHandle([Native.W]::FindWindow('Shell_TrayWnd', $null))
$own = New-Object $P($A::ProcessIdProperty, $proc.Id)
$next = $tb.FindAll($T::Descendants, $own) | Where-Object { $_.Current.ControlType.ProgrammaticName -match 'Button' -and $_.Current.AutomationId -eq '' } | Select-Object -Last 1
$title = $tb.FindFirst($T::Descendants, (New-Object $P($A::AutomationIdProperty, 'TitleText')))
if (-not $next -or -not $title) { '{"error":"not found"}'; exit 1 }
$before = $title.Current.Name
$invoke = $next.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern)
$t0 = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
$invoke.Invoke()
$t1 = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
$changed = $null
$after = $before
while ([DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds() - $t0 -lt 8000) {
    $after = $title.Current.Name
    if ($after -ne $before) { $changed = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds(); break }
    Start-Sleep -Milliseconds 15
}
@{ button = $next.Current.Name; invokeAt = $t0; invokeDone = $t1; titleAt = $changed } | ConvertTo-Json -Compress
