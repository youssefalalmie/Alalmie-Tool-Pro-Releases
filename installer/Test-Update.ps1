param(
    [Parameter(Mandatory)][string]$Installer,
    [Parameter(Mandatory)][string]$Target
)
$ErrorActionPreference = 'Stop'
$Installer = (Resolve-Path $Installer).Path
$exe = Join-Path $Target 'Alalmie.Tool.exe'
$manifest = Join-Path $Target 'build-version.json'
$helper = Join-Path $Target 'Alalmie.Update.exe'
$expected = Get-Content $manifest -Raw | ConvertFrom-Json
$staging = Join-Path (Split-Path $Target) ('Update staging ' + [guid]::NewGuid().ToString('N'))
New-Item $staging -ItemType Directory | Out-Null
$stagedHelper = Join-Path $staging 'Alalmie.Update.exe'
Copy-Item $helper $stagedHelper
$savedData = Join-Path $Target 'existing-user-data.txt'
Set-Content $savedData 'keep this data'
Set-Content $manifest '{"run_number":0,"commit":"old"}'
$readyName = 'Local\Alalmie.Tool.Pro.UpdateReady.' + [guid]::NewGuid().ToString('N')
$ready = [Threading.EventWaitHandle]::new($false, [Threading.EventResetMode]::ManualReset, $readyName)
$adb = [IO.Path]::GetFullPath((Join-Path $Target 'platform-tools/adb.exe'))
$parent = $handoff = $relaunched = $null
$handoffLog = Join-Path $staging 'handoff.log'
try {
    & $adb 'start-server'
    if ($LASTEXITCODE -ne 0) { throw 'Could not start the test ADB server' }
    $adbServer = Get-Process adb | Where-Object { $_.Path -eq $adb } | Select-Object -First 1
    if (!$adbServer) { throw 'Expected the installed copy of ADB to own the test server' }
    $parent = Start-Process (Get-Process -Id $PID).Path -ArgumentList '-NoProfile', '-Command', 'Start-Sleep -Seconds 60' -WindowStyle Hidden -PassThru
    $start = [Diagnostics.ProcessStartInfo]::new($stagedHelper)
    $start.UseShellExecute = $false
    foreach ($arg in @([string]$parent.Id, $exe, $Installer, [string]$expected.run_number, $expected.commit, $readyName)) {
        $start.ArgumentList.Add($arg)
    }
    $handoff = [Diagnostics.Process]::Start($start)
    if (!$ready.WaitOne(15000)) { throw 'Update helper did not acknowledge the handoff' }
    if ((Get-Content $manifest -Raw | ConvertFrom-Json).run_number -ne 0) { throw 'Setup ran before the app exited' }
    $parent.Kill()
    if (!$handoff.WaitForExit(180000) -or $handoff.ExitCode -ne 0) { throw 'Update handoff failed' }
    if (!$adbServer.WaitForExit(5000)) { throw 'Original ADB server remained running' }
    $actual = Get-Content $manifest -Raw | ConvertFrom-Json
    if ($actual.run_number -ne $expected.run_number -or $actual.commit -ne $expected.commit) { throw 'Wrong build installed' }
    if ((Get-Content $savedData) -ne 'keep this data') { throw 'Existing user data was changed' }
    $result = Get-Content $handoffLog -Raw
    if ($result -notmatch 'Verified build \d+; launched .* \(PID (\d+)\)') { throw 'Verified relaunch missing' }
    $relaunched = Get-Process -Id ([int]$Matches[1])
    if ($relaunched.Path -ne $exe) { throw 'Wrong executable relaunched' }
    if (!$relaunched.WaitForInputIdle(20000) -or $relaunched.HasExited) { throw 'Updated app failed to start' }
}
finally {
    if (Test-Path $handoffLog) { Get-Content $handoffLog }
    if (!$relaunched -and (Test-Path $handoffLog) -and (Get-Content $handoffLog -Raw) -match 'launched .* \(PID (\d+)\)') {
        $relaunched = Get-Process -Id ([int]$Matches[1]) -ErrorAction SilentlyContinue
    }
    foreach ($process in @($relaunched, $parent, $handoff)) {
        if ($process -and !$process.HasExited) { $process.Kill() }
    }
    & $stagedHelper '--stop-adb' $Target
    $ready.Dispose()
}
