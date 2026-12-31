# Offline packaging only. Pass a freshly built, isolated Release deployment.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Stage,
    [string]$Destination = "$PSScriptRoot/../artifacts"
)
$ErrorActionPreference = 'Stop'
$src = (Resolve-Path -LiteralPath $Stage).Path
$project = Join-Path $PSScriptRoot '../DynamicBoard'
$v = (Get-Content "$project/UI/mod.json" -Raw | ConvertFrom-Json).version
if ($v -notmatch '^\d+\.\d+\.\d+$') { throw "Unexpected version $v" }
$out = Join-Path $Destination "DynamicBoard-$v"
$zip = "$out.zip"
if ((Test-Path -LiteralPath $out) -or (Test-Path -LiteralPath $zip)) {
    throw 'Release already exists. Use a new destination.'
}
$assembly = [Reflection.AssemblyName]::GetAssemblyName("$src/DynamicBoard.dll")
if ($assembly.Name -cne 'DynamicBoard' -or $assembly.Version.ToString(3) -cne $v) { throw 'Unexpected assembly' }
$files = 'DynamicBoard.dll','DynamicBoard_win_x86_64.dll','StbTrueTypeSharp.dll',
         'DynamicBoard.css','DynamicBoard.mjs','DynamicBoard.mjs.LICENSE.txt'
$icons = @(Get-ChildItem "$project/UI/build/images" -File -Filter '*.svg' | Sort-Object Name)
if (!$icons.Count) { throw 'Missing UI icons' }
$files += @($icons | ForEach-Object { "images/$($_.Name)" })
foreach ($f in $files) {
    $bytes = [IO.File]::ReadAllBytes((Join-Path $src $f))
    $ascii = [Text.Encoding]::ASCII.GetString($bytes)
    $wide = [Text.Encoding]::Unicode.GetString($bytes)
    $wideOdd = [Text.Encoding]::Unicode.GetString($bytes,1,$bytes.Length-1)
    foreach ($text in $ascii,$wide,$wideOdd) {
        if ($text -match '(?i)\bQA(147|241|245)\b|Live241|PhaseProbe|DBQA44|[a-z]:[\\/]+Users[\\/]+' -or
            $text.Contains((Resolve-Path $project).Path)) { throw "Local or diagnostic content in $f" }
    }
}
New-Item -ItemType Directory -Path "$out/Content/images","$out/Properties" -Force | Out-Null
foreach ($f in $files) { Copy-Item -LiteralPath "$src/$f" -Destination "$out/Content/$f" }
[xml]$meta = Get-Content "$project/Properties/PublishConfiguration.xml" -Raw
$media = @('Properties/PublishConfiguration.xml',$meta.Publish.Thumbnail.Value) + @($meta.Publish.Screenshot | ForEach-Object { $_.Value })
foreach ($f in $media) {
    if ($f -cnotmatch '^Properties/[a-zA-Z0-9_.-]+\.(png|jpg|xml)$') { throw "Bad release filename: $f" }
    Copy-Item -LiteralPath "$project/$f" -Destination "$out/$f"
}
$files | ForEach-Object { "$((Get-FileHash -LiteralPath "$out/Content/$_").Hash)  $_" } |
    Set-Content -LiteralPath "$out/files.sha256" -Encoding utf8NoBOM
[IO.Compression.ZipFile]::CreateFromDirectory((Resolve-Path "$out/Content").Path, [IO.Path]::GetFullPath($zip), [IO.Compression.CompressionLevel]::Optimal, $false)
& "$PSScriptRoot/Check-Candidate.ps1" -WindowsRelease -Package $zip -Manifest "$out/files.sha256" -AssetRoot $out -Configuration "$out/Properties/PublishConfiguration.xml"
"$((Get-FileHash -LiteralPath $zip).Hash)  $(Split-Path $zip -Leaf)" | Set-Content -LiteralPath "$zip.sha256" -Encoding utf8NoBOM
