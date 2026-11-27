[CmdletBinding()]
param(
    [string] $DotNet = 'dotnet',
    [switch] $Publish,
    [switch] $Hardware,
    [switch] $VerifyWrites,
    [switch] $VerifyNvda,
    [switch] $VerifyUpdate
)

$ErrorActionPreference = 'Stop'
$project = (Get-Item -LiteralPath $PSScriptRoot -Force).FullName
if ((Get-Item -LiteralPath $project -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
    throw 'The project root is a reparse point.'
}

function Get-ProjectPath([string] $relative) {
    $path = [IO.Path]::GetFullPath((Join-Path $project $relative))
    if (-not $path.StartsWith($project + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw "Outside the project: $path"
    }
    for ($part = $path; $part -ne $project; $part = Split-Path -Parent $part) {
        if ((Test-Path -LiteralPath $part) -and ((Get-Item -LiteralPath $part -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Unexpected reparse point: $part"
        }
    }
    return $path
}

$appProject = Get-ProjectPath 'src\hyperprosz.csproj'
$checksProject = Get-ProjectPath 'tests\HyperProsz.Checks.csproj'
$version = ([xml][IO.File]::ReadAllText($appProject)).Project.PropertyGroup.Version
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
$archiveName = "niepotrzebne\hyperprosz-$version-$stamp"
$staging = Get-ProjectPath 'robocze\publish'
$evidence = Get-ProjectPath 'audyt'
$utf8 = [Text.UTF8Encoding]::new($false)

function Move-BuildOutput([string] $relative, [string] $archiveLeaf) {
    $source = Get-ProjectPath $relative
    if (-not (Test-Path -LiteralPath $source -PathType Container)) {
        return
    }
    if ((Resolve-Path -LiteralPath $source).ProviderPath -ne $source) {
        throw "Unexpected build path: $source"
    }
    $archive = Get-ProjectPath $archiveName
    $target = Get-ProjectPath (Join-Path $archiveName $archiveLeaf)
    [void][IO.Directory]::CreateDirectory($archive)
    Move-Item -LiteralPath $source -Destination $target
    Write-Output "Archived $source to $target"
}

function Check-Exit([string] $action) {
    if ($LASTEXITCODE -ne 0) {
        throw "$action failed with exit code $LASTEXITCODE."
    }
}

$reportedSdk = & $DotNet --version
Check-Exit 'SDK check'
if ($reportedSdk -notlike '10.*') {
    throw 'Use the .NET 10 SDK. Pass -DotNet with its dotnet.exe if needed.'
}
$firstBuild = $false
$buildGuard = [Threading.Mutex]::new($true, 'Local\hyperprosz-build-456200a4-d326-476c-b66a-ebdd8ae44905', [ref]$firstBuild)
if (-not $firstBuild) {
    $buildGuard.Dispose()
    throw 'A hyperprosz build is already running.'
}
Push-Location -LiteralPath $project
try {
    [void][IO.Directory]::CreateDirectory((Get-ProjectPath 'niepotrzebne'))
    Move-BuildOutput 'robocze\build' 'previous-build'
    Move-BuildOutput 'robocze\publish' 'previous-publish'
    Move-BuildOutput 'robocze\update-test' 'previous-update-test'
    & $DotNet build $checksProject -c Release --disable-build-servers --verbosity minimal
    Check-Exit 'Build'

    $checker = Get-ProjectPath 'robocze\build\HyperProsz.Checks\bin\Release\net10.0-windows\HyperProsz.Checks.exe'
    $arguments = @()
    $kind = 'lokalne'
    if ($Hardware -or $VerifyWrites) {
        $arguments += '--hardware'
        $kind = 'sprzet'
    }
    if ($VerifyWrites) {
        $arguments += '--verify-writes'
        $kind = 'zapis-sprzet'
    }
    $testOutput = & $checker @arguments
    $testStatus = $LASTEXITCODE
    $testOutput
    if ($testStatus -ne 0) {
        throw "Checks failed with exit code $testStatus."
    }
    [void][IO.Directory]::CreateDirectory($evidence)
    [IO.File]::WriteAllLines((Get-ProjectPath "audyt\testy-$version-$kind.txt"), [string[]]$testOutput, $utf8)

    if ($VerifyWrites) {
        $quadOutput = & $checker '--quad-verify'
        $quadStatus = $LASTEXITCODE
        $quadOutput
        if ($quadStatus -ne 0) {
            throw "QuadCast checks failed with exit code $quadStatus."
        }
        [IO.File]::WriteAllLines((Get-ProjectPath "audyt\testy-$version-quadcast.txt"), [string[]]$quadOutput, $utf8)
    }
    if ($VerifyNvda) {
        $nvdaOutput = & $checker '--nvda-feedback'
        $nvdaStatus = $LASTEXITCODE
        $nvdaOutput
        if ($nvdaStatus -ne 0) {
            throw "NVDA checks failed with exit code $nvdaStatus."
        }
        [IO.File]::WriteAllLines((Get-ProjectPath "audyt\testy-$version-nvda.txt"), [string[]]$nvdaOutput, $utf8)
        foreach ($mode in @('headset-nvda', 'nvda-filter', 'nvda-default-volume')) {
            $modeOutput = & $checker "--$mode"
            $modeStatus = $LASTEXITCODE
            $modeOutput
            if ($modeStatus -ne 0) {
                throw "Check $mode failed with exit code $modeStatus."
            }
            [IO.File]::WriteAllLines((Get-ProjectPath "audyt\testy-$version-$mode.txt"), [string[]]$modeOutput, $utf8)
        }
    }

    if ($Publish) {
        $packageArguments = @(
            'publish', $appProject, '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true',
            '--disable-build-servers', '-p:PublishSingleFile=true',
            '-p:IncludeNativeLibrariesForSelfExtract=true', '-p:EnableCompressionInSingleFile=true',
            '-p:DebugType=None', '-p:DebugSymbols=false'
        )
        & $DotNet @packageArguments -o $staging
        Check-Exit 'Publish'

        $candidate = Get-ProjectPath 'robocze\publish\hyperprosz.exe'
        if ($VerifyUpdate) {
            $older = Get-ProjectPath 'robocze\update-test\older'
            $fixture = Get-ProjectPath 'robocze\update-test\fixture'
            $previous = Get-ProjectPath 'dist\hyperprosz.exe'
            $oldPackage = Get-ProjectPath 'robocze\update-test\older\hyperprosz.exe'
            if ((Test-Path -LiteralPath $previous -PathType Leaf) -and
                (Get-Item -LiteralPath $previous).VersionInfo.ProductName -eq 'hyperprosz' -and
                [version](Get-Item -LiteralPath $previous).VersionInfo.FileVersion -lt
                    [version](Get-Item -LiteralPath $candidate).VersionInfo.FileVersion) {
                [void][IO.Directory]::CreateDirectory($older)
                [IO.File]::Copy($previous, $oldPackage)
            }
            else {
                & $DotNet @packageArguments -o $older -p:Version=0.9 -p:InformationalVersion=0.9
                Check-Exit 'Build previous update fixture'
            }
            $updateOutput = & $checker '--update-audit' $oldPackage $candidate $fixture
            $updateStatus = $LASTEXITCODE
            $updateOutput
            if ($updateStatus -ne 0) {
                throw "Update audit failed with exit code $updateStatus."
            }
            [IO.File]::WriteAllLines((Get-ProjectPath "audyt\testy-$version-updater.txt"), [string[]]$updateOutput, $utf8)
        }
        if ($VerifyNvda) {
            $probe = Start-Process -FilePath $candidate -ArgumentList '--test-nvda' -WindowStyle Hidden -PassThru -Wait
            if ($probe.ExitCode -ne 0) {
                throw "NVDA from the single-file build failed with exit code $($probe.ExitCode)."
            }
            Write-Output 'Prism in the single-file EXE: NVDA accepted the test.'
        }
        $dist = Get-ProjectPath 'dist'
        $destination = Get-ProjectPath 'dist\hyperprosz.exe'
        $hash = (Get-FileHash -LiteralPath $candidate -Algorithm SHA256).Hash
        [void][IO.Directory]::CreateDirectory($dist)
        if (Test-Path -LiteralPath $destination -PathType Leaf) {
            $archive = Get-ProjectPath $archiveName
            $backup = Get-ProjectPath (Join-Path $archiveName 'poprzedni-hyperprosz.exe')
            [void][IO.Directory]::CreateDirectory($archive)
            [IO.File]::Replace($candidate, $destination, $backup)
        }
        else {
            [IO.File]::Move($candidate, $destination)
        }
        if ((Get-FileHash -LiteralPath $destination -Algorithm SHA256).Hash -ne $hash) {
            throw 'The SHA-256 of the published file differs from the package candidate.'
        }
        [IO.File]::WriteAllText((Get-ProjectPath 'dist\SHA256.txt'), "$hash  hyperprosz.exe" + [Environment]::NewLine, $utf8)
        [IO.File]::Copy((Get-ProjectPath 'vendor\prism\LICENCJE.txt'), (Get-ProjectPath 'dist\LICENCJE.txt'), $true)
        Get-Item -LiteralPath $destination | Select-Object FullName, Length
        Write-Output "SHA-256 $hash"
    }
    Move-BuildOutput 'robocze\build' 'build'
    Move-BuildOutput 'robocze\publish' 'publish'
    Move-BuildOutput 'robocze\update-test' 'update-test'
}
finally {
    Pop-Location
    $buildGuard.ReleaseMutex()
    $buildGuard.Dispose()
}
