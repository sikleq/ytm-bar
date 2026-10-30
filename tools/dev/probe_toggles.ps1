# Состояние кнопок-переключателей панели задач («Пуск», поиск, виджеты, представление задач): On, когда открыто их окно.
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
Add-Type -MemberDefinition '[DllImport("user32.dll")] public static extern IntPtr FindWindow(string c, string n);' -Name W -Namespace P
$root = [System.Windows.Automation.AutomationElement]::FromHandle([P.W]::FindWindow("Shell_TrayWnd", $null))
$cond = New-Object System.Windows.Automation.PropertyCondition([System.Windows.Automation.AutomationElement]::ClassNameProperty, "ToggleButton")
foreach ($e in $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $cond)) {
  $state = "n/a"
  $p = $null
  if ($e.TryGetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern, [ref]$p)) { $state = $p.Current.ToggleState }
  "{0,-20} {1}" -f $e.Current.AutomationId, $state
}
