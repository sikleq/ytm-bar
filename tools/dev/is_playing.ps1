# Without the debug port: does the widget show a playing track? Reads the play/pause button icon tooltip through UI Automation.
# Prints the tooltip text. Nothing is pressed.
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$A = [System.Windows.Automation.AutomationElement]
Add-Type -MemberDefinition '[DllImport("user32.dll")] public static extern IntPtr FindWindow(string c, string n);' -Name W -Namespace NativePlaying
$tb = $A::FromHandle([NativePlaying.W]::FindWindow('Shell_TrayWnd', $null))
$c = New-Object System.Windows.Automation.PropertyCondition($A::AutomationIdProperty, 'PlayPauseButton')
$b = $tb.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $c)
if (-not $b) { 'no widget'; exit 1 }
$b.Current.HelpText
