$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $root

$srcs = @(
    "$root\src\Trainer\Program.cs",
    "$root\src\Trainer\TrainerSettings.cs",
    "$root\src\Trainer\SaveSnapshotManager.cs",
    "$root\src\Trainer\SaveHeaderInspector.cs",
    "$root\src\Trainer\DiagnosticsForm.cs",
    "$root\src\Trainer\SettingsForm.cs",
    "$root\src\Trainer\SpeedConfigForm.cs",
    "$root\src\Trainer\AppUpdater.cs",
    "$root\src\Trainer\Ui\UiTheme.cs",
    "$root\src\Trainer\Ui\TrainerL10n.cs",
    "$root\src\Trainer\Ui\UiMessage.cs",
    "$root\src\Trainer\Ui\ConfirmDialog.cs",
    "$root\src\Trainer\OverlayWindowHelper.cs",
    "$root\src\Trainer\Features\FeatureRegistry.cs",
    "$root\src\Trainer\Features\FeatureSettings.cs",
    "$root\src\Trainer\Features\FavoriteResources.cs",
    "$root\src\Trainer\Features\FeaturePage.cs",
    "$root\src\Trainer\Features\FeatureRuntime.cs",
    "$root\src\Trainer\Features\ResearchPlanStore.cs",
    "$root\src\Trainer\Features\ResearchQueueService.cs",
    "$root\src\Trainer\Features\ResearchQueueForm.cs",
    "$root\src\Trainer\Features\GeyserTooltipService.cs",
    "$root\src\Trainer\Features\GeyserTooltipForm.cs",
    "$root\src\Trainer\Features\DupeProfileStore.cs",
    "$root\src\Trainer\Features\ImmigrantsService.cs",
    "$root\src\Trainer\Features\ImmigrantsRerollForm.cs",
    "$root\src\Trainer\Features\DupeProfilesForm.cs",
    "$root\src\Trainer\Features\LogisticsStore.cs",
    "$root\src\Trainer\Features\LogisticsService.cs",
    "$root\src\Trainer\Features\NoManualDeliveryForm.cs",
    "$root\src\Trainer\Features\EfficientSupplyForm.cs",
    "$root\src\Trainer\Features\OverlayData.cs",
    "$root\src\Trainer\Features\OverlayScales.cs",
    "$root\src\Trainer\Features\OverlayLegend.cs",
    "$root\src\Trainer\Features\OverlayCanvas.cs",
    "$root\src\Trainer\Features\BetterInfoCardsForm.cs",
    "$root\src\Trainer\Features\GasOverlayForm.cs",
    "$root\src\Trainer\Features\MapOverlayForm.cs",
    "$root\src\Trainer\Features\AutomationOverlayForm.cs",
    "$root\src\Trainer\Features\ModManagerService.cs",
    "$root\src\Trainer\Features\ModManagerForm.cs",
    "$root\src\Trainer\Features\DlcManagerService.cs",
    "$root\src\Trainer\Features\DlcManagerForm.cs",
    "$root\src\Trainer\Features\RocketAssistForm.cs",
    "$root\src\Trainer\MainForm.cs",
    "$root\src\Trainer\Mem.cs",
    "$root\src\Trainer\Bridge.cs",
    "$root\src\Trainer\DupeSkillForm.cs",
    "$root\src\Trainer\DupeEditorForm.cs",
    "$root\src\Trainer\ElementPickerForm.cs",
    "$root\src\Trainer\WorldGenEngine.cs",
    "$root\src\Trainer\SeedFavorites.cs",
    "$root\src\Trainer\SeedFilterPreset.cs",
    "$root\src\Trainer\SeedReportPngRenderer.cs",
    "$root\src\Trainer\SeedHistoryForm.cs",
    "$root\src\Trainer\MapPreviewData.cs",
    "$root\src\Trainer\StarmapData.cs",
    "$root\src\Trainer\StarmapForm.cs",
    "$root\src\Trainer\ResourceLedger.cs",
    "$root\src\Trainer\ResourceLedgerForm.cs",
    "$root\src\Trainer\OverlayForm.cs",
    "$root\src\Trainer\WorldGenWorkerPool.cs",
    "$root\src\Trainer\ClusterOverviewForm.cs",
    "$root\src\Trainer\MapPreviewForm.cs",
    "$root\src\Trainer\GeyserEditorForm.cs",
    "$root\src\Trainer\CreatureSpawnForm.cs",
    "$root\src\Trainer\CommunitySeedDb.cs",
    "$root\src\Trainer\CommunitySeedForm.cs",
    "$root\src\Trainer\SeedFinderForm.cs"
)
$helperSrc = "$root\src\PreviewHelper\ONIPreviewHelper.cs"
$helperCoreClrSrc = "$root\src\PreviewHelper\CoreClrBridgeHost.cs"
$modSrcs = @(
    "$root\src\Mod\ModL10n.cs",
    "$root\src\Mod\ModEntry.cs",
    "$root\src\Mod\ModStorage.cs",
    "$root\src\Mod\ModUiTheme.cs",
    "$root\src\Mod\ModDataDecoders.cs",
    "$root\src\Mod\ModGuideWindow.cs",
    "$root\src\Mod\ModHost.cs",
    "$root\src\Mod\ModTabCommonAndDupes.cs",
    "$root\src\Mod\ModTabWorldAndGeysers.cs",
    "$root\src\Mod\ModTabWorkshop.cs",
    "$root\src\Mod\ModFloatingWorkshopForms.cs",
    "$root\src\Mod\ModFloatingOverlays.cs",
    "$root\src\Mod\ModManagerWindow.cs",
    "$root\src\Mod\ModDlcManagerWindow.cs",
    "$root\src\Mod\ModRocketWindow.cs",
    "$root\src\Mod\ModSeedCommunityAndReport.cs",
    "$root\src\Trainer\WorldGenEngine.cs",
    "$root\src\Mod\ModSeedWindow.cs",
    "$root\src\Mod\ModTabToolsAndSeeds.cs"
)
foreach ($f in ($srcs + @($helperSrc, $helperCoreClrSrc) + $modSrcs)) {
    $b = [IO.File]::ReadAllBytes($f)
    if (-not ($b.Length -ge 3 -and $b[0] -eq 0xEF -and $b[1] -eq 0xBB -and $b[2] -eq 0xBF)) {
        [IO.File]::WriteAllBytes($f, ([byte[]](0xEF,0xBB,0xBF)) + $b)
        Write-Host "added BOM: $f"
    }
}

