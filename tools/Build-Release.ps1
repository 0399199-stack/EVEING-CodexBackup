#requires -Version 7.4
[CmdletBinding()]
param(
    [string]$OutDir,
    [ValidatePattern('^[0-9A-Fa-f]{40}$')][string]$Certificate,
    [uri]$TimestampService
)
$ErrorActionPreference='Stop'
if(-not $IsWindows){throw 'Build on Windows x64.'}
$root=Split-Path -Parent $PSScriptRoot
$version=([xml][IO.File]::ReadAllText("$root\src\CodexVault.csproj")).Project.PropertyGroup[0].Version
if($version -notmatch '^\d+\.\d+\.\d+$'){throw 'Set the stable app version in the project.'}
if(-not $OutDir){$OutDir=Join-Path $root "dist\$version"}
$OutDir=[IO.Path]::GetFullPath($OutDir,(Get-Location).Path)
if(Test-Path -LiteralPath $OutDir){throw 'Use a new release directory.'}
$stage=Join-Path $OutDir "source"
$publish=Join-Path $OutDir "publish"
$app=Join-Path $OutDir "Codex备份助手-$version"
$program='Codex备份助手.exe'
$guides=@('先读我.txt','使用说明.txt','English Guide.txt')
$notices='第三方许可.txt'
$expectedRepo='eveing-stack/EVEING-CodexBackup'
$source=@(
    'Actions','App.xaml','ArchivePage','Automatic','Backup','BatchInstall','ChatPage','Chats','Database',
    'DraftPage','Help','LibraryPages','Localize','MainWindow.xaml','MemoryBook','MemoryPage','MovePage',
    'Overview','Portable','Projects','RecoveryPage','ReleaseSource','Restic','Restore','Review','ReviewPage',
    'SchedulePage','Settings','SkillExportPage','SkillHistory','SkillPages','Skills','SkillShare','SkillTools',
    'Storage','Theme','Transfer','UI','UpdatePage','Updates','Verification','VerificationPage'
)|ForEach-Object {"src\$_.cs"}
$source+=@('src\CodexVault.csproj','src\App.xaml','src\MainWindow.xaml','src\App.ico','src\app.manifest',
    'src\Assets\drive.png','src\Assets\icons.png','qa\Checks.csproj','third-party\restic-0.20.0-win64.zip',
    'tools\Build-Release.ps1','tools\Sign-Manifest.ps1','tools\Test-Local.ps1',
    'README.md','README.en.md','PRODUCT.md','DESIGN.md','.gitattributes','CHANGELOG.md','RELEASING.md','LICENSE','LICENSE-CHOICE.md','release-public.pem','构建说明.txt','global.json','.gitignore',$notices)
$source+=@('AutoTests','Cases','ChatTests','IntegrityTests','Program','RevisionTests','SmokeUi','StorageTests','UpdateTests','VerificationCases','WindowCases')|ForEach-Object {"qa\$_.cs"}
$source+=$guides|ForEach-Object {"说明\$_"}

