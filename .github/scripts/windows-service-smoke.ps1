# Installs the server as a Windows service on a throwaway machine and proves that it runs.
# Without -PreviousSetup: a clean install, then the same installer over the running service, then over
# a service made by an old installer. With -PreviousSetup: that stable first, then the new build over it.
param(
  [Parameter(Mandatory)] [string] $Setup,
  [string] $PreviousSetup
)

$ErrorActionPreference = 'Stop'
$serviceName = 'NoMercyMediaServer'
$installDir = Join-Path $env:ProgramFiles 'NoMercy MediaServer'
$settingsKey = 'HKLM:\SOFTWARE\NoMercy\MediaServer'
$serviceTimeout = [TimeSpan]::FromSeconds(120)

function Install-Server([string] $installer, [string] $label) {
  $log = "install-$($label -replace '\W+', '-').log"
  $arguments = '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/TASKS=installservice', "/LOG=$log"
  $process = Start-Process -FilePath $installer -PassThru -Wait -ArgumentList $arguments
  Write-Host "${label}: installer exit code $($process.ExitCode)"
  Select-String -Path $log -Pattern 'service process' | ForEach-Object { Write-Host "${label}: $($_.Line)" }
  if ($process.ExitCode -ne 0) {
    Get-Content $log -Tail 50 | Out-Host
    throw "${label}: the installer failed"
  }
}

function Wait-ServiceStatus([string] $status, [string] $label) {
  $watch = [Diagnostics.Stopwatch]::StartNew()
  $service = Get-Service $serviceName
  try {
    $service.WaitForStatus($status, $serviceTimeout)
  } catch {
    sc.exe qc $serviceName | Out-Host
    throw "${label}: the service is $($service.Status), not $status, after $serviceTimeout"
  }
  Write-Host "${label}: $status after $([int] $watch.Elapsed.TotalSeconds) s"
}

function Assert-ServiceInstall([string] $label) {
  Wait-ServiceStatus 'Running' $label

  # Without this value the Launcher shows "Disconnected" next to a healthy service.
  $saved = (Get-ItemProperty $settingsKey -ErrorAction SilentlyContinue).ManagementUserSid
  $current = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
  if ($saved -ne $current) { throw "${label}: the desktop user is '$saved', expected '$current'" }

  $config = sc.exe qc $serviceName | Out-String
  if ($config -notmatch '--service') { throw "${label}: the service starts without --service: $config" }
  Write-Host "${label}: PASS"
}

if ($PreviousSetup) {
  Install-Server $PreviousSetup 'previous stable'
  sc.exe query $serviceName | Out-Host
  Install-Server $Setup 'update from the previous stable'
  Assert-ServiceInstall 'update from the previous stable'
  exit 0
}

Install-Server $Setup 'clean install'
Assert-ServiceInstall 'clean install'

Install-Server $Setup 'update over the running service'
Assert-ServiceInstall 'update over the running service'

# An old installer left a bare binPath, without --service.
sc.exe stop $serviceName | Out-Null
Wait-ServiceStatus 'Stopped' 'stop'
sc.exe config $serviceName binPath= "`"$installDir\NoMercyMediaServer.exe`"" | Out-Host
Install-Server $Setup 'update over an old service entry'
Assert-ServiceInstall 'update over an old service entry'

$uninstaller = Get-ChildItem $installDir -Filter 'unins*.exe' | Select-Object -First 1
$removal = Start-Process -FilePath $uninstaller.FullName -PassThru -Wait -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART'
Write-Host "uninstall: exit code $($removal.ExitCode)"
exit $removal.ExitCode
