param(
 [string]$KspRoot,
 [string]$Unity = 'C:\Program Files\Unity\Hub\Editor\6000.7.1f1\Editor\Unity.exe',
 [switch]$Install
)
$ErrorActionPreference='Stop'
$root=$PSScriptRoot
$src=Get-Content -LiteralPath (Join-Path $root 'Source\PartRelief.cs') -Raw
if($src -notmatch 'AssemblyVersion\("(?<version>\d+\.\d+\.\d+)\.\d+"\)'){throw 'Source AssemblyVersion not found'}
$version=$Matches.version
if($src -notmatch 'Shaders/(?<bundle>partrelief[\w.-]+\.unity3d)'){throw 'Versioned runtime bundle name not found'}
$bundleName=$Matches.bundle
$build=Join-Path $root 'Build.ps1'
$editor=Get-Content -LiteralPath (Join-Path $root 'UnityProject\Assets\Editor\BuildRelief.cs') -Raw
$builder=Get-Content -LiteralPath $build -Raw
if(!$editor.Contains('assetBundleName="'+$bundleName+'"') -or !$builder.Contains($bundleName) -or !$builder.Contains("PartRelief-$version-alpha.zip")){
 throw 'Version mismatch: synchronize AssemblyVersion, runtime bundle name, Build.ps1 and BuildRelief.cs.'
}
if(!(Get-Command node -ErrorAction SilentlyContinue)){throw 'Node.js required for reference tests.'}
& node (Join-Path $root 'Tests\solver-test.js')
if($LASTEXITCODE -ne 0){throw 'Reference tests failed.'}
$argsForBuild=@{Unity=$Unity}
if($KspRoot){$argsForBuild.KspRoot=$KspRoot}
if($Install){$argsForBuild.Install=$true}
# Build.ps1 compiles C#, rebuilds bundle, checks freshness and reopens it in Unity.
& $build @argsForBuild
$plugin=Join-Path $root 'GameData\PartRelief\Plugins\PartRelief.dll'
$bundle=Join-Path $root "GameData\PartRelief\Shaders\$bundleName"
if(!(Test-Path -LiteralPath $plugin) -or !(Test-Path -LiteralPath $bundle)){throw 'Build incomplete.'}
$assembly=[Reflection.AssemblyName]::GetAssemblyName($plugin)
if($assembly.Version.ToString(3) -ne $version){throw 'DLL version mismatch.'}
$releaseDir=Join-Path $root 'Releases'
New-Item -ItemType Directory -Force $releaseDir|Out-Null
$zip=Join-Path $releaseDir "PartRelief-$version-Retooled.zip"
# The original build already produced GameData; construct an install-only archive
# directly with the two required files. No stale bundle or settings can leak in.
Add-Type -AssemblyName System.IO.Compression.FileSystem
$tmp=Join-Path $releaseDir ([guid]::NewGuid().ToString()+'.zip')
$z=[IO.Compression.ZipFile]::Open($tmp,[IO.Compression.ZipArchiveMode]::Create)
try {
 [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($z,$plugin,'GameData/PartRelief/Plugins/PartRelief.dll',[IO.Compression.CompressionLevel]::Optimal)|Out-Null
 [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($z,$bundle,"GameData/PartRelief/Shaders/$bundleName",[IO.Compression.CompressionLevel]::Optimal)|Out-Null
} finally {$z.Dispose()}
$z=[IO.Compression.ZipFile]::OpenRead($tmp)
try {
 if($z.Entries.Count -ne 2 -or $z.GetEntry('GameData/PartRelief/Plugins/PartRelief.dll').Length -ne (Get-Item $plugin).Length -or $z.GetEntry("GameData/PartRelief/Shaders/$bundleName").Length -ne (Get-Item $bundle).Length){throw 'Release ZIP integrity check failed.'}
} finally {$z.Dispose()}
if(Test-Path -LiteralPath $zip){# preserve prior archive even if rebuilding same version
 $backup=Join-Path $releaseDir ("PartRelief-$version-Retooled.previous-"+(Get-Date -Format 'yyyyMMdd-HHmmss')+'-'+([guid]::NewGuid().ToString('N').Substring(0,6))+'.zip')
 Move-Item -LiteralPath $zip -Destination $backup
}
Move-Item -LiteralPath $tmp -Destination $zip
Get-FileHash -Algorithm SHA256 -LiteralPath $zip | Format-List
Write-Host "Install-ready archive: $zip"
Write-Host 'Update HISTORY.md with the build result, path and remaining manual game tests.'
