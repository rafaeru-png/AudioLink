[CmdletBinding()]
param(
  [string]$Version = '0.1.0',
  [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'

if ($Version -notmatch '^[0-9]+\.[0-9]+\.[0-9]+(?:-[0-9A-Za-z.-]+)?$') {
  throw 'Version precisa seguir o formato semver simples, por exemplo 0.1.0.'
}

$projectRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$distRoot = Join-Path $projectRoot 'dist'
$packageName = "AudioLink-v$Version-win-x64"
$packageRoot = Join-Path $distRoot $packageName
$publishRoot = Join-Path $distRoot ("_publish-$Version")
$archivePath = Join-Path $distRoot "$packageName.zip"
$checksumPath = "$archivePath.sha256"

New-Item -ItemType Directory -Path $distRoot -Force | Out-Null

foreach ($target in @($packageRoot, $publishRoot, $archivePath, $checksumPath)) {
  if (Test-Path -LiteralPath $target) {
    Remove-Item -LiteralPath $target -Recurse -Force
  }
}

$localDotnet = Join-Path $projectRoot '.tools\dotnet\dotnet.exe'
if (Test-Path -LiteralPath $localDotnet) {
  $dotnetCommand = $localDotnet
} else {
  $dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
  if (-not $dotnet) {
    throw 'O SDK .NET não foi encontrado. Instale o .NET 8 SDK ou mantenha o SDK local em .tools\dotnet.'
  }
  $dotnetCommand = $dotnet.Source
}

$publishArguments = @(
  'publish',
  (Join-Path $projectRoot 'src\AudioLink.Desktop\AudioLink.Desktop.csproj'),
  '--configuration', $Configuration,
  '--runtime', 'win-x64',
  '--self-contained', 'true',
  '--output', $publishRoot
)

Write-Host "Publicando AudioLink $Version..."
& $dotnetCommand @publishArguments
if ($LASTEXITCODE -ne 0) {
  throw "A publicação do AudioLink falhou com o código $LASTEXITCODE."
}

$node = Get-Command node -ErrorAction SilentlyContinue
if (-not $node) {
  throw 'Node.js não foi encontrado nesta máquina para entrar no pacote.'
}

New-Item -ItemType Directory -Path $packageRoot -Force | Out-Null
Copy-Item -Path (Join-Path $publishRoot '*') -Destination $packageRoot -Recurse -Force
Copy-Item -Path (Join-Path $projectRoot 'demo') -Destination $packageRoot -Recurse -Force
New-Item -ItemType Directory -Path (Join-Path $packageRoot 'scripts') -Force | Out-Null
Copy-Item -Path (Join-Path $projectRoot 'scripts\start-demo.ps1') -Destination (Join-Path $packageRoot 'scripts\start-demo.ps1') -Force
Copy-Item -Path (Join-Path $projectRoot 'scripts\Start-AudioLink.cmd') -Destination (Join-Path $packageRoot 'Start-AudioLink.cmd') -Force
Copy-Item -Path (Join-Path $projectRoot 'README.md') -Destination $packageRoot -Force
Copy-Item -Path (Join-Path $projectRoot 'CHANGELOG.md') -Destination $packageRoot -Force
Copy-Item -Path (Join-Path $projectRoot 'SECURITY.md') -Destination $packageRoot -Force
Copy-Item -Path (Join-Path $projectRoot 'docs\GUIA_DE_USO.md') -Destination $packageRoot -Force

$runtimeRoot = Join-Path $packageRoot 'runtime'
New-Item -ItemType Directory -Path $runtimeRoot -Force | Out-Null
Copy-Item -Path $node.Source -Destination (Join-Path $runtimeRoot 'node.exe') -Force

$versionText = @(
  "AudioLink $Version"
  'Windows x64 autocontido'
  'O servidor local usa o runtime Node.js incluído em runtime\node.exe.'
) -join [Environment]::NewLine
Set-Content -LiteralPath (Join-Path $packageRoot 'VERSAO.txt') -Value $versionText -Encoding utf8

Compress-Archive -Path (Join-Path $packageRoot '*') -DestinationPath $archivePath -CompressionLevel Optimal
$hash = (Get-FileHash -LiteralPath $archivePath -Algorithm SHA256).Hash.ToLowerInvariant()
Set-Content -LiteralPath $checksumPath -Value "$hash  $packageName.zip" -Encoding ascii

Remove-Item -LiteralPath $publishRoot -Recurse -Force

Write-Host "Pacote: $archivePath"
Write-Host "Checksum: $checksumPath"
