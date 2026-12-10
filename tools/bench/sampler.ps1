param(
    [Parameter(Mandatory = $false)]
    [string]$Package = "com.rockhead07.eutopos.capture",

    [Parameter(Mandatory = $true)]
    [string]$Out,

    [Parameter(Mandatory = $false)]
    [double]$IntervalS = 2.0,

    [Parameter(Mandatory = $false)]
    [double]$DurationS = 0.0,

    [Parameter(Mandatory = $false)]
    [string]$Serial = ""
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

# Jalankan perintah adb dengan batas waktu agar sampler tidak macet bila koneksi putus.
function Invoke-Adb {
    param(
        [string[]]$AdbArgs,
        [int]$TimeoutMs = 6000,
        [switch]$NoSerial
    )
    $allArgs = @()
    if (-not $NoSerial -and -not [string]::IsNullOrWhiteSpace($Serial)) {
        $allArgs += @("-s", $Serial)
    }
    $allArgs += $AdbArgs

    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = "adb"
    $psi.Arguments = ($allArgs | ForEach-Object {
        if ($_ -match '[\s"]') { '"' + ($_ -replace '"', '\"') + '"' } else { $_ }
    }) -join " "
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.CreateNoWindow = $true

    $proc = New-Object System.Diagnostics.Process
    $proc.StartInfo = $psi
    try {
        [void]$proc.Start()
        $stdoutTask = $proc.StandardOutput.ReadToEndAsync()
        $stderrTask = $proc.StandardError.ReadToEndAsync()
        if (-not $proc.WaitForExit($TimeoutMs)) {
            try { $proc.Kill() } catch {}
            return @{ Ok = $false; Output = ""; Error = "timeout" }
        }
        $stdout = $stdoutTask.GetAwaiter().GetResult()
        $stderr = $stderrTask.GetAwaiter().GetResult()
        return @{ Ok = ($proc.ExitCode -eq 0); Output = $stdout; Error = $stderr }
    }
    catch {
        return @{ Ok = $false; Output = ""; Error = $_.Exception.Message }
    }
    finally {
        $proc.Dispose()
    }
}

# Pilih layer SurfaceFlinger Unity untuk paket target (utamakan layer BLAST di Android 12+).
function Find-UnityLayer {
    param([string]$ListOutput, [string]$Pkg)
    if ([string]::IsNullOrWhiteSpace($ListOutput)) { return $null }
    $escaped = [regex]::Escape($Pkg)
    $lines = @($ListOutput -split "`r?`n" | ForEach-Object { $_.Trim() } | Where-Object { $_ -ne "" })
    $blast = $lines | Where-Object { $_ -match "SurfaceView" -and $_ -match "BLAST" -and $_ -match $escaped -and $_ -notmatch "Background for" } | Select-Object -First 1
    if ($blast) { return $blast }
    $sv = $lines | Where-Object { $_ -match "SurfaceView" -and $_ -match $escaped -and $_ -notmatch "Background for" } | Select-Object -First 1
    if ($sv) { return $sv }
    $fallback = $lines | Where-Object {
        $_ -match $escaped -and $_ -notmatch "InputSink|ActivityRecord|Task=|WindowToken|leash"
    } | Select-Object -First 1
    return $fallback
}

# Hitung jeda frame (ms) dari keluaran dumpsys SurfaceFlinger --latency.
function Parse-SurfaceFlingerLatency {
    param([string]$Raw, [ref]$LastPresentNs)
    $empty = @{ Frames = 0; P50 = ""; P95 = ""; Max = ""; Stalls100 = 0 }
    if ([string]::IsNullOrWhiteSpace($Raw)) { return $empty }

    # Paksa array agar keluaran 1 baris tidak memicu galat StrictMode di PowerShell 5.1.
    $lines = @($Raw -split "`r?`n" | ForEach-Object { $_.Trim() } | Where-Object { $_ -ne "" })
    if ($lines.Count -lt 2) { return $empty }

    $presents = New-Object System.Collections.Generic.List[long]
    for ($i = 1; $i -lt $lines.Count; $i++) {
        $parts = $lines[$i] -split "\s+"
        if ($parts.Count -lt 3) { continue }
        [long]$tActual = 0
        if (-not [long]::TryParse($parts[1], [ref]$tActual)) { continue }
        if ($tActual -le 0 -or $tActual -eq [long]::MaxValue) { continue }
        $presents.Add($tActual)
    }
    if ($presents.Count -eq 0) { return $empty }

    $presents.Sort()
    $deltas = New-Object System.Collections.Generic.List[double]
    # Hitung batas lintas poll hanya bila ring buffer 127 frame belum melingkar melewati sampel terakhir.
    $prev = if ($LastPresentNs.Value -gt 0 -and $presents[0] -le $LastPresentNs.Value) { $LastPresentNs.Value } else { 0 }
    $stalls = 0
    foreach ($ts in $presents) {
        if ($ts -le $LastPresentNs.Value) { continue }
        if ($prev -gt 0 -and $ts -gt $prev) {
            $dtMs = ($ts - $prev) / 1000000.0
            # Abaikan jeda > 10 detik (misal aplikasi baru dibuka atau pause lama).
            if ($dtMs -gt 0 -and $dtMs -lt 10000.0) {
                $deltas.Add($dtMs)
                if ($dtMs -gt 100.0) { $stalls++ }
            }
        }
        $prev = $ts
    }
    $newest = $presents[$presents.Count - 1]
    if ($newest -gt $LastPresentNs.Value) { $LastPresentNs.Value = $newest }

    if ($deltas.Count -eq 0) { return $empty }
    $deltas.Sort()
    $n = $deltas.Count
    $p50 = $deltas[[int][Math]::Ceiling($n * 0.50) - 1]
    $p95 = $deltas[[int][Math]::Ceiling($n * 0.95) - 1]
    $max = $deltas[$n - 1]
    return @{
        Frames    = $n
        P50       = [Math]::Round($p50, 3).ToString([System.Globalization.CultureInfo]::InvariantCulture)
        P95       = [Math]::Round($p95, 3).ToString([System.Globalization.CultureInfo]::InvariantCulture)
        Max       = [Math]::Round($max, 3).ToString([System.Globalization.CultureInfo]::InvariantCulture)
        Stalls100 = $stalls
    }
}

function Parse-Thermal {
    param([string]$Raw)
    $result = @{
        Status = ""
        CpuC   = ""
        GpuC   = ""
        SkinC  = ""
        BattC  = ""
        NpuC   = ""
    }
    if ([string]::IsNullOrWhiteSpace($Raw)) { return $result }
    if ($Raw -match "Thermal Status:\s*(-?\d+)") {
        $result.Status = $Matches[1]
    }

    # Prioritaskan bagian "Current temperatures from HAL:" bila tersedia.
    $section = $Raw
    $halIdx = $Raw.IndexOf("Current temperatures from HAL:")
    if ($halIdx -ge 0) {
        $section = $Raw.Substring($halIdx)
        $nextIdx = $section.IndexOf("Current cooling devices")
        if ($nextIdx -gt 0) { $section = $section.Substring(0, $nextIdx) }
    }

    $rx = [regex]"Temperature\{mValue=([-\d\.]+),\s*mType=(\d+),\s*mName=([^,]+),"
    foreach ($m in $rx.Matches($section)) {
        $val = $m.Groups[1].Value
        $type = $m.Groups[2].Value
        $name = $m.Groups[3].Value.ToUpperInvariant()
        if ($type -eq "0" -or $name -eq "CPU") { if ($result.CpuC -eq "") { $result.CpuC = $val } }
        elseif ($type -eq "1" -or $name -eq "GPU") { if ($result.GpuC -eq "") { $result.GpuC = $val } }
        elseif ($type -eq "2" -or $name -eq "BATTERY") { if ($result.BattC -eq "") { $result.BattC = $val } }
        elseif ($type -eq "3" -or $name -eq "SKIN") { if ($result.SkinC -eq "") { $result.SkinC = $val } }
        elseif ($type -eq "9" -or $name -eq "NPU") { if ($result.NpuC -eq "") { $result.NpuC = $val } }
    }
    return $result
}

function Parse-CpuClusters {
    param([string]$Raw)
    $clusters = New-Object System.Collections.Generic.List[string]
    if ([string]::IsNullOrWhiteSpace($Raw)) { return "" }
    $currentName = ""
    foreach ($line in ($Raw -split "`r?`n")) {
        $t = $line.Trim()
        if ($t -match "^==>\s*/sys/devices/system/cpu/(?:cpufreq/(policy\d+)|(cpu\d+)/cpufreq)/scaling_cur_freq\s*<==$") {
            $currentName = if ($Matches[1]) { $Matches[1] } else { $Matches[2] }
        }
        elseif ($currentName -ne "" -and $t -match "^(\d+)$") {
            $khz = [double]$Matches[1]
            $mhz = [Math]::Round($khz / 1000.0, 1).ToString([System.Globalization.CultureInfo]::InvariantCulture)
            $clusters.Add("${currentName}=$mhz")
            $currentName = ""
        }
    }
    return ($clusters -join ";")
}

# Pastikan server adb aktif sebelum mulai loop pengambilan sampel.
[void](Invoke-Adb -AdbArgs @("start-server") -TimeoutMs 15000 -NoSerial)

# Siapkan folder keluaran dan tulis header CSV.
$outFull = [System.IO.Path]::GetFullPath($Out)
$outDir = Split-Path -Parent $outFull
if (-not [string]::IsNullOrWhiteSpace($outDir)) {
    New-Item -ItemType Directory -Force -Path $outDir | Out-Null
}
$header = "t_s,thermal_status,temp_cpu_c,temp_gpu_c,temp_skin_c,temp_battery_c,temp_npu_c,cpu_cluster_mhz,sf_layer,sf_frames,sf_gap_p50_ms,sf_gap_p95_ms,sf_gap_max_ms,sf_stall_100ms,adb_ok"
[System.IO.File]::WriteAllText($outFull, $header + "`r`n", (New-Object System.Text.UTF8Encoding($false)))

# Satu baris perintah shell agar aman dari masalah newline di argumen Windows.
$probeScript = "echo ===THERMAL===; dumpsys thermalservice; echo ===CPUFREQ===; head -n 1 /sys/devices/system/cpu/cpufreq/policy*/scaling_cur_freq 2>/dev/null || head -n 1 /sys/devices/system/cpu/cpu[0-9]*/cpufreq/scaling_cur_freq 2>/dev/null; echo ===SFLIST===; dumpsys SurfaceFlinger --list"

$sw = [System.Diagnostics.Stopwatch]::StartNew()
[long]$lastPresentNs = 0
$lastLayer = ""
$sampleCount = 0

Write-Host "Sampler started: package=$Package interval=${IntervalS}s out=$outFull (Ctrl+C to stop)"

while ($true) {
    $tickStart = $sw.Elapsed.TotalSeconds
    if ($DurationS -gt 0 -and $tickStart -ge $DurationS) { break }

    $tStr = [Math]::Round($tickStart, 2).ToString([System.Globalization.CultureInfo]::InvariantCulture)
    $res = Invoke-Adb -AdbArgs @("shell", $probeScript) -TimeoutMs 6000

    if (-not $res.Ok -or [string]::IsNullOrWhiteSpace($res.Output) -or $res.Output.IndexOf("===THERMAL===") -lt 0) {
        $row = "$tStr,,,,,,,,,,,,,,0"
        [System.IO.File]::AppendAllText($outFull, $row + "`r`n", (New-Object System.Text.UTF8Encoding($false)))
        Write-Host "[$tStr s] adb_ok=0 ($($res.Error.Trim()))"
        $lastLayer = ""
        $lastPresentNs = 0
        if ($Serial -match "^\d+\.\d+\.\d+\.\d+:\d+$") {
            [void](Invoke-Adb -AdbArgs @("connect", $Serial) -TimeoutMs 3000 -NoSerial)
        }
    }
    else {
        $outText = $res.Output
        $iTherm = $outText.IndexOf("===THERMAL===")
        $iCpu = $outText.IndexOf("===CPUFREQ===")
        $iSf = $outText.IndexOf("===SFLIST===")

        $thermRaw = if ($iCpu -gt $iTherm) { $outText.Substring($iTherm + 13, $iCpu - ($iTherm + 13)) } else { "" }
        $cpuRaw = if ($iSf -gt $iCpu -and $iCpu -ge 0) { $outText.Substring($iCpu + 13, $iSf - ($iCpu + 13)) } else { "" }
        $sfListRaw = if ($iSf -ge 0) { $outText.Substring($iSf + 12) } else { "" }

        $therm = Parse-Thermal -Raw $thermRaw
        $cpuStr = Parse-CpuClusters -Raw $cpuRaw
        $layer = Find-UnityLayer -ListOutput $sfListRaw -Pkg $Package

        $sf = @{ Frames = 0; P50 = ""; P95 = ""; Max = ""; Stalls100 = 0 }
        $layerSafe = ""
        if (-not [string]::IsNullOrWhiteSpace($layer)) {
            if ($layer -ne $lastLayer) {
                $lastLayer = $layer
                $lastPresentNs = 0
            }
            $layerSafe = $layer -replace '[,"]', ''
            $latRes = Invoke-Adb -AdbArgs @("shell", "dumpsys SurfaceFlinger --latency '$layer'") -TimeoutMs 4000
            if ($latRes.Ok) {
                $sf = Parse-SurfaceFlingerLatency -Raw $latRes.Output -LastPresentNs ([ref]$lastPresentNs)
            }
        }
        else {
            $lastLayer = ""
            $lastPresentNs = 0
        }

        $row = "$tStr,$($therm.Status),$($therm.CpuC),$($therm.GpuC),$($therm.SkinC),$($therm.BattC),$($therm.NpuC),$cpuStr,$layerSafe,$($sf.Frames),$($sf.P50),$($sf.P95),$($sf.Max),$($sf.Stalls100),1"
        [System.IO.File]::AppendAllText($outFull, $row + "`r`n", (New-Object System.Text.UTF8Encoding($false)))
        $sampleCount++
        if ($sampleCount -eq 1 -or ($sampleCount % 15 -eq 0)) {
            Write-Host "[$tStr s] adb_ok=1 thermal=$($therm.Status) skin=$($therm.SkinC)C cpu=$($cpuStr) sf_max=$($sf.Max)ms"
        }
    }

    $nextTarget = $tickStart + $IntervalS
    $sleepMs = [int](($nextTarget - $sw.Elapsed.TotalSeconds) * 1000)
    if ($DurationS -gt 0) {
        $remMs = [int](($DurationS - $sw.Elapsed.TotalSeconds) * 1000)
        if ($remMs -le 0) { break }
        if ($sleepMs -gt $remMs) { $sleepMs = $remMs }
    }
    if ($sleepMs -gt 50) { Start-Sleep -Milliseconds $sleepMs }
}

Write-Host "Sampler finished: $sampleCount ok samples written to $outFull"
