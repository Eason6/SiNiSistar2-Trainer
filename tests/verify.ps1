param([string]$PreviousExe)
$ErrorActionPreference='Stop'
Set-Location (Split-Path $PSScriptRoot)
. .\build.ps1
& "$PSScriptRoot\CacheChecks.ps1"
$d=(Resolve-Path obj\inputs).Path
$roslyn="$d\roslyn\tasks\net472\csc.exe"
$refs=Get-ChildItem "$d\net6ref\ref\net6.0\*.dll"|ForEach-Object {'/r:'+$_.FullName}
& $roslyn /utf8output /nologo /noconfig /nostdlib /target:exe /out:obj\RulesSimulation.dll /resource:shared\statuses.tsv,statuses.tsv $refs shared\StatusProtocol.cs plugin\StatusMod.cs plugin\PlayerTravel.cs plugin\MagicArrowLead.cs plugin\OverlaySession.cs plugin\OverlayPause.cs plugin\Arena.Combat.cs tests\RulesSimulation.cs
if($LASTEXITCODE){throw 'Could not compile rules simulation'}
& $roslyn /utf8output /nologo /target:exe /out:obj\ClientSmoke.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll tests\ClientSmoke.cs
if($LASTEXITCODE){throw 'Could not compile UI test'}
& $roslyn /utf8output /nologo /target:exe /platform:x64 /out:obj\NativeChecks.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll tests\NativeChecks.cs
if($LASTEXITCODE){throw 'Could not compile isolated native checks'}
& .\obj\NativeChecks.exe (Resolve-Path release\SiNiSistar2_Trainer.exe).Path
if($LASTEXITCODE){throw 'Isolated native controls failed'}
$dot='obj\test-runtime\dotnet.exe'
Expand-VerifiedArchive (Join-Path $d 'runtime.zip') (Join-Path (Resolve-Path obj).Path 'test-runtime')
Copy-Item "$d\loader\MelonLoader\net6\MelonLoader.runtimeconfig.json" obj\RulesSimulation.runtimeconfig.json
$simulation=(Resolve-Path obj\RulesSimulation.dll).Path
& $dot $simulation
if($LASTEXITCODE){throw 'Rules simulation failed'}
$fixture=New-Item -ItemType Directory -Force ('obj\ui-fixture-'+[Guid]::NewGuid().ToString('N'))
[IO.File]::WriteAllText((Join-Path $fixture.FullName 'build_info.txt'),'simulation')
Start-Process $dot -WindowStyle Hidden -ArgumentList ('"'+$simulation+'" --serve "'+$fixture.FullName+'"')
& .\obj\ClientSmoke.exe (Resolve-Path release\SiNiSistar2_Trainer.exe).Path $fixture.FullName
if($LASTEXITCODE){throw 'WinForms/pipe simulation failed'}
& "$PSScriptRoot\InstallerChecks.ps1" -Exe (Resolve-Path release\SiNiSistar2_Trainer.exe).Path -FixtureRoot (Resolve-Path obj).Path -PreviousExe $PreviousExe
& $roslyn /utf8output /nologo /target:exe /out:obj\OverlayFocus.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll tests\OverlayFocus.cs
if($LASTEXITCODE){throw 'Could not compile overlay focus test'}
& .\obj\OverlayFocus.exe (Resolve-Path release\SiNiSistar2_Trainer.exe).Path
if($LASTEXITCODE){throw 'Overlay focus test failed'}
