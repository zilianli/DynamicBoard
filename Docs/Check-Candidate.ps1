# Local checks only. Never invokes ModPublisher or writes to the game profile.
param(
    [int]$Revision = 242,
    [string]$Package = "$PSScriptRoot/DynamicBoard-QA$Revision.zip",
    [string]$Manifest = "$PSScriptRoot/QA$Revision/files.sha256",
    [string]$Configuration = "$PSScriptRoot/../DynamicBoard/Properties/PublishConfiguration.xml",
    [string]$AssetRoot = "$PSScriptRoot/../DynamicBoard",
    [string]$Launcher = "$env:CSII_INSTALLATIONPATH/Launcher/launcher-settings.json",
    [string]$SceneLog = "$env:CSII_USERDATAPATH/Logs/SceneFlow.log",
    [switch]$WindowsRelease
)
$ErrorActionPreference = 'Stop'
$ui = Join-Path $PSScriptRoot '../DynamicBoard/UI'
[xml]$xml = Get-Content -LiteralPath $Configuration -Raw
$version = (Get-Content -LiteralPath $Launcher -Raw | ConvertFrom-Json).version
$run = Select-String -LiteralPath $SceneLog -Pattern '^Game version: (\S+)' | Select-Object -Last 1
$target = $xml.Publish.GameVersion.Value
# PDX accepts a major.minor.* series. Still require the exact installed build
# in both the latest game log and the compatibility note for that series.
$matchesSeries = $false
if ($xml.Publish.ModId.Value -and $version -cmatch '^(\d+\.\d+)\.') {
    $matchesSeries = $target -ceq "$($Matches[1]).*" -and $xml.Publish.LongDescription.Contains("Cities: Skylines II $version.")
}
if (!$run -or !$version -or $version -cne $run.Matches[0].Groups[1].Value -or ($version -cne $target -and !$matchesSeries)) {
    throw "Game version mismatch (launcher $version, config $($xml.Publish.GameVersion.Value)). Check the last run before changing the target."
}
$moduleId = (Get-Content "$ui/mod.json" -Raw | ConvertFrom-Json).id
if ($moduleId -cne 'DynamicBoard' -or $xml.Publish.DisplayName.Value -cne 'Dynamic Boards | 造标牌') {
    throw 'Unexpected module ID or public display name'
}
$shots = @($xml.Publish.Screenshot | ForEach-Object { $_.Value })
if (($shots -join ',') -cne 'Properties/presets-zh.png,Properties/templates-zh.png,Properties/wall-en.png,Properties/street-en.png,Properties/styles-1.1.jpg') {
    throw 'Unexpected screenshot list'
}
foreach ($shot in $shots) {
    if (!(Test-Path -LiteralPath (Join-Path $AssetRoot $shot) -PathType Leaf)) { throw "Missing $shot" }
}
Push-Location $ui
try {
    node tools/bundle-check.cjs
    if ($LASTEXITCODE) { throw 'Stale UI' }
} finally { Pop-Location }

$expected = @('DynamicBoard.dll','DynamicBoard.pdb','StbTrueTypeSharp.dll',
    'DynamicBoard_linux_x86_64.so','DynamicBoard_mac_x86_64.bundle',
    'DynamicBoard_win_x86_64.dll','DynamicBoard_win_x86_64.pdb',
    'DynamicBoard.css','DynamicBoard.mjs','DynamicBoard.mjs.LICENSE.txt')
$hashes = @{}
if ($WindowsRelease) {
    $expected = @($expected | Where-Object { $_ -notmatch '\.(pdb|so|bundle)$' })
    $icons = @(Get-ChildItem "$ui/build/images" -File -Filter '*.svg')
    if (!$icons.Count) { throw 'No icons in UI build' }
    $expected += @($icons | ForEach-Object { "images/$($_.Name)" })
    $modVersion = (Get-Content "$ui/mod.json" -Raw | ConvertFrom-Json).version
    if ($xml.Publish.ModVersion.Value -cne $modVersion) { throw 'Mod version mismatch' }
    if (!(Select-String -LiteralPath "$ui/build/DynamicBoard.mjs.LICENSE.txt" -SimpleMatch 'Permission is hereby granted' -Quiet)) {
        throw 'Missing React license'
    }
}
foreach ($line in Get-Content -LiteralPath $Manifest) {
    if ($line -notmatch '^([a-f0-9]{64})  (.+)$') { throw 'Malformed hash row' }
    $name = $Matches[2]
    if ($expected -cnotcontains $name -or $hashes.ContainsKey($name)) { throw "Unexpected manifest entry $name" }
    $hashes[$name] = $Matches[1]
}
if ($hashes.Count -ne $expected.Count) { throw 'Incomplete manifest' }
$zip = [IO.Compression.ZipFile]::OpenRead((Get-Item -LiteralPath $Package).FullName)
try {
    if ($zip.Entries.Count -ne $expected.Count) { throw 'Wrong file count' }
    foreach ($entry in $zip.Entries) {
        $name = $entry.FullName.Replace('\','/')
        if ($expected -cnotcontains $name -or !$hashes.ContainsKey($name)) { throw "Unexpected package entry $name" }
        $stream = $entry.Open()
        try { $actual = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash }
        finally { $stream.Dispose() }
        if ($actual -ne $hashes[$name]) { throw "Hash mismatch $name" }
        if ($name -match '\.(css|mjs|txt|svg)$' -and (Get-FileHash -LiteralPath "$ui/build/$name").Hash -ne $actual) { throw "UI mismatch $name" }
        $hashes.Remove($name)
    }
} finally { $zip.Dispose() }
# Keep older PNG releases verifiable. Paradox Mods uses a smaller JPEG.
$thumbnail = $xml.Publish.Thumbnail.Value
if ($thumbnail -cnotin 'Properties/Thumbnail.png','Properties/Thumbnail.jpg') { throw 'Unexpected thumbnail path' }
if ($xml.Publish.ModId.Value) {
    foreach ($asset in @($thumbnail) + $shots) {
        if ((Get-Item -LiteralPath (Join-Path $AssetRoot $asset)).Length -gt 2MB) { throw "Paradox Mods image exceeds 2 MiB: $asset" }
    }
}
$path = Join-Path $AssetRoot $thumbnail
if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw 'Missing thumbnail' }
Add-Type -AssemblyName System.Drawing
try { $picture = [Drawing.Bitmap]::new($path) }
catch { throw 'Unreadable thumbnail' }
try {
    $format = if ($thumbnail.EndsWith('.jpg')) { [Drawing.Imaging.ImageFormat]::Jpeg } else { [Drawing.Imaging.ImageFormat]::Png }
    if ($picture.RawFormat.Guid -ne $format.Guid) { throw 'Thumbnail format mismatch' }
    if ($picture.Width -ne 1024 -or $picture.Height -ne 1024) { throw 'Unexpected thumbnail dimensions' }
    $null = $picture.GetPixel(1023,1023)
} finally { $picture.Dispose() }
"Verified $thumbnail 1024x1024 $format. SHA256 $((Get-FileHash -LiteralPath $path).Hash)"
"Verified $version, current UI and $($expected.Count) package files. SHA256 $((Get-FileHash -LiteralPath $Package).Hash)"
