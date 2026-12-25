param(
  [int]$Port = 4173,
  [string]$BindAddress = '0.0.0.0',
  [switch]$Https,
  [string]$PfxPath = '',
  [string]$PfxPassword = '',
  [string]$PidPath = ''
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

if ($Https) {
  if (-not (Get-Command New-SelfSignedCertificate -ErrorAction SilentlyContinue)) {
    throw 'New-SelfSignedCertificate não está disponível. Informe -PfxPath para um certificado PFX existente.'
  }

  $generatedPfx = $false
  if ([string]::IsNullOrWhiteSpace($PfxPath)) {
    $generatedPfx = $true
    $certDirectory = Join-Path ([System.IO.Path]::GetTempPath()) 'AudioLink-Codex'
    New-Item -ItemType Directory -Path $certDirectory -Force | Out-Null
    $PfxPath = Join-Path $certDirectory "audiolink-$Port-$([guid]::NewGuid().ToString('N')).pfx"
  } else {
    if ([string]::IsNullOrWhiteSpace($PfxPassword)) {
      throw 'Informe -PfxPassword ao usar um certificado PFX existente.'
    }
    $parentDirectory = Split-Path -Parent $PfxPath
    if ($parentDirectory) {
      New-Item -ItemType Directory -Path $parentDirectory -Force | Out-Null
    }
  }

  if ($generatedPfx -or -not (Test-Path -LiteralPath $PfxPath)) {
    if ([string]::IsNullOrWhiteSpace($PfxPassword)) {
      $passwordBytes = New-Object byte[] 32
      $random = [Security.Cryptography.RandomNumberGenerator]::Create()
      try {
        $random.GetBytes($passwordBytes)
      } finally {
        $random.Dispose()
      }
      $PfxPassword = [BitConverter]::ToString($passwordBytes).Replace('-', '').ToLowerInvariant()
    }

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
    Remove-Item -LiteralPath "Cert:\CurrentUser\My\$($certificate.Thumbprint)" -Force -ErrorAction SilentlyContinue
  }

}

$nodeStartInfo = New-Object System.Diagnostics.ProcessStartInfo
$nodeStartInfo.FileName = $nodeCommand
$nodeStartInfo.WorkingDirectory = $projectRoot
$nodeStartInfo.UseShellExecute = $false
$nodeStartInfo.CreateNoWindow = $true
$nodeStartInfo.WindowStyle = [System.Diagnostics.ProcessWindowStyle]::Hidden
$nodeStartInfo.Arguments = '"' + $serverScript + '"'
$nodeStartInfo.EnvironmentVariables['PORT'] = [string]$Port
$nodeStartInfo.EnvironmentVariables['HOST'] = $BindAddress
if ($Https) {
  $nodeStartInfo.EnvironmentVariables['AUDIOLINK_PFX'] = $PfxPath
  $nodeStartInfo.EnvironmentVariables['AUDIOLINK_PFX_PASSWORD'] = $PfxPassword
}
$nodeProcess = [System.Diagnostics.Process]::Start($nodeStartInfo)

if (-not [string]::IsNullOrWhiteSpace($PidPath)) {
  $pidDirectory = Split-Path -Parent $PidPath
  if ($pidDirectory) {
    New-Item -ItemType Directory -Path $pidDirectory -Force | Out-Null
  }
  $pidTempPath = "$PidPath.tmp"
  [System.IO.File]::WriteAllText($pidTempPath, [string]$nodeProcess.Id, [System.Text.Encoding]::ASCII)
  Move-Item -LiteralPath $pidTempPath -Destination $PidPath -Force
}

if ($Https -and $generatedPfx) {
  $deadline = (Get-Date).AddSeconds(10)
  $ready = $false
  while ((Get-Date) -lt $deadline -and -not $ready) {
    $probe = $null
    try {
      $probe = New-Object System.Net.Sockets.TcpClient
      $probe.Connect('127.0.0.1', $Port)
      $ready = $true
    } catch {
      Start-Sleep -Milliseconds 100
    } finally {
      if ($probe) {
        $probe.Close()
      }
    }
  }
  Remove-Item -LiteralPath $PfxPath -Force -ErrorAction SilentlyContinue
}

Write-Output "AudioLink server PID: $($nodeProcess.Id)"
$scheme = if ($Https) { 'https' } else { 'http' }
Write-Output "AudioLink demo iniciado em $scheme na porta $Port (bind $BindAddress)"
if ($Https) {
  Write-Output "Certificado PFX: $PfxPath"
  Write-Output 'Certificado de desenvolvimento: o telefone pode pedir confirmação ou instalação da CA antes de liberar a câmera.'
}
