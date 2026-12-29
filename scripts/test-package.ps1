$ErrorActionPreference = 'Stop'
$sample = Join-Path $env:TEMP ([guid]::NewGuid().ToString())
$feed = (Resolve-Path artifacts).Path
$version = (Get-Item artifacts/DotNetStyle.*.nupkg).BaseName.Substring('DotNetStyle.'.Length)
dotnet new classlib -o $sample -n Consumer --no-restore
if ($LASTEXITCODE) { throw 'Sample creation failed' }
Push-Location $sample
try {
    dotnet add package DotNetStyle --source $feed --version $version
    if ($LASTEXITCODE) { throw 'Sample restore failed' }
    "public class Class1`n{`n}" | Set-Content Class1.cs
    dotnet build --no-restore
    if ($LASTEXITCODE) { throw 'Valid consumer failed' }
    "public class WrongName`n{`n}" | Set-Content Class1.cs
    $output = dotnet build --no-restore 2>&1
    if (!$LASTEXITCODE -or !($output -match 'AH001')) { throw 'Expected AH001 on file name mismatch' }
} finally {
    Pop-Location
}

# The last build must fail with AH001. Report success once that diagnostic was verified.
Write-Output "Verified the analyzer in a standalone consumer"
exit 0
