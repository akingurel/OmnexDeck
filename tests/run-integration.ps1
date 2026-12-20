param([string]$ProjectRoot = (Split-Path $PSScriptRoot -Parent),[string]$HostExecutable='')
$ErrorActionPreference='Stop'
$hostExe=if($HostExecutable) { (Resolve-Path -LiteralPath $HostExecutable).Path } else { Join-Path $ProjectRoot 'src\Omnex.Host\bin\Debug\net10.0-windows10.0.19041.0\OmnexDeck.exe' }
$testDll=Join-Path $ProjectRoot 'tests\Omnex.Integration\bin\Debug\net10.0\Omnex.Integration.dll'
$testDirectory=Join-Path ([IO.Path]::GetTempPath()) ('OmnexDeck-test-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $testDirectory | Out-Null
$info=Join-Path $testDirectory 'pairing.json'
$hostProcess=Start-Process -FilePath $hostExe -ArgumentList @('--integration',('"'+$testDirectory+'"'),('"'+$info+'"')) -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $testDirectory 'server.log') -RedirectStandardError (Join-Path $testDirectory 'server-error.log')
try {
    for($i=0;$i -lt 30 -and -not (Test-Path -LiteralPath $info);$i++) { Start-Sleep -Milliseconds 500 }
    if(-not (Test-Path -LiteralPath $info)) { throw 'Test server did not start' }
    & dotnet $testDll $info
    if($LASTEXITCODE -ne 0) { Get-Content (Join-Path $testDirectory 'server.log'); Get-Content (Join-Path $testDirectory 'server-error.log'); throw 'Integration checks failed' }
} finally {
    if(-not $hostProcess.HasExited) { Stop-Process -Id $hostProcess.Id }
}

