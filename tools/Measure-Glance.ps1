param([ValidateRange(10,86400)][int]$Seconds = 120, [ValidateRange(0,1000)][int]$Cycles = 30, [switch]$Regression)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$dir = Join-Path $root ("bin\Perf-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $dir | Out-Null
Get-ChildItem -Path "$root\*" -File -Include *.cs,*.csproj,*.xaml,*.manifest,*.ico,*.png | Copy-Item -Destination $dir
Copy-Item "$root\Fonts" -Destination $dir -Recurse
function Update-ProbeSource($file, $pattern, $replacement) {
    $path = Join-Path $dir $file
    $source = [IO.File]::ReadAllText($path)
    if ($source -notmatch $pattern) { throw "Missing instrumentation point in $file" }
    [IO.File]::WriteAllText($path, ($source -replace $pattern, $replacement))
}
Update-ProbeSource WidgetSettings.cs '(?s)FilePath = Path.Combine\(.*?\);' 'FilePath = Path.Combine(AppContext.BaseDirectory, "probe.json");'
Update-ProbeSource App.xaml.cs 'BatteryWidget\.795CA175' 'GlanceProbe.795CA175'
Update-ProbeSource App.xaml.cs 'MainWindow.Show\(\);' "MainWindow.Show(); ((MainWindow)MainWindow).Probe($Seconds, $Cycles);"
Update-ProbeSource MainWindow.xaml.cs 'private void RefreshBattery\(\)\s*\{' 'private void RefreshBattery() { powerReads++;'
Update-ProbeSource Monitoring.cs 'busy = true;' 'busy = true; scans++;'
Copy-Item "$PSScriptRoot\Probe.cs.txt" "$dir\Probe.cs"
if ($Regression) {
    Update-ProbeSource ClockWindow.cs 'internal sealed class Clock' 'internal sealed partial class Clock'
    Copy-Item "$PSScriptRoot\Regression.cs.txt" "$dir\Regression.cs"
    Update-ProbeSource Probe.cs 'Sample\("idle"\);\s*for' 'await Regression(); Sample("idle"); for'
    Update-ProbeSource AlertsWindow.xaml.cs 'SystemSounds\.Exclamation\.Play\(\);' 'System.Diagnostics.Debug.WriteLine("Test alert");'
}
& "$env:ProgramFiles\dotnet\dotnet.exe" build $dir -c Release -o "$dir\bin\Run" -p:NuGetAudit=false
if ($LASTEXITCODE) { throw 'Probe build failed' }
$log = "$dir\bin\Run\metrics.csv"
Write-Output $log
$process = Start-Process "$dir\bin\Run\BatteryWidget.exe" -PassThru -WindowStyle Hidden
if ($Seconds -ge 70 -and !$process.WaitForExit(65000)) {
    try {
        $memory = Get-CimInstance Win32_PerfFormattedData_PerfProc_Process -Filter "IDProcess = $($process.Id)"
        if ($memory) {
            $memory | Select-Object WorkingSetPrivate,WorkingSet,PrivateBytes | Export-Csv "$dir\memory.csv" -NoTypeInformation
            Write-Output ("Private working set at 65s = {0:N2} MiB" -f ($memory.WorkingSetPrivate / 1MB))
        }
    } catch { Write-Warning "Private working set unavailable. $($_.Exception.Message)" }
}
if (!$process.WaitForExit(1000 * ($Seconds + 5 * $Cycles + 90))) {
    throw "Probe timed out. Check $log and process $($process.Id)."
}
if ($Regression -and (Test-Path "$dir\bin\Run\checks.txt")) { Get-Content "$dir\bin\Run\checks.txt" }
if ($process.ExitCode -or !(Test-Path $log)) { throw 'Probe failed or another probe is running' }
if ((Get-Content $log -Tail 1) -notmatch '^done,') { throw 'Probe incomplete' }

$rows = Import-Csv $log
$idle = @($rows | Where-Object stage -eq idle)
$first = $idle[0]
$last = $idle[-1]
$cpu = 100 * ([long]$last.cpuMs - [long]$first.cpuMs) / ([long]$last.ms - [long]$first.ms)
[pscustomobject]@{
    IdleSeconds = [Math]::Round(([long]$last.ms - [long]$first.ms) / 1000, 2)
    CpuPercentOneCore = [Math]::Round($cpu, 3)
    MeanWorkingSetMiB = [Math]::Round(($idle | Measure-Object workingKiB -Average).Average / 1024, 2)
    MeanPrivateCommitMiB = [Math]::Round(($idle | Measure-Object privateKiB -Average).Average / 1024, 2)
    PowerReadsDuringIdle = [int]$last.powerReads - [int]$first.powerReads
    BluetoothScansDuringIdle = [int]$last.scans - [int]$first.scans
    CompletedCycles = $Cycles
}
$rows | Where-Object stage -Like "cycle*" | Select-Object stage,heapKiB,handles,privateKiB | Format-Table
