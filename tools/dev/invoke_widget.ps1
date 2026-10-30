param([string]$Id = "ClipButton")
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$proc = Get-Process YtmBar | Select-Object -First 1
$cond = New-Object System.Windows.Automation.AndCondition(
  (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ProcessIdProperty, $proc.Id)),
  (New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::AutomationIdProperty, $Id)))
$tb = [System.Windows.Automation.AutomationElement]::FromHandle((Add-Type -MemberDefinition '[DllImport("user32.dll")] public static extern IntPtr FindWindow(string c, string n);' -Name W -PassThru)::FindWindow("Shell_TrayWnd", $null))
$btn = $tb.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $cond)
if (-not $btn) { "button $Id not found"; exit 1 }
"enabled=" + $btn.Current.IsEnabled
$btn.GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke()
"invoked"
