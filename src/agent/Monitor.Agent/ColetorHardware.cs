using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace Monitor.Agent;

public record LeituraHardware(
    double CpuPercentual,
    double? GpuPercentual,
    string? GpuNome,
    double RamPercentual,
    double RamUsadaMb,
    double RamTotalMb,
    double DiscoPercentual,
    double DiscoUsadoGb,
    double DiscoTotalGb,
    string Hostname,
    string SistemaOperacional);

/// <summary>
/// Coleta CPU, GPU, RAM e Disco nativamente no Windows 10/11 sem depender de scripts externos.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class ColetorHardware : IDisposable
{
    private ulong _ultimoIdle;
    private ulong _ultimoKernel;
    private ulong _ultimoUser;
    private readonly string? _gpuNome;
    private readonly string _sistemaOperacional;
    private readonly List<PerformanceCounter> _contadoresGpu = [];

    public ColetorHardware()
    {
        // Inicializa a primeira amostra de CPU (GetSystemTimes precisa de delta entre duas leituras)
        GetSystemTimes(out var idle, out var kernel, out var user);
        _ultimoIdle = ToUInt64(idle);
        _ultimoKernel = ToUInt64(kernel);
        _ultimoUser = ToUInt64(user);

        _gpuNome = DetectarNomeGpu();
        _sistemaOperacional = DetectarSistemaOperacional();
        InicializarContadoresGpu();
    }

    public LeituraHardware Coletar()
    {
        var cpu = ColetarCpu();
        var gpu = ColetarGpu();
        var (ramPct, ramUsadaMb, ramTotalMb) = ColetarRam();
        var (discoPct, discoUsadoGb, discoTotalGb) = ColetarDisco();

        return new LeituraHardware(
            cpu,
            gpu,
            _gpuNome,
            ramPct,
            ramUsadaMb,
            ramTotalMb,
            discoPct,
            discoUsadoGb,
            discoTotalGb,
            Environment.MachineName,
            _sistemaOperacional);
    }

    /// <summary>
    /// Mede uso real de CPU usando kernel32!GetSystemTimes (independente de idioma do Windows).
    /// </summary>
    private double ColetarCpu()
    {
        if (!GetSystemTimes(out var idleFt, out var kernelFt, out var userFt))
            return 0.0;

        var idle = ToUInt64(idleFt);
        var kernel = ToUInt64(kernelFt);
        var user = ToUInt64(userFt);

        var diffIdle = idle - _ultimoIdle;
        var diffKernel = kernel - _ultimoKernel;
        var diffUser = user - _ultimoUser;

        _ultimoIdle = idle;
        _ultimoKernel = kernel;
        _ultimoUser = user;

        var total = diffKernel + diffUser;
        if (total == 0) return 0.0;

        var uso = (total - diffIdle) * 100.0 / total;
        return Math.Round(Math.Clamp(uso, 0, 100), 1);
    }

    /// <summary>
    /// Mede utilização 3D da GPU via contadores nativos WDDM 2.0 (NVIDIA, AMD e Intel)
    /// com fallback para nvidia-smi caso disponível.
    /// </summary>
    private double? ColetarGpu()
    {
        // 1) Tenta nvidia-smi se instalado (mais rápido e direto em GPUs NVIDIA)
        var nvidia = TentarNvidiaSmi();
        if (nvidia.HasValue) return nvidia.Value;

        // 2) Contadores nativos Windows 10/11 ("GPU Engine" -> engtype_3D)
        if (_contadoresGpu.Count == 0)
            InicializarContadoresGpu();

        if (_contadoresGpu.Count == 0) return null;

        try
        {
            double soma = 0;
            foreach (var c in _contadoresGpu)
            {
                try { soma += c.NextValue(); }
                catch { /* instância encerrada desde o último ciclo */ }
            }
            return Math.Round(Math.Clamp(soma, 0, 100), 1);
        }
        catch
        {
            LimparContadoresGpu();
            return null;
        }
    }

    private void InicializarContadoresGpu()
    {
        try
        {
            if (!PerformanceCounterCategory.Exists("GPU Engine")) return;

            var categoria = new PerformanceCounterCategory("GPU Engine");
            var instancias = categoria.GetInstanceNames()
                .Where(n => n.Contains("engtype_3D", StringComparison.OrdinalIgnoreCase))
                .Take(40);

            foreach (var inst in instancias)
            {
                try
                {
                    var counter = new PerformanceCounter("GPU Engine", "Utilization Percentage", inst, true);
                    _ = counter.NextValue(); // aquece a primeira amostra
                    _contadoresGpu.Add(counter);
                }
                catch { }
            }
        }
        catch
        {
            // Ambiente sem GPU dedicada ou sem permissão aos contadores
        }
    }

    private static double? TentarNvidiaSmi()
    {
        try
        {
            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = "nvidia-smi",
                Arguments = "--query-gpu=utilization.gpu --format=csv,noheader,nounits",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            });

            if (proc is null) return null;
            if (!proc.WaitForExit(1200) || proc.ExitCode != 0) return null;

            var linha = proc.StandardOutput.ReadLine()?.Trim();
            if (double.TryParse(linha, System.Globalization.CultureInfo.InvariantCulture, out var pct))
                return Math.Round(Math.Clamp(pct, 0, 100), 1);
        }
        catch { }
        return null;
    }

    private static (double Pct, double UsadaMb, double TotalMb) ColetarRam()
    {
        var mem = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        if (!GlobalMemoryStatusEx(ref mem) || mem.ullTotalPhys == 0)
            return (0, 0, 0);

        var totalMb = mem.ullTotalPhys / (1024.0 * 1024.0);
        var livreMb = mem.ullAvailPhys / (1024.0 * 1024.0);
        var usadaMb = Math.Max(0, totalMb - livreMb);
        var pct = (usadaMb / totalMb) * 100.0;

        return (Math.Round(pct, 1), Math.Round(usadaMb, 1), Math.Round(totalMb, 1));
    }

    private static (double Pct, double UsadoGb, double TotalGb) ColetarDisco()
    {
        try
        {
            var raiz = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
            var drive = new DriveInfo(raiz);
            if (!drive.IsReady || drive.TotalSize == 0) return (0, 0, 0);

            var totalGb = drive.TotalSize / (1024.0 * 1024.0 * 1024.0);
            var usadoGb = (drive.TotalSize - drive.AvailableFreeSpace) / (1024.0 * 1024.0 * 1024.0);
            var pct = (usadoGb / totalGb) * 100.0;

            return (Math.Round(pct, 1), Math.Round(usadoGb, 2), Math.Round(totalGb, 2));
        }
        catch
        {
            return (0, 0, 0);
        }
    }

    private static string? DetectarNomeGpu()
    {
        try
        {
            using var chave = Registry.LocalMachine.OpenSubKey(
                @"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            if (chave is null) return null;

            foreach (var subNome in chave.GetSubKeyNames().Where(n => n.Length == 4 && char.IsDigit(n[0])))
            {
                using var sub = chave.OpenSubKey(subNome);
                var desc = sub?.GetValue("DriverDesc")?.ToString();
                if (!string.IsNullOrWhiteSpace(desc) && !desc.Contains("Basic Display", StringComparison.OrdinalIgnoreCase))
                    return desc.Trim();
            }
        }
        catch { }
        return null;
    }

    private static string DetectarSistemaOperacional()
    {
        try
        {
            using var chave = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            var produto = chave?.GetValue("ProductName")?.ToString();
            var build = chave?.GetValue("CurrentBuildNumber")?.ToString();
            if (!string.IsNullOrWhiteSpace(produto))
            {
                // Windows 11 tem build >= 22000 mesmo quando o registro mantém "Windows 10"
                if (int.TryParse(build, out var b) && b >= 22000)
                    produto = produto.Replace("Windows 10", "Windows 11", StringComparison.OrdinalIgnoreCase);
                return produto.Trim();
            }
        }
        catch { }
        return RuntimeInformation.OSDescription;
    }

    private void LimparContadoresGpu()
    {
        foreach (var c in _contadoresGpu) c.Dispose();
        _contadoresGpu.Clear();
    }

    public void Dispose() => LimparContadoresGpu();

    private static ulong ToUInt64(FILETIME ft) => ((ulong)ft.dwHighDateTime << 32) | ft.dwLowDateTime;

    [StructLayout(LayoutKind.Sequential)]
    private struct FILETIME
    {
        public uint dwLowDateTime;
        public uint dwHighDateTime;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct MEMORYSTATUSEX
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemTimes(out FILETIME lpIdleTime, out FILETIME lpKernelTime, out FILETIME lpUserTime);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);
}
