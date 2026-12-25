param(
  [int]$Port = 4173,
  [string]$BindAddress = '0.0.0.0',
  [switch]$Https,
  [string]$PfxPath = '',
  [string]$PfxPassword = 'audiolink-dev'
)

$projectRoot = Split-Path -Parent $PSScriptRoot
$serverScript = Join-Path $projectRoot 'demo\server.mjs'
$bundledNode = Join-Path $projectRoot 'runtime\node.exe'
$systemNode = Get-Command node -ErrorAction SilentlyContinue
$nodeCommand = if (Test-Path -LiteralPath $bundledNode) {
  (Resolve-Path -LiteralPath $bundledNode).Path
} elseif ($systemNode) {
  $systemNode.Source
} else {
  $null
}

if ([string]::IsNullOrWhiteSpace($nodeCommand)) {
  throw 'O AudioLink não encontrou o runtime necessário para iniciar o servidor local.'
}

$nodeArguments = @($serverScript, '--port', $Port, '--host', $BindAddress)

if ($Https) {
  if (-not (Get-Command New-SelfSignedCertificate -ErrorAction SilentlyContinue)) {
    throw 'New-SelfSignedCertificate não está disponível. Informe -PfxPath para um certificado PFX existente.'
  }

  if ([string]::IsNullOrWhiteSpace($PfxPath)) {
    $certDirectory = Join-Path ([System.IO.Path]::GetTempPath()) 'AudioLink-Codex'
    New-Item -ItemType Directory -Path $certDirectory -Force | Out-Null
    $PfxPath = Join-Path $certDirectory "audiolink-$Port.pfx"
  } else {
    $parentDirectory = Split-Path -Parent $PfxPath
    if ($parentDirectory) {
      New-Item -ItemType Directory -Path $parentDirectory -Force | Out-Null
    }
  }

  if (-not (Test-Path -LiteralPath $PfxPath)) {
    $lanAddresses = @(Get-NetIPAddress -AddressFamily IPv4 -ErrorAction SilentlyContinue |
      Where-Object { $_.IPAddress -notlike '127.*' -and $_.IPAddress -notlike '169.254.*' } |
      Select-Object -ExpandProperty IPAddress -Unique)
    $certificateNames = @('localhost', '127.0.0.1') + $lanAddresses
    $certificate = New-SelfSignedCertificate `
      -DnsName $certificateNames `
      -CertStoreLocation 'Cert:\CurrentUser\My' `
      -FriendlyName 'AudioLink desenvolvimento local' `
      -KeyExportPolicy Exportable `
      -NotAfter (Get-Date).AddDays(30)
    $securePassword = ConvertTo-SecureString $PfxPassword -AsPlainText -Force
    Export-PfxCertificate `
      -Cert "Cert:\CurrentUser\My\$($certificate.Thumbprint)" `
      -FilePath $PfxPath `
      -Password $securePassword `
      -Force | Out-Null
  }

  $nodeArguments += @('--pfx', $PfxPath, '--pfx-password', $PfxPassword)
}

Start-Process -FilePath $nodeCommand -ArgumentList $nodeArguments -WorkingDirectory $projectRoot -WindowStyle Hidden
$scheme = if ($Https) { 'https' } else { 'http' }
Write-Output "AudioLink demo iniciado em $scheme na porta $Port (bind $BindAddress)"
if ($Https) {
  Write-Output "Certificado PFX: $PfxPath"
  Write-Output 'Certificado de desenvolvimento: o telefone pode pedir confirmação ou instalação da CA antes de liberar a câmera.'
}
