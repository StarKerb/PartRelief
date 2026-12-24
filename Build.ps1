param(
 [string]$KspRoot,
 [string]$Unity = 'C:\Program Files\Unity\Hub\Editor\6000.7.1f1\Editor\Unity.exe',
 [switch]$Install
)
$ErrorActionPreference='Stop'
$root=$PSScriptRoot
if(!$KspRoot){
 $playerLog=Join-Path $env:USERPROFILE 'AppData\LocalLow\Squad\Kerbal Space Program\Player.log'
 if(Test-Path $playerLog){
  $line=Get-Content $playerLog -TotalCount 50 | Where-Object {$_ -match "^Mono path\[0\] = '(.*?)[/\\]KSP_x64_Data[/\\]Managed'"} | Select-Object -First 1
  if($line -and $line -match "^Mono path\[0\] = '(.*?)[/\\]KSP_x64_Data[/\\]Managed'"){$KspRoot=$Matches[1].Replace('/','\')}
 }
 if(!$KspRoot){$KspRoot=Read-Host 'Enter actual KSP installation folder'}
}
$managed=Join-Path $KspRoot 'KSP_x64_Data\Managed'
Write-Host "KSP target: $KspRoot"
if(!(Test-Path "$managed\Assembly-CSharp.dll")){throw "KSP managed assemblies not found: $managed. Use -KspRoot to specify the correct install."}
if(!(Test-Path $Unity)){throw "Unity 6000.7.1f1 required. Install from https://unity.com/releases/editor/whats-new/6000.7.1f1 and run again."}
$sdks=@(dotnet --list-sdks)
if(!$sdks.Count -or $sdks[-1] -notmatch '^([^ ]+) \[(.+)\]$'){throw '.NET SDK not found'}
$csc=Join-Path (Join-Path $Matches[2] $Matches[1]) 'Roslyn\bincore\csc.dll'
$refs=@('mscorlib','System','System.Core','netstandard','Assembly-CSharp','UnityEngine','UnityEngine.CoreModule','UnityEngine.IMGUIModule','UnityEngine.InputLegacyModule','UnityEngine.AssetBundleModule','UnityEngine.UI','UnityEngine.UIModule','UnityEngine.AnimationModule','UnityEngine.ManagedKernelModule')|ForEach-Object{"/r:$managed\$_.dll"}
$plugin=Join-Path $root 'GameData\PartRelief\Plugins\PartRelief.dll'
New-Item -ItemType Directory -Force (Split-Path $plugin)|Out-Null
& dotnet $csc /noconfig /nostdlib+ /target:library /optimize+ /langversion:latest "/out:$plugin" $refs (Join-Path $root 'Source\PartRelief.cs')
if($LASTEXITCODE -ne 0){throw 'Plugin compilation failed.'}
$project=Join-Path $root 'UnityProject'
$log=Join-Path $root 'shader-build.log'
$started=Get-Date
$proc=Start-Process -FilePath $Unity -ArgumentList @('-batchmode','-force-d3d11','-quit','-projectPath',"`"$project`"","-executeMethod","BuildRelief.Run","-logFile","`"$log`"") -WindowStyle Hidden -Wait -PassThru
$bundle=Join-Path $root 'GameData\PartRelief\Shaders\partrelief06.unity3d'
if($proc.ExitCode -ne 0 -or !(Test-Path $bundle) -or (Get-Item $bundle).LastWriteTime -lt $started -or !(Select-String -Path $log -SimpleMatch 'RELIEF_BUILD_OK 6000.7.1f1 Direct3D11' -Quiet)){throw "Shader bundle compilation/validation failed. See $log"}
$zip=Join-Path $root 'PartRelief-0.6.0-alpha.zip'
Compress-Archive -Path (Join-Path $root 'GameData') -DestinationPath $zip -Force
Write-Host "Built $zip"
if($Install){
 if(Get-Process KSP_x64 -ErrorAction SilentlyContinue){throw 'Close KSP before installing.'}
 $dest=Join-Path $KspRoot 'GameData\PartRelief'
 New-Item -ItemType Directory -Force "$dest\Plugins","$dest\Shaders"|Out-Null
 Copy-Item $plugin "$dest\Plugins\PartRelief.dll" -Force
 Copy-Item $bundle "$dest\Shaders\partrelief06.unity3d" -Force
 Write-Host "Installed 0.6.0 into $dest"
 Write-Host "Launch KSP. Alt+P or the blue PartRelief toolbar icon should show Ready."
}