$gpp = (Get-Command g++.exe -ErrorAction SilentlyContinue).Source
if (-not $gpp) {
    $cand = Get-ChildItem "$env:LOCALAPPDATA\Microsoft\WinGet\Packages" -Filter g++.exe -Recurse -ErrorAction SilentlyContinue |
            Select-Object -First 1 -ExpandProperty FullName
    if ($cand) { $gpp = $cand }
}
if (-not $gpp) { throw "g++ not found. Install mingw-w64 (e.g. WinLibs)." }
Write-Host "g++ = $gpp"

& $gpp -shared -Os -static -static-libgcc -static-libstdc++ `
    "$root\src\Bridge\bridge.cpp" -o "$root\ONIBridge.dll"
if ($LASTEXITCODE -ne 0) { throw "bridge build failed" }
Write-Host "built ONIBridge.dll (zero external runtime dependencies)"

& $gpp -O2 -municode -static -static-libgcc -static-libstdc++ `
    "$root\src\Worker\worldgen_worker.cpp" -o "$root\ONIWorldGenWorker.exe"
if ($LASTEXITCODE -ne 0) { throw "worldgen worker build failed" }
Write-Host "built ONIWorldGenWorker.exe (headless Mono worker host)"

$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) { $csc = "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319\csc.exe" }
if (-not (Test-Path $csc)) { throw "csc.exe not found" }

