using System.Diagnostics;
using System.Net.Http.Json;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text.Json;

namespace Monitor.Agent;

/// <summary>
/// Executável único (Monitor.Agent.exe) para ser instalado no servidor/PC do cliente.
/// - Só funciona se o servidor estiver previamente cadastrado no Monitor (valida X-Agent-Token no handshake).
/// - Monitora simultaneamente status/latência de rede + CPU, GPU, RAM e Disco.
/// - Ao ser encerrado (Ctrl+C, botão X da janela ou desligamento do Windows), notifica imediatamente
///   a API (POST /api/agente/desconectar) marcando o servidor como OFFLINE na hora.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class Program
{
    private static readonly CancellationTokenSource Cts = new();
    private static int _desconectou;
    private static HttpClient? _http;
    private static string _apiUrl = string.Empty;

    // Mantém referência estática para impedir o GC de coletar o callback Win32
    private static ConsoleCtrlDelegate? _handlerConsoleWin32;

    private static async Task<int> Main(string[] args)
    {
        Console.Title = "Monitor Agent — Telemetria & Status";
        Console.WriteLine("======================================================");
        Console.WriteLine("  PROJETO MONITOR · AGENTE EXECUTÁVEL (CPU/GPU/RAM)");
        Console.WriteLine("======================================================\n");

        var config = AgenteConfig.CarregarOuSolicitar(args);
        if (string.IsNullOrWhiteSpace(config.ApiUrl) || string.IsNullOrWhiteSpace(config.Token))
        {
            EscreverCor("[ERRO] ApiUrl e Token são obrigatórios.", ConsoleColor.Red);
            AguardarSeInterativo();
            return 1;
        }

        _apiUrl = config.ApiUrl;
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        _http.DefaultRequestHeaders.Add("X-Agent-Token", config.Token);
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("Monitor.Agent/1.0");

        // 1) Handshake obrigatório: verifica se o servidor está cadastrado no Monitor
        Console.WriteLine($"Conectando ao Monitor em {_apiUrl}...");
        var conexao = await ConectarNaApiAsync();
        if (conexao is null)
        {
            AguardarSeInterativo();
            return 2;
        }

        EscreverCor(
            $"[ONLINE] Conectado ao servidor '{conexao.NomeServico}' (ID #{conexao.ServicoId})!",
            ConsoleColor.Green);

        // Registra interceptadores para Ctrl+C, fechamento pelo botão 'X' da janela e shutdown do Windows
        RegistrarEncerramentoGracioso();

        using var coletor = new ColetorHardware();
        var intervalo = Math.Clamp(config.IntervaloSegundos, 5, 300);

        Console.WriteLine($"Enviando CPU, GPU, RAM, Disco e Latência a cada {intervalo}s.");
        Console.WriteLine("Feche esta janela ou pressione Ctrl+C para encerrar (marcará OFFLINE no Dashboard).\n");

        // Pequena pausa para primeira amostra delta de CPU/GPU estabilizar
        await Task.Delay(1000, Cts.Token).ContinueWith(_ => { });

        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(intervalo));
            do
            {
                await ExecutarCicloAsync(coletor, Cts.Token);
            }
            while (await timer.WaitForNextTickAsync(Cts.Token));
        }
        catch (OperationCanceledException)
        {
            // Encerramento solicitado pelo usuário
        }
        finally
        {
            NotificarDesconexaoSincrona();
            _http.Dispose();
        }

        return 0;
    }

    private static async Task<ConectarResposta?> ConectarNaApiAsync()
    {
        try
        {
            using var resp = await _http!.PostAsync($"{_apiUrl}/api/agente/conectar", content: null);
            if (resp.StatusCode == System.Net.HttpStatusCode.Unauthorized)
            {
                EscreverCor(
                    "[BLOQUEADO] Servidor não cadastrado ou Token inválido (401).\n" +
                    "Cadastre este servidor no Dashboard do Monitor e atualize o arquivo agente.json.",
                    ConsoleColor.Red);
                return null;
            }

            if (!resp.IsSuccessStatusCode)
            {
                EscreverCor($"[ERRO] A API retornou HTTP {(int)resp.StatusCode}.", ConsoleColor.Red);
                return null;
            }

            return await resp.Content.ReadFromJsonAsync<ConectarResposta>(
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch (Exception ex)
        {
            EscreverCor($"[ERRO] Não foi possível alcançar {_apiUrl}: {ex.Message}", ConsoleColor.Red);
            return null;
        }
    }

    private static async Task ExecutarCicloAsync(ColetorHardware coletor, CancellationToken ct)
    {
        try
        {
            // Mede latência de rede até a API
            var latenciaMs = await MedirLatenciaRedeAsync(ct);

            // Coleta CPU, GPU, RAM e Disco
            var h = coletor.Coletar();

            var payload = new
            {
                cpuPercentual = h.CpuPercentual,
                gpuPercentual = h.GpuPercentual,
                gpuNome = h.GpuNome,
                ramPercentual = h.RamPercentual,
                discoPercentual = h.DiscoPercentual,
                ramUsadaMb = h.RamUsadaMb,
                ramTotalMb = h.RamTotalMb,
                discoUsadoGb = h.DiscoUsadoGb,
                discoTotalGb = h.DiscoTotalGb,
                latenciaRedeMs = latenciaMs,
                hostname = h.Hostname,
                sistemaOperacional = h.SistemaOperacional
            };

            using var resp = await _http!.PostAsJsonAsync($"{_apiUrl}/api/metricas", payload, ct);
            var hora = DateTime.Now.ToString("HH:mm:ss");
            var gpuTxt = h.GpuPercentual.HasValue ? $"{h.GpuPercentual:0.0}%" : "N/D";
            var latTxt = latenciaMs.HasValue ? $"{latenciaMs}ms" : "--";

            if (resp.IsSuccessStatusCode)
            {
                Console.WriteLine(
                    $"[{hora}] ONLINE ({latTxt}) | CPU={h.CpuPercentual:0.0}% | GPU={gpuTxt} | RAM={h.RamPercentual:0.0}% | Disco={h.DiscoPercentual:0.0}%");
            }
            else
            {
                EscreverCor($"[{hora}] Falha ao enviar métricas: HTTP {(int)resp.StatusCode}", ConsoleColor.Yellow);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            EscreverCor($"[{DateTime.Now:HH:mm:ss}] Sem conexão com o Monitor: {ex.Message}", ConsoleColor.Yellow);
        }
    }

    private static async Task<int?> MedirLatenciaRedeAsync(CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            using var r = await _http!.GetAsync($"{_apiUrl}/health", ct);
            sw.Stop();
            return r.IsSuccessStatusCode ? (int)sw.ElapsedMilliseconds : null;
        }
        catch
        {
            return null;
        }
    }

    private static void RegistrarEncerramentoGracioso()
    {
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            Cts.Cancel();
        };

        AppDomain.CurrentDomain.ProcessExit += (_, _) => NotificarDesconexaoSincrona();

        // Captura clique no 'X' da janela do console e desligamento do Windows
        _handlerConsoleWin32 = evento =>
        {
            Cts.Cancel();
            NotificarDesconexaoSincrona();
            return false; // permite ao Windows concluir o fechamento logo após notificar a API
        };
        SetConsoleCtrlHandler(_handlerConsoleWin32, true);
    }

    private static void NotificarDesconexaoSincrona()
    {
        if (Interlocked.Exchange(ref _desconectou, 1) == 1) return;
        if (_http is null || string.IsNullOrWhiteSpace(_apiUrl)) return;

        try
        {
            EscreverCor("\n[ENCERRANDO] Avisando o Monitor -> marcando servidor como OFFLINE...", ConsoleColor.Yellow);
            using var timeoutCts = new CancellationTokenSource(TimeSpan.FromMilliseconds(2500));
            using var req = new HttpRequestMessage(HttpMethod.Post, $"{_apiUrl}/api/agente/desconectar");
            _http.Send(req, timeoutCts.Token);
            EscreverCor("[OFFLINE] Desconexão confirmada no Dashboard.", ConsoleColor.DarkGray);
        }
        catch
        {
            // Se a API estiver indisponível, o timeout de heartbeat do worker marcará OFFLINE automaticamente.
        }
    }

    private static void EscreverCor(string texto, ConsoleColor cor)
    {
        Console.ForegroundColor = cor;
        Console.WriteLine(texto);
        Console.ResetColor();
    }

    private static void AguardarSeInterativo()
    {
        if (!Console.IsInputRedirected)
        {
            Console.WriteLine("\nPressione ENTER para sair...");
            Console.ReadLine();
        }
    }

    private record ConectarResposta(int ServicoId, string NomeServico, int IntervaloSegundos);

    private delegate bool ConsoleCtrlDelegate(int ctrlType);

    [DllImport("kernel32.dll")]
    private static extern bool SetConsoleCtrlHandler(ConsoleCtrlDelegate handler, bool add);
}
