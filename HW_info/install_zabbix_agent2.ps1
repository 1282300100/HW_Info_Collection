param(
    [Parameter(Mandatory = $true)]
    [string]$MacAddressBase64,
    [Parameter(Mandatory = $true)]
    [string]$OwnerBase64,
    [Parameter(Mandatory = $true)]
    [string]$LocationBase64
)

$ErrorActionPreference = 'Stop'
$ServerIP = '192.168.5.246'
$MsiPath = '\\192.168.5.5\软件安装包\常用软件\运维软件\zabbix_agent2-8.0.0-windows-amd64-openssl.msi'
$ProgramFilesCandidates = @(
    (Join-Path ${env:ProgramFiles} 'Zabbix Agent 2'),
    (Join-Path ${env:ProgramFiles(x86)} 'Zabbix Agent 2'),
    'C:\Program Files\Zabbix Agent 2',
    'C:\Program Files (x86)\Zabbix Agent 2'
) | Select-Object -Unique
$AgentDir = $null
$AgentExe = $null
$Conf = $null
$ServiceName = 'Zabbix Agent 2'

try {
    $MacAddress = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($MacAddressBase64)).Trim().ToUpperInvariant()
    $Owner = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($OwnerBase64)).Trim()
    $Location = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($LocationBase64)).Trim()
    if ($MacAddress -notmatch '^[0-9A-F]{12}$') { throw 'MAC 地址格式无效。' }
    if ([string]::IsNullOrWhiteSpace($Owner)) { throw '使用人不能为空。' }
    if ($Owner.Length -gt 255) { throw '使用人长度不能超过 255 个字符。' }
    if ($Location.Length -gt 255) { throw '位置长度不能超过 255 个字符。' }

    Write-Host '=== Zabbix Agent 2 安装开始 ===' -ForegroundColor Cyan
    Write-Host "[i] Hostname: $MacAddress"
    Write-Host "[i] 使用人: $Owner"
    Write-Host "[i] 位置: $Location"
    Write-Host "[i] 服务端: $ServerIP"
    Write-Host "[i] 安装包: $MsiPath"

    if (-not (Test-Path -LiteralPath $MsiPath)) {
        throw "无法访问安装包，请确认当前用户有共享读取权限: $MsiPath"
    }

    $msiArgs = @('/i', "`"$MsiPath`"", '/qn', '/norestart', "SERVER=$ServerIP", "SERVERACTIVE=$ServerIP", "HOSTNAME=$MacAddress", 'LISTENPORT=10050')
    Write-Host '[i] 正在安装或更新 Zabbix Agent 2...'
    $process = Start-Process -FilePath 'msiexec.exe' -ArgumentList ($msiArgs -join ' ') -Wait -PassThru
    if ($process.ExitCode -notin @(0, 1641, 3010)) { throw "MSI 安装失败，返回码: $($process.ExitCode)" }

    $AgentDir = $ProgramFilesCandidates | Where-Object { Test-Path -LiteralPath (Join-Path $_ 'zabbix_agent2.exe') } | Select-Object -First 1
    if (-not $AgentDir) { throw 'MSI 已完成，但在 Program Files 目录中找不到 zabbix_agent2.exe。' }
    $AgentExe = Join-Path $AgentDir 'zabbix_agent2.exe'
    $Conf = Join-Path $AgentDir 'zabbix_agent2.conf'

    if (-not (Test-Path -LiteralPath $Conf)) {
        $confFileCandidate = Get-ChildItem -Path $AgentDir -Filter 'zabbix_agent2.conf' -File -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($confFileCandidate) { $Conf = $confFileCandidate.FullName }
    }
    if (-not (Test-Path -LiteralPath $Conf)) {
        $confFileCandidate = Get-ChildItem -Path (Split-Path $AgentDir -Parent) -Filter 'zabbix_agent2.conf' -File -Recurse -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($confFileCandidate) { $Conf = $confFileCandidate.FullName }
    }
    if (-not (Test-Path -LiteralPath $Conf)) {
        if (-not (Test-Path -LiteralPath $AgentDir)) { New-Item -ItemType Directory -Path $AgentDir -Force | Out-Null }
        New-Item -ItemType File -Path $Conf -Force | Out-Null
        Write-Host "[i] MSI 未创建配置文件，已新建: $Conf" -ForegroundColor Yellow
    }

    $ownerDir = Join-Path ${env:ProgramData} 'HW-info'
    if (-not (Test-Path -LiteralPath $ownerDir)) { New-Item -ItemType Directory -Path $ownerDir -Force | Out-Null }
    $ownerFile = Join-Path $ownerDir 'owner.txt'
    [IO.File]::WriteAllText($ownerFile, $Owner, (New-Object Text.UTF8Encoding($false)))
    $locationFile = Join-Path $ownerDir 'location.txt'
    [IO.File]::WriteAllText($locationFile, $Location, (New-Object Text.UTF8Encoding($false)))

    $logFile = Join-Path $AgentDir 'zabbix_agent2.log'
    $ownerCommand = '[Console]::OutputEncoding=[Text.Encoding]::UTF8; ' +
        '(Get-Content -LiteralPath ''C:\ProgramData\HW-info\owner.txt'' -Raw -Encoding UTF8).TrimEnd()'
    $locationCommand = '[Console]::OutputEncoding=[Text.Encoding]::UTF8; ' +
        '(Get-Content -LiteralPath ''C:\ProgramData\HW-info\location.txt'' -Raw -Encoding UTF8).TrimEnd()'
    $lines = @(
        "LogType=file",
        "LogFile=$logFile",
        'LogFileSize=10',
        "Server=$ServerIP",
        "ServerActive=$ServerIP",
        "Hostname=$MacAddress",
        "HostMetadata=HWINFO;MAC=$MacAddress;OWNER=$Owner",
        'ListenPort=10050',
        "UserParameter=hw.owner,powershell.exe -NoProfile -ExecutionPolicy Bypass -Command `"$ownerCommand`"",
        "UserParameter=hw.location,powershell.exe -NoProfile -ExecutionPolicy Bypass -Command `"$locationCommand`""
    )
    [IO.File]::WriteAllLines($Conf, $lines, (New-Object Text.UTF8Encoding($false)))
    Write-Host "[i] 配置已重写: $Conf" -ForegroundColor Green

    Write-Host '[i] 注册 Zabbix Agent 2 服务...'
    $service = Get-Service -Name $ServiceName -ErrorAction SilentlyContinue
    if ($service) {
        if ($service.Status -ne 'Stopped') { Stop-Service -Name $ServiceName -Force -ErrorAction SilentlyContinue }
        & $AgentExe --uninstall -c $Conf 2>&1 | Out-Null
    } else {
        Write-Host '[i] 未发现旧服务，跳过卸载。'
    }
    $eventLogKey = 'HKLM:\SYSTEM\CurrentControlSet\Services\EventLog\Application\Zabbix Agent 2'
    if (Test-Path -LiteralPath $eventLogKey) {
        Remove-Item -LiteralPath $eventLogKey -Recurse -Force
        Write-Host '[i] 已清理残留的 Windows 事件日志注册项。'
    }
    & $AgentExe --install -c $Conf 2>&1 | ForEach-Object { Write-Host $_ }
    if ($LASTEXITCODE -ne 0) { throw "Zabbix Agent 2 服务注册失败，返回码: $LASTEXITCODE" }

    Start-Service -Name $ServiceName -ErrorAction Stop
    $service = Get-Service -Name $ServiceName -ErrorAction Stop
    Write-Host "[i] 服务状态: $($service.Status)"
    if ($service.Status -ne 'Running') { throw "Zabbix Agent 2 服务启动失败，当前状态: $($service.Status)" }
    Write-Host '安装完成。' -ForegroundColor Cyan
} catch {
    Write-Host "[X] 安装失败: $($_.Exception.Message)" -ForegroundColor Red
    if ($_.Exception.Message -match 'MSI 安装失败，返回码: (\d+)') { Write-Host "[i] MSI 日志建议: msiexec /i `"$MsiPath`" /L*v `"$env:TEMP\zabbix-agent2-install.log`"" -ForegroundColor Yellow }
    $script:InstallFailed = $true
} finally {
    Write-Host ''
    if ($script:InstallFailed) { Read-Host '安装失败，按回车关闭此窗口' | Out-Null; exit 1 }
    Read-Host '安装流程结束，按回车关闭此窗口' | Out-Null
}