function New-ReleaseZip([string]$folder,[string[]]$entries,[string]$target) {
    $archive=[IO.Compression.ZipFile]::Open($target,'Create',[Text.Encoding]::UTF8)
    try{
        foreach($entry in $entries){
            $file=Join-Path $folder $entry
            $level=if($entry -match '\.(exe|zip)$'){'NoCompression'}else{'Optimal'}
            $item=$archive.CreateEntry($entry.Replace('\','/'),[IO.Compression.CompressionLevel]$level)
            $item.LastWriteTime=[DateTimeOffset]::new(2000,1,1,0,0,0,[TimeSpan]::Zero)
            $inputFile=[IO.File]::OpenRead($file)
            try{
                $outputEntry=$item.Open()
                try{$inputFile.CopyTo($outputEntry)}finally{$outputEntry.Dispose()}
            }finally{$inputFile.Dispose()}
        }
    }finally{$archive.Dispose()}
}
foreach($name in $source){
    $from=Join-Path $root $name
    $file=Get-Item -Force -LiteralPath $from
    if($file.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)){throw "Link in source package $name"}
    if($file.Extension -notin '.ico','.png','.zip'){
        $content=[IO.File]::ReadAllText($file.FullName)
        foreach($link in [regex]::Matches($content,'(?i)(?<![a-z0-9_-])[a-z0-9_-]+/EVEING-CodexBackup\b')){
            if($link.Value -cne $expectedRepo){throw "Outdated project address in $name"}
        }
        if($content -match '(?im)[a-z]:[\\/]+Users[\\/]+[^\s\\/"<>]+|-----BEGIN (?:RSA |EC |ENCRYPTED )?PRIVATE KEY-----|ghp_[a-z0-9]{32,}|sk-proj-[a-z0-9_-]{32,}'){throw "Review sensitive material in $name"}
    }
    $to=Join-Path $stage $name
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($to))|Out-Null
    [IO.File]::Copy($file.FullName,$to,$false)
}
$config=[IO.File]::ReadAllText("$stage\src\ReleaseSource.cs")
$repo=[regex]::Match($config,'Repository\s*=\s*"([^"]*)"').Groups[1].Value
$pin=[regex]::Match($config,'PublicKey\s*=\s*"([^"]*)"').Groups[1].Value
$pem=[IO.File]::ReadAllText("$stage\release-public.pem").Trim()
$key=[Security.Cryptography.RSA]::Create()
try{
    $key.ImportFromPem($pem)
    $der=$key.ExportSubjectPublicKeyInfo()
    if($repo -cne $expectedRepo -or $key.KeySize -ne 4096 -or
       $config -cnotmatch 'RepositoryId\s*=\s*1502391552;' -or
       ([xml][IO.File]::ReadAllText("$stage\src\CodexVault.csproj")).Project.PropertyGroup[0].RepositoryUrl -cne "https://github.com/$repo" -or
       $pem.Replace("`r",'') -cne $key.ExportSubjectPublicKeyInfoPem().Replace("`r",'') -or
       $pin -cne [Convert]::ToBase64String($der) -or
       [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($der)) -cne '3F48EFD75B70C3D8BCA6A536954229E7992DF6E887451AC5925AB9EC5AF920DA'){
        throw 'Release repository or public signing key mismatch.'
    }
}finally{$key.Dispose()}
$engine=Get-FileHash -LiteralPath "$stage\third-party\restic-0.20.0-win64.zip" -Algorithm SHA256
if($engine.Hash -ne 'BBA9061C3DCE081701AB353EC8CB73A78BE73B71A538AAD560F2D1067602B7FE'){throw 'Engine archive differs from the pinned release.'}
New-ReleaseZip $stage $source "$OutDir\CodexBackup-$version-source.zip"
Push-Location -LiteralPath $stage
try{
    dotnet publish src/CodexVault.csproj -c Release -r win-x64 --self-contained true -p:VerifyUI=false -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:Deterministic=true "-p:PathMap=$stage=/_/" -o $publish -v:minimal
    if($LASTEXITCODE -ne 0){throw 'Release build failed.'}
}finally{Pop-Location}
[IO.Directory]::CreateDirectory($app)|Out-Null
$exe=Join-Path $app $program
[IO.File]::Copy("$publish\CodexVault.exe",$exe,$false)
if([Diagnostics.FileVersionInfo]::GetVersionInfo($exe).ProductVersion -ne $version){throw 'Executable version mismatch.'}
if($Certificate){
    if(-not $TimestampService -or $TimestampService.Scheme -ne 'https'){throw 'Provide an HTTPS timestamp service.'}
    signtool.exe sign /sha1 $Certificate /fd SHA256 /tr $TimestampService.AbsoluteUri /td SHA256 $exe
    if($LASTEXITCODE -ne 0){throw 'Code signing failed.'}
    signtool.exe verify /pa /v $exe
    if($LASTEXITCODE -ne 0){throw 'Authenticode verification failed.'}
}
foreach($name in $guides+@($notices)){
    $from=if($name -eq $notices){"$stage\$name"}else{"$stage\说明\$name"}
    $body=[IO.File]::ReadAllText($from) -replace '\r?\n',[Environment]::NewLine
    [IO.File]::WriteAllText("$app\$name",$body,[Text.UTF8Encoding]::new($true))
}
New-ReleaseZip $app (@($program)+$guides+@($notices)) "$OutDir\CodexBackup-$version-win-x64.zip"
$lines=Get-ChildItem -LiteralPath $OutDir -File -Filter '*.zip'|Sort-Object Name|ForEach-Object { (Get-FileHash -LiteralPath $_.FullName).Hash+'  '+$_.Name }
[IO.File]::WriteAllLines("$OutDir\SHA256SUMS.txt",[string[]]$lines,[Text.Encoding]::ASCII)
$lines
