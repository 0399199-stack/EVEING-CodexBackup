#requires -Version 7.4
# The private key is supplied as a live handle. This tool never writes it to disk.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Directory,
    [Parameter(Mandatory)][Security.Cryptography.RSA]$SigningKey
)
$ErrorActionPreference='Stop'
$dir=(Resolve-Path -LiteralPath $Directory).Path
$settings=[IO.File]::ReadAllText("$dir\source\src\ReleaseSource.cs")
$repo=[regex]::Match($settings,'Repository\s*=\s*"([^"]*)"').Groups[1].Value
$public=[regex]::Match($settings,'PublicKey\s*=\s*"([^"]*)"').Groups[1].Value
if($repo -notmatch '^[a-zA-Z0-9-]{1,39}/[a-zA-Z0-9_.-]{1,100}$' -or $repo -match '/\.{1,2}$' -or
    $SigningKey.KeySize -lt 3072 -or [Convert]::ToBase64String($SigningKey.ExportSubjectPublicKeyInfo()) -cne $public){
    throw 'Repository or signing key does not match the public release configuration.'
}
$version=([xml][IO.File]::ReadAllText("$dir\source\src\CodexVault.csproj")).Project.PropertyGroup[0].Version
if($version -notmatch '^\d+\.\d+\.\d+$'){throw 'A stable version is required.'}
$asset="CodexBackup-$version-win-x64.zip"
$exe="Codex备份助手.exe"
$files=@($exe,'先读我.txt','使用说明.txt','English Guide.txt','第三方许可.txt')
$archive=[IO.Compression.ZipFile]::OpenRead("$dir\$asset")
try{
    if($archive.Entries.Count -ne $files.Count){throw 'Unexpected files.'}
    foreach($name in $files){
        $item=$archive.GetEntry($name)
        if(-not $item -or $item.Length -lt 1){throw "Missing $name"}
        $stream=$item.Open()
        try{$digest=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream))}finally{$stream.Dispose()}
        $file="$dir\Codex备份助手-$version\$name"
        if($digest -cne (Get-FileHash -LiteralPath $file).Hash){throw "Mismatch $name"}
        if($name -eq $exe){
            $exeHash=$digest
            if([Diagnostics.FileVersionInfo]::GetVersionInfo($file).ProductVersion -cne $version){throw 'Unexpected executable version.'}
        }
    }
}finally{$archive.Dispose()}
$zip=Get-Item -LiteralPath "$dir\$asset"
if($zip.Length -gt 256MB){throw 'Package too large.'}
$json=[ordered]@{
    Repository=$repo
    Version=$version
    Asset=$asset
    Bytes=$zip.Length
    Sha256=(Get-FileHash -LiteralPath $zip.FullName).Hash
    ExecutableSha256=$exeHash
}|ConvertTo-Json -Compress
$bytes=[Text.Encoding]::UTF8.GetBytes($json)
$alg=[Security.Cryptography.HashAlgorithmName]::SHA256
$pad=[Security.Cryptography.RSASignaturePadding]::Pss
$signature=$SigningKey.SignData($bytes,$alg,$pad)
if(-not $SigningKey.VerifyData($bytes,$signature,$alg,$pad)){throw 'Signature check failed.'}
if((Test-Path -LiteralPath "$dir\release-manifest.json") -or (Test-Path -LiteralPath "$dir\release-manifest.sig")){throw 'Signature files already exist.'}
foreach($ext in 'json','sig'){
    $handle=[IO.File]::Open("$dir\release-manifest.$ext",[IO.FileMode]::CreateNew,[IO.FileAccess]::Write)
    try{if($ext -eq 'json'){$handle.Write($bytes)}else{$handle.Write($signature)}}finally{$handle.Dispose()}
}
Write-Output "Verified release manifest for $repo $version"
