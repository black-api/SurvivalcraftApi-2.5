#requires -Version 7.4
[CmdletBinding()]
param(
    [ValidateRange(1,100)][int]$Rounds = 20,
    [string]$GameDir = (Join-Path $PSScriptRoot '../../Survivalcraft.Windows/bin/Debug'),
    [string]$RecoveryDir,
    [ValidateSet('Creative','Survival','Adventure')][string]$GameMode = 'Creative'
)

$ErrorActionPreference = 'Stop'
if (!$IsWindows) { throw 'This smoke test uses the Windows desktop game.' }

$dotnet = (Get-Command dotnet -CommandType Application).Source
$GameDir = (Resolve-Path -LiteralPath $GameDir).Path
if ($RecoveryDir) { $RecoveryDir = (Resolve-Path -LiteralPath $RecoveryDir).Path }

# Build separate copies of the same hook against the actual assemblies of each game.
function Build-SmokeHook([string]$Source, [string]$Configuration) {
    $files = @('Survivalcraft.dll','Engine.dll','Comms.dll','Survivalcraft.deps.json','Survivalcraft.runtimeconfig.json')
    if ($Configuration -eq 'Recovery') { $files += 'EntitySystem.Android.Net.dll' }
    else { $files += 'EntitySystem.dll','Content.zip','init.js' }
    foreach ($file in $files) {
        if (!(Test-Path -LiteralPath (Join-Path $Source $file) -PathType Leaf)) { throw "Missing game file $file under $Source" }
    }
    & $dotnet build "$PSScriptRoot/NetworkSmoke.csproj" "-p:GameDir=$Source" -p:NuGetAudit=false -c $Configuration -m:1 /nr:false -v:q
    if ($LASTEXITCODE) { throw "Failed to build $Configuration startup hook." }
}

function Invoke-SmokePair([string]$RecoveryRole) {
    $root = Join-Path $PSScriptRoot ('bin/Smoke/' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $root | Out-Null
    New-Item -ItemType File -Path "$root/isolated.flag" | Out-Null
    Write-Host "Smoke logs and temporary worlds: $root"
    $port = Get-Random -Minimum 48000 -Maximum 51000
    $password = [guid]::NewGuid().ToString('N').Substring(0,16)
    $processes = @{}
    try {
        foreach ($role in 'host','client') {
            $dir = Join-Path $root $role
            $isRecovery = $RecoveryRole -eq $role
            $source = if ($isRecovery) { $RecoveryDir } else { $GameDir }
            $configuration = if ($isRecovery) { 'Recovery' } else { 'Debug' }
            New-Item -ItemType Directory -Path "$dir/doc" | Out-Null
            # Only copy runtime files. The test never starts an executable in the supplied directories.
            foreach ($file in Get-ChildItem -LiteralPath $source -File) {
                if ($file.Name -match '\.dll$|^Survivalcraft\.(deps|runtimeconfig)\.json$|^Content\.zip$|^init\.js$') {
                    Copy-Item -LiteralPath $file.FullName -Destination $dir
                }
            }
            if ($isRecovery) {
                $native = Join-Path $source 'runtimes/win-x64/native'
                if (Test-Path -LiteralPath $native) {
                    New-Item -ItemType Directory -Path "$dir/runtimes/win-x64/native" | Out-Null
                    Get-ChildItem -LiteralPath $native -File -Filter '*.dll' | Copy-Item -Destination "$dir/runtimes/win-x64/native"
                }
            }
            else {
                @"
<Settings>
  <Value Name="PlayerGuid" Type="System.Guid" Value="$([guid]::NewGuid())" />
  <Value Name="FileAssociationEnabled" Type="bool" Value="False" />
</Settings>
"@ | Set-Content "$dir/doc/Settings.xml" -Encoding utf8
            }
            $hash = (Get-FileHash -LiteralPath "$dir/Survivalcraft.dll" -Algorithm SHA256).Hash
            $kind = if ($isRecovery) { 'Recovery' } else { 'API' }
            "$role $kind Survivalcraft.dll $hash" | Add-Content -LiteralPath "$root/versions.txt"
            Copy-Item -LiteralPath "$PSScriptRoot/bin/$configuration/net10.0-windows/Tests.dll" -Destination "$dir/Tests.dll" -Force
            $environment = @{
                DOTNET_STARTUP_HOOKS = "$dir/Tests.dll"
                SC_SMOKE_ROOT = $root
                SC_SMOKE_ROLE = $role
                SC_SMOKE_MODE = $GameMode
                SC_SMOKE_ROUNDS = [string]$Rounds
                SC_SMOKE_PORT = [string]$port
                SC_SMOKE_PASSWORD = $password
                HTTP_PROXY = 'http://127.0.0.1:1'
                HTTPS_PROXY = 'http://127.0.0.1:1'
                NO_PROXY = 'localhost,127.0.0.1'
            }
            $processes[$role] = Start-Process -FilePath $dotnet -ArgumentList 'Survivalcraft.dll' -WindowStyle Hidden -WorkingDirectory $dir `
                -RedirectStandardOutput "$dir/out.log" -RedirectStandardError "$dir/err.log" -Environment $environment -PassThru
        }
        $watch = [System.Diagnostics.Stopwatch]::StartNew()
        while ($processes.Values.Where({ !$_.HasExited }).Count) {
            if ($watch.Elapsed.TotalSeconds -gt (120 + 20 * $Rounds)) { throw "Test timed out. See $root" }
            foreach ($role in $processes.Keys) {
                if ($processes[$role].HasExited -and $processes[$role].ExitCode -ne 0) { throw "$role exited with an error. See $root/$role" }
            }
            Start-Sleep -Milliseconds 300
        }
        foreach ($role in $processes.Keys) {
            $log = Get-Content -LiteralPath "$root/$role/smoke.log" -Raw
            if ($processes[$role].ExitCode -ne 0 -or $log.Contains('FAIL') -or !$log.Contains("PASS $Rounds rounds")) {
                throw "Smoke test failed for $role. See $root/$role"
            }
        }
        if ($RecoveryRole) {
            $apiRole = if ($RecoveryRole -eq 'host') { 'client' } else { 'host' }
            $original = Get-Content -LiteralPath "$root/$RecoveryRole/templates.txt"
            $api = Get-Content -LiteralPath "$root/$apiRole/templates.txt"
            if ($original.Count -ne 80) { throw "Expected 80 recovery templates, found $($original.Count)" }
            for ($i = 0; $i -lt $original.Count; $i++) {
                if ($original[$i] -cne $api[$i]) { throw "Template index $i differs. See $root" }
            }
            Write-Host "PASS $($original.Count) protocol 7 template IDs (recovery $RecoveryRole)"
        }
        Write-Host "PASS $Rounds local host/client rounds in $([int]$watch.Elapsed.TotalSeconds)s"
    }
    finally {
        foreach ($p in $processes.Values) {
            if (!$p.HasExited) { $p.Kill() }
            $p.Dispose()
        }
    }
}

Build-SmokeHook $GameDir Debug
if ($RecoveryDir) {
    Build-SmokeHook $RecoveryDir Recovery
    Invoke-SmokePair host
    Invoke-SmokePair client
}
else {
    Invoke-SmokePair
}
