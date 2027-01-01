param(
    [string]$Database = '../Crystal.Database/Jev',
    [switch]$SkipBuild,
    [switch]$PortableOnly,
    [switch]$CheckRoutes,
    [switch]$CheckHunt,
    [switch]$CheckRevive,
    [switch]$CheckPartialAssets,
    [switch]$CheckInstalledAssets,
    [switch]$CheckSaves
)
$ErrorActionPreference = 'Stop'
# Explicit paths are relative to the caller. The default follows the source
# checkout or the unpacked package, even when invoked from elsewhere.
if ($PortableOnly -and ($PSBoundParameters.ContainsKey('Database') -or $CheckRoutes -or $CheckHunt -or
    $CheckRevive -or $CheckPartialAssets -or $CheckInstalledAssets -or $CheckSaves)) {
    throw 'Run -PortableOnly separately from the Jev tests.'
}
if ($PSBoundParameters.ContainsKey('Database')) {
    $Database = (Resolve-Path -LiteralPath $Database).Path
}
$overrides = @{}
foreach ($key in 'CRYSTAL_ASSETS','CRYSTAL_DATABASE','CRYSTAL_LOCAL_SERVER') {
    $overrides[$key] = [Environment]::GetEnvironmentVariable($key, 'Process')
}
# Also shipped inside the self-contained zip, beside Client/ and Helpers/.
$package = Test-Path -LiteralPath (Join-Path $PSScriptRoot 'Client/Client.exe')
if ($package) {
    $SkipBuild = $true
    Push-Location -LiteralPath $PSScriptRoot
} else {
    Push-Location -LiteralPath (Join-Path $PSScriptRoot '..')
}
try {
    foreach ($key in $overrides.Keys) {
        [Environment]::SetEnvironmentVariable($key, $null, 'Process')
    }
    if (-not $SkipBuild) {
        & ./Client/Platform/build-windows.ps1
        dotnet build Client/Client.csproj -p:UsedAvaloniaProducts= -c Release -f net8.0-windows7.0 -r win-x64 --no-self-contained
        if ($LASTEXITCODE) { throw 'Windows compatibility build failed' }
        foreach ($project in 'MacAssets','MacDrawing','MacHero','MacCreatures','MacInput','MacInventory','MacNetwork','MacShop','MacQuests','CombatDamage','ItemSecurity') {
            dotnet run --project "Tests/$project" -c Release -p:UsedAvaloniaProducts=
            if ($LASTEXITCODE) { throw "$project failed" }
            if ($project -eq 'MacInventory') {
                dotnet run --project Tests/MacInventory -c Release --no-build -- --library
                if ($LASTEXITCODE) { throw 'MacInventory synthetic library checks failed' }
            }
        }
    }
    $root = if ($package) { $PSScriptRoot } else { Join-Path $PWD 'Build/Crystal-win-x64' }
    $results = if ($package) { [System.IO.Path]::GetTempPath() } else { Join-Path $PWD 'Build' }
    $exe = Join-Path $root 'Client/Client.exe'
    $resultDir = Join-Path $results ('win-verify-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $resultDir | Out-Null
    if ($PortableOnly) {
        $python = (Get-Command python -CommandType Application -ErrorAction Stop | Select-Object -First 1).Source
        & $python (Join-Path $PSScriptRoot 'check-portable.py') --client $exe --results $resultDir
        if ($LASTEXITCODE) { throw "Portable client check failed in $resultDir" }
        & $python (Join-Path $PSScriptRoot 'check-patch.py') $exe
        if ($LASTEXITCODE) { throw 'Synthetic patch regression failed' }
        Write-Host "Windows package passed without external assets. Frames in $resultDir"
        return
    }
    $data = (Resolve-Path -LiteralPath $Database).Path
    foreach ($job in 'Warrior','Wizard','Taoist','Assassin','Archer') {
        $dest = Join-Path $resultDir $job
        $process = Start-Process -FilePath $exe -PassThru -Wait `
            -RedirectStandardOutput "$dest.log" -RedirectStandardError "$dest.errors.log" `
            -ArgumentList ('--verify "{0}" --database "{1}" --class {2}' -f $dest,$data,$job)
        if ($process.ExitCode -ne 0) { throw "$job verification failed ($($process.ExitCode)), see $dest.errors.log" }
        $screens = @('roster','scene','skill')
        if ($job -eq 'Warrior') {
            if (-not (Select-String -LiteralPath "$dest.log" -Pattern '^BASIC_ATTACK_PASS hits=3 ' -Quiet)) {
                throw "Missing server-confirmed basic attacks in $dest.log"
            }
            $screens += 'assets','walk','attack','inventory','map','character','status','stats','skills','assign','potion','consumed'
        }
        if ($job -in 'Wizard','Archer') { $screens += 'flight' }
        if ($job -eq 'Wizard') { $screens += 'help','store','variants','quantity','bought','sell','sold' }
        if ($job -eq 'Taoist') { $screens += 'offer','delivery','journal','hand-in','reward' }
        if ($job -eq 'Archer') { $screens += 'routes','valley','return','mud-wall','school','castle','bichon-wall','camp' }
        foreach ($screen in $screens) {
            if ((Get-Item -LiteralPath "$dest/$screen.png").Length -lt 1024) { throw "$job $screen capture is empty" }
        }
    }
    if ($CheckInstalledAssets -or $CheckPartialAssets) {
        $python = Get-Command python -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
        if (-not $python) { throw 'Python 3.9+ is needed for library verification.' }
    }
    if ($CheckInstalledAssets) {
        $script = Join-Path $PSScriptRoot 'check-installed-assets.py'
        & $python.Source $script --client $exe --database $data --results $resultDir
        if ($LASTEXITCODE) { throw "Installed library verification failed in $resultDir" }
    }
    if ($CheckPartialAssets) {
        $script = Join-Path $PSScriptRoot 'check-partial-assets.py'
        & $python.Source $script --client $exe --database $data --results $resultDir
        if ($LASTEXITCODE) { throw "Partial artwork verification failed in $resultDir" }
    }
    if ($CheckHunt) {
        $world = Join-Path $resultDir 'hunt-verify'
        New-Item -ItemType Directory -Path $world | Out-Null
        foreach ($stage in 'hunt','return-hunt') {
            $log = Join-Path $world $stage
            $process = Start-Process -FilePath $exe -PassThru -Wait `
                -RedirectStandardOutput "$log.log" -RedirectStandardError "$log.errors.log" `
                -ArgumentList ('--verify "{0}" --database "{1}" --class Archer --verify-session {2}' -f $world,$data,$stage)
            if ($process.ExitCode -ne 0) { throw "Hunt check $stage failed, see $log.errors.log" }
            $frames = if ($stage -eq 'hunt') { 'target','drop','approach','pickup','bag' } else { 'restored' }
            foreach ($image in $frames) {
                if ((Get-Item -LiteralPath "$world/$stage/Archer/$image.png").Length -lt 1024) { throw "Missing $stage $image" }
            }
        }
    }
    if ($CheckRevive) {
        $world = Join-Path $resultDir 'revive-verify'
        New-Item -ItemType Directory -Path $world | Out-Null
        foreach ($stage in 'revive','return-revive') {
            $log = Join-Path $world $stage
            $process = Start-Process -FilePath $exe -PassThru -Wait `
                -RedirectStandardOutput "$log.log" -RedirectStandardError "$log.errors.log" `
                -ArgumentList ('--verify "{0}" --database "{1}" --class Wizard --verify-session {2}' -f $world,$data,$stage)
            if ($process.ExitCode -ne 0) { throw "Revive check $stage failed, see $log.errors.log" }
            $frames = if ($stage -eq 'revive') { 'death','wait','revival','walk' } else { 'restored' }
            foreach ($image in $frames) {
                if ((Get-Item -LiteralPath "$world/$stage/Wizard/$image.png").Length -lt 1024) { throw "Missing $stage $image" }
            }
        }
    }
    if ($CheckRoutes) {
        $world = Join-Path $resultDir 'route-verify'
        New-Item -ItemType Directory -Path $world | Out-Null
        foreach ($stage in 'enter','leave','cave') {
            $job = if ($stage -eq 'cave') { 'Archer' } else { 'Warrior' }
            $log = Join-Path $world "$stage-$job"
            $process = Start-Process -FilePath $exe -PassThru -Wait `
                -RedirectStandardOutput "$log.log" -RedirectStandardError "$log.errors.log" `
                -ArgumentList ('--verify "{0}" --database "{1}" --class {2} --verify-session {3}' -f $world,$data,$job,$stage)
            if ($process.ExitCode -ne 0) { throw "Route check $stage failed, see $log.errors.log" }
            $frame = if ($stage -eq 'enter') { 'inside' } else { 'returned' }
            if ((Get-Item -LiteralPath "$world/$stage/$job/$frame.png").Length -lt 1024) { throw "Missing $stage screenshot" }
        }
    }
    if ($CheckSaves) {
        $world = Join-Path $resultDir 'save-verify'
        New-Item -ItemType Directory -Path $world | Out-Null
        foreach ($stage in 'play','resume','reward') {
            foreach ($job in 'Warrior','Wizard','Taoist','Assassin','Archer') {
                if (($stage -eq 'reward') -and ($job -ne 'Taoist')) { continue }
                $log = Join-Path $world "$stage-$job"
                $process = Start-Process -FilePath $exe -PassThru -Wait `
                    -RedirectStandardOutput "$log.log" -RedirectStandardError "$log.errors.log" `
                    -ArgumentList ('--verify "{0}" --database "{1}" --class {2} --verify-session {3}' -f $world,$data,$job,$stage)
                if ($process.ExitCode -ne 0) { throw "Save check $stage $job failed, see $log.errors.log" }
                foreach ($file in 'profile/Saves/Jev/Server.MirADB',"$stage/$job/progress.json") {
                    if ((Get-Item -LiteralPath (Join-Path $world $file)).Length -eq 0) { throw "Empty $file" }
                }
            }
        }
    }
    Write-Host "Windows client passed. Frames in $resultDir"
} finally {
    foreach ($key in $overrides.Keys) {
        [Environment]::SetEnvironmentVariable($key, $overrides[$key], 'Process')
    }
    Pop-Location
}