$asmStamp = [DateTime]::UtcNow.ToString("yyMMddHHmmss")
$tmpHelperDll = "$root\ONIPreviewHelper_$asmStamp.dll"
& $csc /nologo /target:library /platform:x64 /optimize+ /warn:4 `
    /out:"$tmpHelperDll" `
    /r:System.dll /r:System.Core.dll `
    "$helperSrc" "$helperCoreClrSrc"
if ($LASTEXITCODE -ne 0) { throw "preview helper build failed" }
Copy-Item -Force "$tmpHelperDll" "$root\ONIPreviewHelper.dll"
Remove-Item -Force "$tmpHelperDll" -ErrorAction SilentlyContinue
Write-Host "built ONIPreviewHelper.dll (managed in-process preview generator, asm=ONIPreviewHelper_$asmStamp)"

New-Item -ItemType Directory -Force -Path "$root\dist" | Out-Null
$distExe = "$root\dist\ONI-Trainer.exe"
$resBridge = "/resource:$root\ONIBridge.dll,ONIBridge.dll"
$resHelper = "/resource:$root\ONIPreviewHelper.dll,ONIPreviewHelper.dll"
$resWorker = "/resource:$root\ONIWorldGenWorker.exe,ONIWorldGenWorker.exe"
$resTechIcons = "/resource:$root\src\Trainer\Assets\tech_icons_pack.bin,tech_icons_pack.bin"
$resTechExp1 = "/resource:$root\src\Trainer\Assets\techgraph_exp1.tsv,techgraph_exp1.tsv"
$resTechBase = "/resource:$root\src\Trainer\Assets\techgraph_base.tsv,techgraph_base.tsv"
$resTechStrings = "/resource:$root\src\Trainer\Assets\tech_strings_bilingual.tsv,tech_strings_bilingual.tsv"

$prevEap = $ErrorActionPreference
$ErrorActionPreference = 'Continue'
& $csc /nologo /target:winexe /platform:x64 /optimize+ /unsafe /warn:4 `
    /win32manifest:"$root\src\Trainer\app.manifest" `
    /win32icon:"$root\src\Trainer\app.ico" `
    $resBridge `
    $resHelper `
    $resWorker `
    $resTechIcons `
    $resTechExp1 `
    $resTechBase `
    $resTechStrings `
    /out:"$distExe" `
    /r:System.dll /r:System.Core.dll /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll `
    $srcs 2>&1 | ForEach-Object { "$_" }
$uiExit = $LASTEXITCODE
$ErrorActionPreference = $prevEap
if ($uiExit -ne 0) { throw "UI build failed" }
Write-Host "built standalone single-file $distExe (embeds ONIBridge.dll + ONIPreviewHelper.dll + ONIWorldGenWorker.exe)"

try {
    Copy-Item -Force "$distExe" "$root\ONI-Trainer.exe"
    Write-Host "updated $root\ONI-Trainer.exe"
} catch {
    Write-Warning "Root ONI-Trainer.exe is currently in use; standalone build is ready at $distExe"
}

# ---- Build Steam Workshop Mod (shares PreviewHelper + CoreClrBridgeHost) ----
function Find-OniManagedDir {
    $cands = @()
    $moonoLaunch = Join-Path $env:LOCALAPPDATA "oni-moono\launch.json"
    if (Test-Path $moonoLaunch) {
        try {
            $jl = Get-Content $moonoLaunch -Raw -Encoding UTF8 | ConvertFrom-Json
            if ($jl -and $jl.Game) { $cands += (Join-Path $jl.Game "OxygenNotIncluded_Data\Managed") }
        } catch {}
    }
    try {
        $sp = (Get-ItemProperty "HKCU:\Software\Valve\Steam" -ErrorAction SilentlyContinue).SteamPath
        if (-not $sp) { $sp = (Get-ItemProperty "HKLM:\SOFTWARE\WOW6432Node\Valve\Steam" -ErrorAction SilentlyContinue).InstallPath }
        if ($sp) {
            $cands += (Join-Path $sp "steamapps\common\OxygenNotIncluded\OxygenNotIncluded_Data\Managed")
            $vdf = Join-Path $sp "steamapps\libraryfolders.vdf"
            if (Test-Path $vdf) {
                Get-Content $vdf | ForEach-Object {
                    if ($_ -match '"path"\s+"([^"]+)"') {
                        $lib = $Matches[1] -replace '\\\\', '\'
                        $cands += (Join-Path $lib "steamapps\common\OxygenNotIncluded\OxygenNotIncluded_Data\Managed")
                    }
                }
            }
        }
    } catch {}
    foreach ($drv in @("C","D","E","F")) {
        $cands += "${drv}:\SteamLibrary\steamapps\common\OxygenNotIncluded\OxygenNotIncluded_Data\Managed"
        $cands += "${drv}:\Program Files (x86)\Steam\steamapps\common\OxygenNotIncluded\OxygenNotIncluded_Data\Managed"
    }
    foreach ($c in $cands) {
        if ($c -and (Test-Path (Join-Path $c "Assembly-CSharp.dll")) -and (Test-Path (Join-Path $c "0Harmony.dll"))) {
            return $c
        }
    }
    return $null
}

$oniManaged = Find-OniManagedDir
$modOutDir = "$root\dist\mod\ONITrainer"
if (-not $oniManaged) {
    Write-Warning "ONI Managed folder not found; skipping Steam Workshop Mod build (EXE still built)."
} else {
    Write-Host "oniManaged = $oniManaged"
    if (Test-Path $modOutDir) { Remove-Item -Recurse -Force $modOutDir }
    New-Item -ItemType Directory -Force -Path $modOutDir | Out-Null
    $modDll = Join-Path $modOutDir "ONITrainerMod.dll"

    $modRefs = @(
        "/r:System.dll",
        "/r:System.Core.dll",
        "/r:`"$oniManaged\netstandard.dll`"",
        "/r:`"$oniManaged\0Harmony.dll`"",
        "/r:`"$oniManaged\Assembly-CSharp.dll`"",
        "/r:`"$oniManaged\Assembly-CSharp-firstpass.dll`"",
        "/r:`"$oniManaged\UnityEngine.CoreModule.dll`"",
        "/r:`"$oniManaged\UnityEngine.IMGUIModule.dll`"",
        "/r:`"$oniManaged\UnityEngine.InputLegacyModule.dll`"",
        "/r:`"$oniManaged\UnityEngine.TextRenderingModule.dll`"",
        "/r:`"$oniManaged\UnityEngine.ImageConversionModule.dll`"",
        "/r:`"$oniManaged\UnityEngine.UI.dll`"",
        "/r:`"$oniManaged\UnityEngine.UIModule.dll`""
    )

    $prevEapMod = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    & $csc /nologo /target:library /platform:anycpu /optimize+ /warn:4 /define:ONI_TRAINER_MOD `
        /out:"$modDll" `
        $modRefs `
        "$helperSrc" "$helperCoreClrSrc" $modSrcs 2>&1 | ForEach-Object { "$_" }
    $modExit = $LASTEXITCODE
    $ErrorActionPreference = $prevEapMod
    if ($modExit -ne 0) { throw "Steam Workshop Mod build failed" }

    Copy-Item -Force "$root\src\Mod\mod.yaml" (Join-Path $modOutDir "mod.yaml")
    Copy-Item -Force "$root\src\Mod\mod_info.yaml" (Join-Path $modOutDir "mod_info.yaml")
    Copy-Item -Force "$root\src\Mod\preview.png" (Join-Path $modOutDir "preview.png")
    Write-Host "built Steam Workshop Mod: $modOutDir (ONITrainerMod.dll + mod.yaml + mod_info.yaml + preview.png)"
}

Write-Host ""
Write-Host "DONE. Single portable EXE: dist\ONI-Trainer.exe | Workshop Mod: dist\mod\ONITrainer\"
