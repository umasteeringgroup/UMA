param(
    [string]$Destination = "Build/Plugins",
    [switch]$SkipCore,
    [string[]]$PluginIds = @(),
    [string]$StageDirectory = 'Build/CorePackage'
)
$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "Build-UMAContentPackages.ps1") -FunctionsOnly
$output = Resolve-ProjectPath $Destination
Assert-SafeArtifactDirectory $output
New-Item -ItemType Directory -Path $output -Force | Out-Null
$releaseVersion = Sync-UMAPackageVersion (Resolve-ProjectPath 'Assets/UMA')
$version = $releaseVersion.Version
$script:umaReleaseVersion = $releaseVersion.UmaVersion
$manifestGuids['uma2'] = '0c3a1b3456784d9eaf102b3c4d5e6f70'
$manifestGuids['uma2-compatibility-examples'] = '9bcb7bda21f14ff798e3d7752ac4c97b'
$manifestGuids['uma2-compatibility-tests'] = 'f1e21dca49ad4d34ac6d8758010efa4c'
$manifestGuids['overlay-painter'] = 'baf87f8fd4ef4ae49c08b67233d50f71'
$manifestGuids['overlay-painter-examples'] = 'f3d05e75b8aa4d3bb6d02fbb6e6f34b8'
$manifestGuids['overlay-painter-tests'] = '5f78f34f3fa748d0b47ad8ba7609428f'
$manifestGuids['hair-cards'] = '6adee602b17a4f099ff31323a6c8dc4c'
$manifestGuids['hair-cards-examples'] = 'a35472ded5b94e1eb0cc5bce746180f1'
$manifestGuids['hair-cards-tests'] = '64c3ec7799ed40c4bd7a116079de4025'
$manifestGuids['dismemberment'] = '1a936e502e1b4d81b2f97b4e8ce0b563'
$manifestGuids['dismemberment-examples'] = 'd14a3c192acf4fce9caa7ef74dc87eb0'
$manifestGuids['dismemberment-tests'] = '9ea72f06bca04ee7a4d2100630cffe54'
$manifestGuids['clothes-designer'] = '6d9ff568f87a4a3ba33b272b6b77ac2c'
$manifestGuids['clothes-designer-examples'] = '8767f0b1347a4787b6979b504f2c89fa'
$manifestGuids['clothes-designer-tests'] = '4009aff20b1d4f0aa751042b69c2916e'
$definitions = @(
    @{ Id='uma2'; Name='UMA2Compatibility'; Root='Assets/UMA/UMA2'; Dependencies=@('core','srp','uma3'); Required=@('UMA2.Content.asmdef','UMAPluginDocumentation.json','UMA2Docs/UMA2Compatibility.md') },
    @{ Id='uma2-compatibility-examples'; Name='UMA2CompatibilityExamples'; Root='Assets/UMA/UMA2/Samples'; Dependencies=@('core','uma2','uma3','srp'); Required=@('Recipes/UMA2 Male Example.asset','Recipes/UMA2 Female Example.asset','UMA2.Content.asmref','Wearables/Example/AdditionalSlots/Locomotion/LocomotionSlotScript.cs','README.md') },
    @{ Id='uma2-compatibility-tests'; Name='UMA2CompatibilityTests'; Root='Assets/UMA/UMA2/Tests'; Dependencies=@('core','uma2','test-framework'); Required=@('Editor/UMA2Compatibility.Editor.Tests.asmdef','Editor/UMA2CompatibilityTests.cs') },
    @{ Id='hair-cards'; Name='HairCards'; Root='Assets/UMA/HairCards'; Dependencies=@('core'); Required=@('Core/UMA.HairCards.Core.asmdef','Runtime/UMA.HairCards.Runtime.asmdef','Editor/UMA.HairCards.Editor.asmdef','Editor/HairCardsPluginActions.cs','UMAPluginDocumentation.json') },
    @{ Id='hair-cards-examples'; Name='HairCardsExamples'; Root='Assets/UMA/HairCards/Samples'; Dependencies=@('core','hair-cards','uma3','srp'); Required=@('ShortHairPart/ShortHairPart_HairGroom.asset') },
    @{ Id='hair-cards-tests'; Name='HairCardsTests'; Root='Assets/UMA/HairCards/Tests'; Dependencies=@('core','hair-cards','test-framework'); Required=@('UMA.HairCards.Editor.Tests.asmdef') },
    @{ Id='dismemberment'; Name='Dismemberment'; Root='Assets/UMA/UMADismemberment'; Dependencies=@('core'); Required=@('Runtime/UMA.Dismemberment.Runtime.asmdef','Editor/UMA.Dismemberment.Editor.asmdef','Editor/DismembermentPluginActions.cs','UMAPluginDocumentation.json') },
    @{ Id='dismemberment-examples'; Name='DismembermentExamples'; Root='Assets/UMA/UMADismemberment/Samples'; Dependencies=@('core','dismemberment','uma3','srp'); Required=@('Scripts/UMA.Dismemberment.Samples.asmdef','Materials/SliceFill.mat') },
    @{ Id='dismemberment-tests'; Name='DismembermentTests'; Root='Assets/UMA/UMADismemberment/Tests'; Dependencies=@('core','dismemberment','test-framework'); Required=@('Editor/UMA.Dismemberment.Editor.Tests.asmdef') },
    @{ Id='overlay-painter'; Name='OverlayPainter'; Root='Assets/UMA/OverlayPainter'; Dependencies=@('core'); Required=@('Runtime/UMA.TexturePaint.Runtime.asmdef','Editor/UMA.TexturePaint.Editor.asmdef','Editor/TexturePaintPluginActions.cs','Shaders/StrokeRasterize.compute') },
    @{ Id='overlay-painter-examples'; Name='OverlayPainterExamples'; Root='Assets/UMA/OverlayPainter/Samples'; Dependencies=@('core','overlay-painter','uma3','srp'); Required=@('Documents/Overlay Painter Document.asset') },
    @{ Id='overlay-painter-tests'; Name='OverlayPainterTests'; Root='Assets/UMA/OverlayPainter/Tests'; Dependencies=@('core','overlay-painter','test-framework'); Required=@('UMA.TexturePaint.Editor.Tests.asmdef') },
    @{ Id='clothes-designer'; Name='ClothesDesigner'; Root='Assets/UMA/ClothesDesigner'; Dependencies=@('core'); Required=@('Editor/UMA.ClothesDesigner.Editor.asmdef','Editor/ClothesDesignerPluginActions.cs','Editor/ClothesDesignerWorkflow.cs','Shaders/ClothesDesignerClothSolver.compute','UMAPluginDocumentation.json') },
    @{ Id='clothes-designer-examples'; Name='ClothesDesignerExamples'; Root='Assets/UMA/ClothesDesigner/Samples'; Dependencies=@('core','clothes-designer','uma3','srp'); Required=@('README.md','Patterns/Sleeveless Vest.asset','Patterns/T-Shirt.asset','Patterns/Jeans.asset') },
    @{ Id='clothes-designer-tests'; Name='ClothesDesignerTests'; Root='Assets/UMA/ClothesDesigner/Tests'; Dependencies=@('core','clothes-designer','test-framework'); Required=@('UMA.ClothesDesigner.Editor.Tests.asmdef') }
)
# Determine ownership against the entire catalog, including unselected companions.
foreach ($definition in $definitions) {
    $prefix = $definition.Root + '/'
    $definition.Exclude = @($definitions | Where-Object {
        $_.Root.StartsWith($prefix, [StringComparison]::Ordinal)
    } | ForEach-Object { $_.Root.Substring($prefix.Length) })
    if ($definition.Id -eq 'hair-cards') { $definition.Exclude += 'Editor/Tests' }
}
if ($PluginIds.Count -gt 0) {
    $unknown = @($PluginIds | Where-Object { $_ -notin $definitions.Id })
    if ($unknown.Count -gt 0) { throw "Unknown plugin IDs: $($unknown -join ', ')" }
    $definitions = @($definitions | Where-Object { $_.Id -in $PluginIds })
}
$work = Join-Path $output ('.build-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $work | Out-Null
$ownedGuids = @{}
$reports = @()
try {
    foreach ($definition in $definitions) {
        $source = Resolve-ProjectPath $definition.Root
        $missing = @($definition.Required | Where-Object { -not (Test-Path -LiteralPath (Join-Path $source $_) -PathType Leaf) })
        if ($missing.Count -eq $definition.Required.Count -and $PluginIds.Count -eq 0) { continue }
        if ($missing.Count) { throw "Missing required files under $source : $($missing -join ', ')" }
        $records = Get-SourceRecords $source $definition.Root $definition.Exclude
        foreach ($record in $records) {
            if ($ownedGuids.ContainsKey($record.Guid)) { throw "Shared plugin GUID: $($record.Guid)" }
            $ownedGuids[$record.Guid] = $record.Path
        }
        $required = @($definition.Required | ForEach-Object { $definition.Root + '/' + $_ })
        $archive = Join-Path $output ($definition.Name + '-' + $version + '.unitypackage')
        [void](Write-UnityPackage $definition.Id $version $definition.Root $definition.Dependencies $required $records $archive $work 1)
        [void](Assert-UnityPackage $archive $definition.Id $definition.Root $version $definition.Dependencies $required (Join-Path $work ('validate-' + $definition.Id)))
        $reports += [ordered]@{ package=$archive; entries=$records.Count+1; sha256=(Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash }
    }
    $coreSource = Resolve-ProjectPath 'Assets/UMA'
    foreach ($file in (Get-CoreSourceFiles $coreSource | Where-Object { $_.Extension -eq '.meta' })) {
        $guid = Get-MetaGuid $file.FullName
        if ($ownedGuids.ContainsKey($guid)) { throw "Core and plugin both own $guid : $($file.FullName)" }
    }
    if (-not $SkipCore) { [void](Stage-Core $coreSource $StageDirectory) }
    $reportName = if ($PluginIds.Count -gt 0) { 'packages-selected.json' } else { 'packages.json' }
    $reports | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $output $reportName) -Encoding UTF8
    $reports | ConvertTo-Json -Depth 5
}
finally {
    $resolvedWork = [IO.Path]::GetFullPath($work)
    if (-not $resolvedWork.StartsWith($output.TrimEnd('\','/') + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Unsafe build cleanup: $resolvedWork"
    }
    if (Test-Path -LiteralPath $resolvedWork) { Remove-Item -LiteralPath $resolvedWork -Recurse -Force }
}
