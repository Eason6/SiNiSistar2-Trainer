param([Parameter(Mandatory)][string]$Exe,[Parameter(Mandatory)][string]$FixtureRoot)
$ErrorActionPreference='Stop'
$app=[Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Exe).Path)
$installer=$app.GetType('SiNiSistar2Trainer.StatusInstaller',$true)
$valid=$installer.GetMethod('Valid',[Reflection.BindingFlags]'NonPublic,Static')
$detect=$app.GetType('SiNiSistar2Trainer.MemoryBridge').GetMethod('DetectGameVersion',[Reflection.BindingFlags]'NonPublic,Static')
$type=$app.GetType('SiNiSistar2Trainer.StatusPage')
$dir=(New-Item -ItemType Directory -Path (Join-Path $FixtureRoot ('directory-test-'+[guid]::NewGuid().ToString('N')))).FullName
$game=Join-Path $dir 'SiNiSistar2.exe'
function Confirm-Display([string]$expected) {
    if(!$valid.Invoke($null,@($dir))){throw "Rejected complete game directory without version information: $dir"}
    if($detect.Invoke($null,@($game.PSObject.BaseObject)) -cne $expected){throw "Wrong general tab version, expected $expected"}
    $values=[object[]]::new(1)
    $values[0]=[string[]]@($dir)
    $page=[Activator]::CreateInstance($type,[Reflection.BindingFlags]'NonPublic,Instance',$null,$values,$null)
    try {
        $label=$type.GetField('location',[Reflection.BindingFlags]'NonPublic,Instance').GetValue($page)
        if($label.Text -cne $expected){throw "Status tab showed $($label.Text), expected $expected"}
        if(!$type.GetField('init',[Reflection.BindingFlags]'NonPublic,Instance').GetValue($page).Enabled){throw 'Initialization disabled'}
    } finally {$page.Dispose()}
}
[IO.File]::WriteAllText($game,'fixture')
[IO.File]::WriteAllText("$dir\GameAssembly.dll",'fixture')
if($valid.Invoke($null,@($dir))){throw 'Missing data directory accepted'}
$null=New-Item -ItemType Directory -Path "$dir\SiNiSistar2_Data"
$unknown='未知版本'
Confirm-Display $unknown
$old=[Environment]::CurrentDirectory
try {
    [Environment]::CurrentDirectory=$dir
    if(!$installer.GetMethod('Find',[Reflection.BindingFlags]'NonPublic,Static').Invoke($null,@()).Contains($dir)){throw 'Auto-discovery skipped unversioned game'}
} finally {[Environment]::CurrentDirectory=$old}
[IO.File]::WriteAllText("$dir\readme.txt","SiNiSistar2 v1.3.1")
Confirm-Display 'v1.3.1'
if(Test-Path "$dir\build_info.txt"){throw 'Version detection created game files'}
[IO.File]::WriteAllText("$dir\build_info.txt","  ")
Confirm-Display 'v1.3.1'
[IO.File]::WriteAllText("$dir\build_info.txt"," v1.3.1-abc ")
Confirm-Display 'v1.3.1-abc'
$locked=[IO.File]::Open("$dir\build_info.txt",'Open','Read','None')
try {Confirm-Display 'v1.3.1'} finally {$locked.Dispose()}
Write-Host 'PASS discovery, required data, general and status tabs, missing / blank / locked files and version precedence'
