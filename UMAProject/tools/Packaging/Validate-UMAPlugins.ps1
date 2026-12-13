param(
    [string]$UnityPath = '',
    [string]$ValidationProject = 'tmp/UMAPluginCoreValidation',
    [string]$CoreDirectory = 'Build/CorePackage',
    [string]$PackageDirectory = 'Build/Plugins',
    [switch]$Graphics,
    [string]$FirstUpgradeParent = '',
    [ValidateRange(0,6)][int]$FirstMatrixStep = 0,
    [ValidateRange(1, 1440)][int]$TimeoutMinutes = 180,
    [ValidateRange(0, 128)][int]$JobWorkerCount = 0,
    [string[]]$Phases = @('Absent','Install','Installed','Update','Remove','Removed','Reinstall','Reinstalled')
)
$ErrorActionPreference = 'Stop'
$Phases = @(($Phases -join ',') -split ',')
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$project = [IO.Path]::GetFullPath((Join-Path $repo $ValidationProject))
$allowed = [IO.Path]::GetFullPath((Join-Path $repo 'tmp')).TrimEnd('\') + '\'
if (-not $project.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) { throw 'Validation project must be below this checkout/tmp.' }
if (Test-Path -LiteralPath (Join-Path $project 'Temp/UnityLockfile')) {
    try { $lock = [IO.File]::Open((Join-Path $project 'Temp/UnityLockfile'), 'Open', 'ReadWrite', 'None'); $lock.Dispose() }
    catch { throw 'Validation editor is already running.' }
}
$core = Join-Path $repo $CoreDirectory
$packages = Join-Path $repo $PackageDirectory
if (-not (Test-Path -LiteralPath (Join-Path $core 'package.json'))) { throw 'Build plugin packages and core staging first.' }
if ($Phases[0] -eq 'Absent' -and (Test-Path -LiteralPath (Join-Path $project 'Assets'))) {
    $assets = [IO.Path]::GetFullPath((Join-Path $project 'Assets'))
    if (-not (Test-Path -LiteralPath (Join-Path $assets 'Editor/UMAPluginMigrationSmoke.cs')) -and
        @(Get-ChildItem -LiteralPath $assets -Force).Count -gt 0) {
        throw 'This validation folder contains another project. Choose a new ValidationProject.'
    }
    if (Test-Path -LiteralPath (Join-Path $project 'Library/UMA/ContentInstaller/pending.json')) {
        throw 'Resolve the previous validation import transaction before starting a fresh cycle.'
    }
    $backup = [IO.Path]::GetFullPath((Join-Path $project ('PreviousAssets-' + [Guid]::NewGuid().ToString('N'))))
    $projectPrefix = $project.TrimEnd('\') + '\'
    if (-not $assets.StartsWith($projectPrefix, [StringComparison]::OrdinalIgnoreCase) -or
        -not $backup.StartsWith($projectPrefix, [StringComparison]::OrdinalIgnoreCase)) { throw 'Unsafe validation reset paths.' }
    if (((Get-Item -LiteralPath $assets).Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 -or
        @(Get-ChildItem -LiteralPath $assets -Recurse -Force | Where-Object {
            ($_.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0
        }).Count -gt 0) { throw 'Validation reset does not follow junctions or symbolic links.' }
    Move-Item -LiteralPath $assets -Destination $backup
}
foreach ($folder in @('Assets/Editor','Packages/com.umasteeringgroup.uma','ProjectSettings')) {
    New-Item -ItemType Directory -Path (Join-Path $project $folder) -Force | Out-Null
}
Copy-Item -Path (Join-Path $core '*') -Destination (Join-Path $project 'Packages/com.umasteeringgroup.uma') -Recurse -Force
Copy-Item -LiteralPath (Join-Path $repo 'ProjectSettings/ProjectVersion.txt') -Destination (Join-Path $project 'ProjectSettings/ProjectVersion.txt') -Force
if (-not (Test-Path -LiteralPath (Join-Path $project 'Packages/manifest.json'))) {
    Copy-Item -LiteralPath (Join-Path $repo 'Packages/manifest.json') -Destination (Join-Path $project 'Packages/manifest.json')
}
if ($Phases -contains 'CoreTests') {
    $manifestPath = Join-Path $project 'Packages/manifest.json'
    $manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    $testables = @($manifest.testables) + @('com.umasteeringgroup.uma')
    $manifest | Add-Member -NotePropertyName testables -NotePropertyValue @($testables | Where-Object { $_ } | Select-Object -Unique) -Force
    [IO.File]::WriteAllText($manifestPath, ($manifest | ConvertTo-Json -Depth 10))
}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Validation/UMAPluginMigrationSmoke.cs') -Destination (Join-Path $project 'Assets/Editor/UMAPluginMigrationSmoke.cs') -Force
$settings = Join-Path $repo 'Assets/UMA/InternalDataStore/InGame/Resources/UMASettings.asset'
$bytes = [IO.File]::ReadAllBytes($settings)
if ([Text.Encoding]::ASCII.GetString($bytes, 0, [Math]::Min(10,$bytes.Length)) -notlike '%YAML 1.1*') { throw 'Expected text-serialized UMASettings for version verification.' }
$umaVersion = [regex]::Match([IO.File]::ReadAllText($settings), '(?m)^\s*UMAVersion:\s*(.+)$').Groups[1].Value.Trim()
$unityVersion = [regex]::Match([IO.File]::ReadAllText((Join-Path $repo 'ProjectSettings/ProjectVersion.txt')), 'm_EditorVersion:\s*([^\r\n]+)').Groups[1].Value.Trim()
$package = Get-Content -LiteralPath (Join-Path $core 'package.json') -Raw | ConvertFrom-Json
$archive = Join-Path $packages ('OverlayPainter-' + $package.version + '.unitypackage')
if (!$UnityPath) { $UnityPath = Join-Path $env:ProgramFiles "Unity\Hub\Editor\$unityVersion\Editor\Unity.exe" }
if (-not (Test-Path -LiteralPath $UnityPath -PathType Leaf)) { throw "Editor missing: $UnityPath" }
# Pipeline archives refer to the shared texture tree, which is supplied separately.
# Only seed missing, catalogued texture files in the disposable consumer.
if ($Phases -contains 'Upgrade' -or $Phases -contains 'Matrix' -or $Phases -contains 'Parents') {
    $support = @(Get-ChildItem -LiteralPath (Join-Path $project 'Assets/UMA/SRP') -Filter 'UMA*Manifest.json' -File)
    if ($support.Count -ne 1) { throw "Install exactly one UMA support archive in $project first." }
    $manifest = Get-Content -LiteralPath $support[0].FullName -Raw | ConvertFrom-Json
    foreach ($shared in $manifest.sharedPaths) {
        if ($shared -cnotmatch '^Assets/UMA/SRP/Textures(/[^/:\\]+)*$' -or
            $shared.Split('/') -contains '..' -or $shared.Split('/') -contains '.') { throw "Unsafe shared path: $shared" }
        foreach ($relative in @($shared, "$shared.meta")) {
            $source = Join-Path $repo $relative
            $target = Join-Path $project $relative
            if (Test-Path -LiteralPath $target) { continue }
            if (Test-Path -LiteralPath $source -PathType Container) {
                New-Item -ItemType Directory -Path $target -Force | Out-Null
            } else {
                New-Item -ItemType Directory -Path (Split-Path -Parent $target) -Force | Out-Null
                Copy-Item -LiteralPath $source -Destination $target
            }
        }
    }
}
if ($Phases -contains 'Workflows' -and (Test-Path -LiteralPath (Join-Path $project 'Assets/UMA/SRP/UMAURPManifest.json'))) {
    # Use the matching source project's renderer settings only in this temporary consumer.
    $settingsFolder = Join-Path $project 'Assets/UMAValidation'
    New-Item -ItemType Directory -Path $settingsFolder -Force | Out-Null
    foreach ($file in 'PC_RPAsset.asset','PC_Renderer.asset','DefaultVolumeProfile.asset') {
        foreach ($name in $file, "$file.meta") {
            if (-not (Test-Path -LiteralPath (Join-Path $settingsFolder $name))) {
                Copy-Item -LiteralPath (Join-Path $repo "Assets/UMA/Settings/$name") -Destination $settingsFolder
            }
        }
    }
}
foreach ($phase in $Phases) {
    if ($phase -notin @('Absent','Install','Installed','Update','Remove','Removed','Reinstall','Reinstalled',
        'InstallTests','PersistenceTests','CoreTests','Catalog','Matrix','Upgrade','CleanReplace','MaskUpgrade','Prerequisites','Parents','RemoveAll','Workflows','Player','InstallAll','ReinstallAll','RemoveTests','VerifyRemoved')) {
        throw "Unknown validation phase $phase"
    }
    if ($phase -in @('InstallAll','ReinstallAll')) {
        $local = Join-Path $project 'Build/Plugins'
        New-Item -ItemType Directory -Path $local -Force | Out-Null
        $archives = @(Get-ChildItem -LiteralPath $packages -File -Filter "*-$($package.version).unitypackage")
        if ($archives.Count -ne 15) { throw "Expected 15 archives in $packages" }
        foreach ($item in $archives) {
            $target = Join-Path $local $item.Name
            if (Test-Path -LiteralPath $target) {
                if ((Get-FileHash -LiteralPath $target).Hash -ne (Get-FileHash -LiteralPath $item.FullName).Hash) {
                    throw "Conflicting local package: $target"
                }
            } else { Copy-Item -LiteralPath $item.FullName -Destination $target }
        }
    }
    $phaseStart = [DateTime]::UtcNow.AddSeconds(-1)
    $log = Join-Path $project ('plugin-' + $phase + '.log')
    $phaseArchive = if ($phase -eq 'InstallTests') { Join-Path $packages ('OverlayPainterTests-' + $package.version + '.unitypackage') } else { $archive }
    $arguments = @('-batchmode','-nographics','-projectPath',('"'+$project+'"'),'-executeMethod','UMAPluginMigrationSmoke.Run',
        '-umaPluginPhase',$phase,'-umaPackages',('"'+$packages+'"'),'-umaPackageVersion',$package.version,'-umaPluginArchive',('"'+$phaseArchive+'"'),'-umaExpectedUnity',$unityVersion,
        '-umaExpectedUma',('"'+$umaVersion+'"'),'-logFile',('"'+$log+'"'))
    if ($phase -eq 'PersistenceTests' -or $phase -eq 'CoreTests') {
        $resultXml = Join-Path $project ('Library/plugin-' + $phase + '-tests.xml')
        $filter = if ($phase -eq 'CoreTests') { 'UMA.Editors.Tests.UMAPlugin' } else { 'UMA.TexturePaint.Editor.Tests.TexturePaintDocumentPersistenceTests' }
        $arguments = @('-batchmode','-projectPath',('"'+$project+'"'),'-runTests','-testPlatform','EditMode',
            '-testFilter',$filter,
            '-testResults',('"'+$resultXml+'"'),'-logFile',('"'+$log+'"'))
    }
    if ($phase -in @('Upgrade','Matrix') -and $FirstUpgradeParent) {
        $arguments += @('-umaFirstUpgradeParent', $FirstUpgradeParent)
    }
    if ($FirstMatrixStep -and $phase -eq 'Matrix') {
        if (!$FirstUpgradeParent) { throw 'FirstMatrixStep requires FirstUpgradeParent.' }
        $arguments += @('-umaFirstMatrixStep', $FirstMatrixStep)
    }
    if ($JobWorkerCount) { $arguments += @('-job-worker-count', $JobWorkerCount) }
    if ($Graphics -or $phase -in @('Workflows','Player')) { $arguments = @($arguments | Where-Object { $_ -ne '-nographics' }) }
    $process = Start-Process -FilePath $UnityPath -ArgumentList $arguments -WindowStyle Hidden -PassThru
    if (-not $process.WaitForExit($TimeoutMinutes*60*1000)) { $process.Kill(); throw "Plugin validation timed out: $phase" }
    if ($phase -eq 'PersistenceTests' -or $phase -eq 'CoreTests') {
        if ($process.ExitCode -ne 0 -or -not (Test-Path -LiteralPath $resultXml)) { throw "$phase failed. See $log and $resultXml" }
        if ((Get-Item -LiteralPath $resultXml).LastWriteTimeUtc -lt $phaseStart) { throw 'Stale test XML' }
        [xml]$tests = Get-Content -LiteralPath $resultXml -Raw
        $run = $tests.'test-run'
        if ([int]$run.failed -ne 0 -or [int]$run.passed -eq 0) { throw "$phase did not pass: $resultXml" }
        Write-Output "PASS $phase; passed=$($run.passed); skipped=$($run.skipped)"
        continue
    }
    $result = Join-Path $project ('Library/plugin-' + $phase + '.txt')
    if ($process.ExitCode -ne 0 -or -not (Test-Path -LiteralPath $result)) { throw "Plugin validation failed: $phase. See $log" }
    if ((Get-Item -LiteralPath $result).LastWriteTimeUtc -lt $phaseStart -or
        !(Get-Content -LiteralPath $result -Raw).StartsWith("PASS $phase;")) { throw "Invalid or stale result: $result" }
    Get-Content -LiteralPath $result
}
