<#
.SYNOPSIS
  Mini-Agente de Telemetria Windows — Projeto Monitor (CPU, RAM e Disco)

.EXAMPLE
  .\agente-monitor.ps1 -ApiUrl "http://localhost:5094" -Token "mon_seu_token" -Once

.EXAMPLE
  .\agente-monitor.ps1 -ApiUrl "http://192.168.1.162:5094" -Token "mon_seu_token" -IntervaloSegundos 30
#>
param(
    [string]$ApiUrl = "http://localhost:5094",
    [Parameter(Mandatory = $true)]
    [string]$Token,
    [int]$IntervaloSegundos = 30,
    [switch]$Once
)

$ErrorActionPreference = "Stop"

function Obter-CpuPercentual {
    # 1) Método mais preciso no Windows 10/11: Performance Counter em tempo real
    try {
        $amostra = (Get-Counter '\Processor(_Total)\% Processor Time' -ErrorAction Stop).CounterSamples[0].CookedValue
        return [math]::Round([math]::Min(100, [math]::Max(0, $amostra)), 1)
    }
    catch {}

    # 2) Fallback 1: WMI PerfFormattedData (funciona em sistemas PT-BR/EN-US caso o nome do contador varie)
    try {
        $perf = Get-CimInstance Win32_PerfFormattedData_PerfOS_Processor -Filter "Name='_Total'" -ErrorAction Stop
        if ($null -ne $perf -and $null -ne $perf.PercentProcessorTime) {
            return [math]::Round([math]::Min(100, [math]::Max(0, [double]$perf.PercentProcessorTime)), 1)
        }
    }
    catch {}

    # 3) Fallback 2: WMI legado Win32_Processor
    $legado = (Get-CimInstance Win32_Processor | Measure-Object -Property LoadPercentage -Average).Average
    if ($null -eq $legado) { return 0.0 }
    return [math]::Round([math]::Min(100, [math]::Max(0, [double]$legado)), 1)
}

function Enviar-Metricas {
    $cpu = Obter-CpuPercentual

    $os = Get-CimInstance Win32_OperatingSystem
    $ramTotalMb = [math]::Round($os.TotalVisibleMemorySize / 1024, 1)
    $ramLivreMb = [math]::Round($os.FreePhysicalMemory / 1024, 1)
    $ramUsadaMb = [math]::Round($ramTotalMb - $ramLivreMb, 1)
    $ramPct = [math]::Round(($ramUsadaMb / $ramTotalMb) * 100, 1)

    $disco = Get-CimInstance Win32_LogicalDisk -Filter "DeviceID='C:'"
    $discoTotalGb = [math]::Round($disco.Size / 1GB, 2)
    $discoUsadoGb = [math]::Round(($disco.Size - $disco.FreeSpace) / 1GB, 2)
    $discoPct = [math]::Round(($discoUsadoGb / $discoTotalGb) * 100, 1)

    $payload = @{
        cpuPercentual      = $cpu
        ramPercentual      = $ramPct
        discoPercentual    = $discoPct
        ramUsadaMb         = $ramUsadaMb
        ramTotalMb         = $ramTotalMb
        discoUsadoGb       = $discoUsadoGb
        discoTotalGb       = $discoTotalGb
        hostname           = $env:COMPUTERNAME
        sistemaOperacional = $os.Caption.Trim()
    } | ConvertTo-Json

    $headers = @{ "X-Agent-Token" = $Token }
    $url = "$($ApiUrl.TrimEnd('/'))/api/metricas"

    try {
        Invoke-RestMethod -Uri $url -Method Post -Headers $headers -ContentType "application/json" -Body $payload | Out-Null
        Write-Host "[$(Get-Date -Format 'HH:mm:ss')] CPU=${cpu}% | RAM=${ramPct}% (${ramUsadaMb}/${ramTotalMb}MB) | Disco=${discoPct}% (${discoUsadoGb}/${discoTotalGb}GB) -> Enviado (201)"
    }
    catch {
        Write-Warning "[$(Get-Date -Format 'HH:mm:ss')] Falha ao enviar telemetria: $($_.Exception.Message)"
    }
}

Write-Host "Mini-Agente Monitor (Windows) iniciado -> $($ApiUrl.TrimEnd('/'))/api/metricas"

if ($Once) {
    Enviar-Metricas
    exit 0
}

while ($true) {
    Enviar-Metricas
    Start-Sleep -Seconds $IntervaloSegundos
}
