#requires -Version 7.4
[CmdletBinding()]
param([switch]$SkipUI)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$dir=Join-Path $root ('audit\run-'+[Guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($dir)|Out-Null
Push-Location -LiteralPath $root
try{
    dotnet build qa -c Release -v:q
    if($LASTEXITCODE -ne 0){throw 'Test build failed.'}
    $count=0
    foreach($case in 'suite','extra','verify','v12 keys','v12 updates','v12 chats','v12 storage','v12 auto','v12 integrity'){
        $argList=@(if($case -ne 'suite'){$case.Split(' ')})
        $log=Join-Path $dir "$case.log"
        & ./qa/bin/Release/net10.0-windows/Checks.exe @argList >$log 2>&1
        if($LASTEXITCODE -ne 0){Get-Content -LiteralPath $log -Tail 10;throw "Failed $case"}
        $marker=@{suite='ALL SUITE TESTS PASSED';extra='ALL MATRIX TESTS PASSED';verify='ALL VERIFICATION TESTS PASSED'}[$case]
        if($marker -and (Get-Content -LiteralPath $log -Tail 1) -ne $marker){throw "Wrong suite for $case"}
        $n=(Select-String -LiteralPath $log -Pattern '^PASS\s').Count
        if($n -eq 0){throw "No tests $case"}
        $count+=$n
        Write-Output "$case $n"
    }
    if(-not $SkipUI){
        dotnet build src -c Release -r win-x64 --self-contained true -p:VerifyUI=true -o "$dir\ui" -v:q
        if($LASTEXITCODE -ne 0){throw 'UI test build failed.'}
        foreach($case in 'base','regression','reading','skills','move','themes','update-ui'){
            $folder=Join-Path $dir $case
            $argList=[string][char]34+$folder+[char]34
            if($case -ne 'base'){$argList+=' '+$case}
            $program=Start-Process -FilePath "$dir\ui\CodexVault.exe" -ArgumentList $argList -WindowStyle Hidden -Wait -PassThru
            $log="$folder\ui.log"
            if($program.ExitCode -ne 0 -or (Get-Content -LiteralPath $log -Tail 1) -ne 'DONE'){Get-Content -LiteralPath $log -Tail 10;throw "Failed $case"}
            $n=(Select-String -LiteralPath $log -Pattern '^PASS\s').Count
            if($n -eq 0){throw "No UI tests $case"}
            $count+=$n
            Write-Output "$case $n"
        }
    }
    Write-Output "Passed $count checks. Private test logs in $dir"
}finally{Pop-Location}
