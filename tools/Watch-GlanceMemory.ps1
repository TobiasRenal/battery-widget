param(
    [Parameter(Mandatory)][int]$ProcessId,
    [ValidateRange(1,1440)][int]$Minutes = 120
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$process = Get-Process -Id $ProcessId
if ($process.ProcessName -ne 'BatteryWidget' -or !$process.Path.StartsWith("$root\bin\",[StringComparison]::OrdinalIgnoreCase)) {
    throw 'Expected a Glance instance from this workspace.'
}
$log = Join-Path $root "bin\Memory-$ProcessId.csv"
$started = [DateTime]::UtcNow
function Write-GlanceSample([string]$stage) {
    $process.Refresh()
    [pscustomobject]@{
        utc = [DateTime]::UtcNow.ToString('o')
        elapsedSeconds = [int]([DateTime]::UtcNow - $started).TotalSeconds
        stage = $stage
        workingKiB = [long]($process.WorkingSet64 / 1KB)
        privateKiB = [long]($process.PrivateMemorySize64 / 1KB)
        handles = $process.HandleCount
        cpuMs = [long]$process.TotalProcessorTime.TotalMilliseconds
    } | Export-Csv -Path $log -NoTypeInformation -Append
}
Write-GlanceSample 'start'
for ($minute = 1; $minute -le $Minutes; $minute++) {
    if ($process.WaitForExit(60000)) { return }
    if ($minute -eq $Minutes) { Write-GlanceSample 'done' }
    else { Write-GlanceSample 'sample' }
}