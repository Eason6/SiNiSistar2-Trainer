param([switch]$BundleUnity)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
Add-Type -AssemblyName System.IO.Compression.FileSystem
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$inputs = Join-Path $PSScriptRoot 'obj\inputs'
New-Item -ItemType Directory -Force $inputs,'release',"$inputs\interop" | Out-Null

function File-Digest($path) {
    $stream=[IO.File]::OpenRead((Resolve-Path -LiteralPath $path).Path)
    $sha=[Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','') }
    finally { $sha.Dispose(); $stream.Dispose() }
}

# Local reference audio is optional. A source-only build uses Windows sound events.
$feedbackResources = @()
$feedbackHashes = [ordered]@{
    'feedback-on.wav'  = '7A6A21F87454C38FB8A7FFD227680A74D9E0D7667FB08807200503E4F4866DE9'
    'feedback-off.wav' = '99886FCB79DF75F95C19C3A9504BF8BDEA593D3447C8C1B4EAF4F044E1138A05'
}
if ($feedbackHashes.Keys | Where-Object { Test-Path -LiteralPath (Join-Path $inputs $_) }) {
    foreach ($name in $feedbackHashes.Keys) {
        $wave = Join-Path $inputs $name
        if ((File-Digest $wave) -ne $feedbackHashes[$name]) { throw "Feedback sound checksum mismatch: $name" }
        $feedbackResources += "/resource:$wave,$name"
    }
}
function Get-Verified($path,$url,$hash) {
    if (!(Test-Path -LiteralPath $path)) {
        $temp = "$path.$([Guid]::NewGuid().ToString('N')).part"
        $client=New-Object Net.WebClient
        try { $client.DownloadFile($url,$temp) } finally { $client.Dispose() }
        if ((File-Digest $temp) -ne $hash) {throw "Download checksum mismatch: $url"}
        [IO.File]::Move($temp,$path)
    }
    if ((File-Digest $path) -ne $hash) {throw "Input checksum mismatch: $path"}
}
Get-Verified "$inputs\loader.zip" 'https://github.com/LavaGang/MelonLoader/releases/download/v0.7.3/MelonLoader.x64.zip' '5B2B2F3D1CD42B59EC886C5BDC2663EDAE87A0097A4F4A8F58C0965A99DDA416'
$cppVersion='2022.1.0-pre-release.21'
$cppRelease="https://github.com/SamboyCoding/Cpp2IL/releases/download/$cppVersion"
Get-Verified "$inputs\Cpp2IL.exe" "$cppRelease/Cpp2IL-$cppVersion-Windows.exe" '663FB432433B4371FD1EE0EBC321A8FFF2A9AAC5AC4230C843F9E03DDEE4E04C'
Get-Verified "$inputs\Cpp2IL.Plugin.StrippedCodeRegSupport.dll" "$cppRelease/Cpp2IL.Plugin.StrippedCodeRegSupport.dll" '2CC4F8C66541F18B4DAED5410149EE7859C3190454D30BDA5CCD0895D2989EE6'
Get-Verified "$inputs\Cpp2IL-MIT.txt" "https://raw.githubusercontent.com/SamboyCoding/Cpp2IL/$cppVersion/LICENSE" '1A80D1B99E958385045DA1E383A105895D1C997EF2B36448430DBFE3763FE670'
Get-Verified "$inputs\unity-2022.3.62.zip" 'https://github.com/LavaGang/MelonLoader.UnityDependencies/releases/download/2022.3.62/Managed.zip' 'E56A9F20544D4B79560DA04BF7745377EC52A3406A62F744B3B41E256E34CAA6'
Get-Verified "$inputs\runtime.zip" 'https://builds.dotnet.microsoft.com/dotnet/Runtime/6.0.36/dotnet-runtime-6.0.36-win-x64.zip' 'C077CCC342C5571CEB7A3C06D1DFBC99B989ED5A6E0F3A0B0B450531C1259615'
Get-Verified "$inputs\net6ref.zip" 'https://api.nuget.org/v3-flatcontainer/microsoft.netcore.app.ref/6.0.36/microsoft.netcore.app.ref.6.0.36.nupkg' 'F4B66056820517CA8DC94BBC91D26B6062EEB4C17F70BD8AF361CDDB2C30971F'
Get-Verified "$inputs\roslyn.zip" 'https://api.nuget.org/v3-flatcontainer/microsoft.net.compilers.toolset/4.8.0/microsoft.net.compilers.toolset.4.8.0.nupkg' '37333F4F1E2CE55E621355D6DA651DC23D4CB5F94A8F76B9478816E87F110AD9'
$base='https://raw.githubusercontent.com/1579486875/SiNiSistar2-AllAbnormalMod/54dd692668aa1190a03e8278f076b48bec368a9f/ModData/MelonLoader/Il2CppAssemblies'
foreach($line in Get-Content shared/build-refs.sha256){
    $name,$hash=$line.Split(' ')
    Get-Verified "$inputs\interop\$name" "$base/$name" $hash
}
function Expand-VerifiedArchive($archive,$destination,[string]$requiredPrefix='') {
    if (!(Test-Path -LiteralPath $destination)) {
        [IO.Compression.ZipFile]::ExtractToDirectory($archive,$destination)
    }
    $zip=[IO.Compression.ZipFile]::OpenRead($archive)
    $expected=@{}
    try {
        foreach ($entry in $zip.Entries) {
            if (!$entry.Name) { continue }
            $expected[$entry.FullName.Replace('/','\')]=$entry
        }
        $dirs=New-Object 'Collections.Generic.Stack[string]'
        $dirs.Push($destination)
        while ($dirs.Count -gt 0) {
            $directory=Get-Item -LiteralPath $dirs.Pop() -Force
            if ($directory.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Unexpected cache link: $directory" }
            foreach ($file in Get-ChildItem -LiteralPath $directory.FullName -Force) {
                if ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Unexpected cache link: $file" }
                if ($file.PSIsContainer) { $dirs.Push($file.FullName); continue }
                $relative=$file.FullName.Substring($destination.Length+1)
                $entry=$expected[$relative]
                if (!$entry -or $entry.Length -ne $file.Length) { throw "Unexpected cached file: $relative" }
                $stream=$entry.Open()
                $sha=[Security.Cryptography.SHA256]::Create()
                try { $hash=[BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','') }
                finally { $sha.Dispose(); $stream.Dispose() }
                if ((File-Digest $file.FullName) -ne $hash) { throw "Cached file checksum mismatch: $relative" }
                $expected.Remove($relative)
            }
        }
        foreach ($missing in $expected.Keys) {
            if ($missing.StartsWith($requiredPrefix,[StringComparison]::OrdinalIgnoreCase)) {
                throw "Missing cached file: $missing in $destination"
            }
        }
    } finally { $zip.Dispose() }
}
# Older reference caches contain only the targeting assemblies used by csc.
Expand-VerifiedArchive (Join-Path $inputs 'net6ref.zip') (Join-Path $inputs 'net6ref') 'ref\net6.0\'
foreach ($package in 'roslyn','loader') {
    Expand-VerifiedArchive (Join-Path $inputs "$package.zip") (Join-Path $inputs $package)
}
$csc="$inputs\roslyn\tasks\net472\csc.exe"
$refs=Get-ChildItem "$inputs\net6ref\ref\net6.0\*.dll","$inputs\loader\MelonLoader\net6\MelonLoader.dll","$inputs\loader\MelonLoader\net6\Il2CppInterop.Runtime.dll" | ForEach-Object {'/r:'+$_.FullName}
$refs+=Get-Content shared/build-refs.sha256 | ForEach-Object { '/r:'+(Join-Path "$inputs\interop" $_.Split(' ')[0]) }
& $csc /nologo /utf8output /noconfig /nostdlib /target:library /optimize+ /deterministic /out:obj\Sanctum.Status.dll /resource:shared\statuses.tsv,statuses.tsv /resource:shared\arena-species.tsv,arena-species.tsv $refs $feedbackResources shared\FeedbackSound.cs shared\StatusProtocol.cs plugin\StatusMod.cs plugin\SaveLoadObserver.cs plugin\GameOverlay.cs plugin\OverlayPause.cs plugin\OverlaySession.cs plugin\Arena.cs plugin\Arena.Catalog.cs plugin\Arena.Combat.cs plugin\ArenaFighter.cs plugin\ArenaNativeMove.cs plugin\PlayerTravel.cs plugin\WorldMapTravel.cs plugin\PlayerActions.cs plugin\MagicArrowLead.cs
if($LASTEXITCODE){throw 'Game plugin compilation failed'}

$lines = New-Object 'Collections.Generic.List[string]'
foreach($line in Get-Content shared/distribution.tsv -Encoding UTF8){$lines.Add($line)}
$generator='MelonLoader/Dependencies/Il2CppAssemblyGenerator'
$embed=@(
    @('plugin.dll','obj\Sanctum.Status.dll','Mods/Sanctum.Status.dll'),
    @('versions.txt','notices\components.txt','SanctumTrainer/components.txt'),
    @('trainer.license','LICENSE','SanctumTrainer/licenses/Trainer-MIT.txt'),
    @('community.license','notices\AllAbnormalMod-LICENSE.txt','SanctumTrainer/licenses/AllAbnormalMod-MIT.txt'),
    @('cpp2il.exe',"$inputs\Cpp2IL.exe","$generator/Cpp2IL/Cpp2IL.exe"),
    @('cpp2il.plugin',"$inputs\Cpp2IL.Plugin.StrippedCodeRegSupport.dll","$generator/Cpp2IL/Plugins/Cpp2IL.Plugin.StrippedCodeRegSupport.dll"),
    @('cpp2il.license',"$inputs\Cpp2IL-MIT.txt",'SanctumTrainer/licenses/Cpp2IL-MIT.txt'),
    @('unity.zip',"$inputs\unity-2022.3.62.zip","$generator/UnityDependencies_2022.3.62.zip")
)
$resources=@("/resource:$inputs\loader.zip,loader.zip","/resource:$inputs\runtime.zip,runtime.zip",'/resource:shared\statuses.tsv,statuses.tsv','/resource:shared\status-guide.txt,status-guide.txt','/resource:obj\payload.tsv,payload.tsv')
foreach($item in $embed){
    $digest=File-Digest $item[1]
    if($item[0] -eq 'unity.zip'){
        # A consumed archive can be checked offline using just the file hashes.
        $zip=[IO.Compression.ZipFile]::OpenRead($item[1])
        $sha=[Security.Cryptography.SHA256]::Create()
        try {
            $hashes=foreach($entry in $zip.Entries){
                $inputStream=$entry.Open()
                try { $entry.FullName + [char]9 + [BitConverter]::ToString($sha.ComputeHash($inputStream)).Replace('-','') }
                finally { $inputStream.Dispose() }
            }
        } finally { $zip.Dispose(); $sha.Dispose() }
        if($hashes.Count -ne 64){throw 'Unexpected Unity dependency count'}
        [IO.File]::WriteAllLines((Join-Path $PSScriptRoot 'obj\unity-sha256.tsv'),[string[]]$hashes,(New-Object Text.UTF8Encoding($false)))
        $resources+='/resource:obj\unity-sha256.tsv,unity-sha256.tsv'
        if(!$BundleUnity){
            $lines.Add(('external',$item[0],$item[2],$digest -join [char]9))
            continue
        }
    }
    $lines.Add(('embedded',$item[0],$item[2],$digest -join [char]9))
    $resources+='/resource:'+$item[1]+','+$item[0]
}
[IO.File]::WriteAllLines((Join-Path $PSScriptRoot 'obj\payload.tsv'),$lines,(New-Object Text.UTF8Encoding($false)))
$resources+='/r:Microsoft.CSharp.dll'
$resources+='src\OfflineSetup.cs'
& $csc /nologo /utf8output /target:winexe /optimize+ /deterministic /platform:x64 /win32icon:assets\icon.ico /out:release\SiNiSistar2_Trainer.exe /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.IO.Compression.dll $resources $feedbackResources shared\FeedbackSound.cs shared\StatusProtocol.cs src\SiNiSistar2Trainer.cs src\StatusInstaller.cs src\StatusPage.cs src\StatusPage.Layout.cs src\StatusFaq.cs src\TrainerForm.Overlay.cs src\ArenaPage.cs src\TravelPage.cs src\FeedbackControls.cs
if($LASTEXITCODE){throw 'Trainer compilation failed'}
Write-Host ("release\SiNiSistar2_Trainer.exe  SHA-256 " + (File-Digest 'release\SiNiSistar2_Trainer.exe'))
