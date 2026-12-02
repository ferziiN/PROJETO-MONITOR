using System.Text.Json;

namespace Monitor.Agent;

/// <summary>
/// Configuração persistida ao lado do executável (agente.json).
/// </summary>
public sealed class AgenteConfig
{
    public string ApiUrl { get; set; } = string.Empty;
    public string Token { get; set; } = string.Empty;
    public int IntervaloSegundos { get; set; } = 10;

    private static readonly JsonSerializerOptions JsonOpcoes = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static string CaminhoPadrao =>
        Path.Combine(AppContext.BaseDirectory, "agente.json");

    public static AgenteConfig CarregarOuSolicitar(string[] args)
    {
        AgenteConfig? config = null;

        if (File.Exists(CaminhoPadrao))
        {
            try
            {
                var json = File.ReadAllText(CaminhoPadrao);
                config = JsonSerializer.Deserialize<AgenteConfig>(json, JsonOpcoes);
            }
            catch
            {
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine("[AVISO] Arquivo agente.json inválido. Vamos reconfigurar.");
                Console.ResetColor();
            }
        }

        config ??= new AgenteConfig();

        // Permite sobrescrever via argumentos: Monitor.Agent.exe --url http://... --token mon_...
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (args[i] is "--url" or "-u") config.ApiUrl = args[i + 1];
            else if (args[i] is "--token" or "-t") config.Token = args[i + 1];
            else if (args[i] is "--intervalo" or "-i" && int.TryParse(args[i + 1], out var seg))
                config.IntervaloSegundos = Math.Clamp(seg, 5, 300);
        }

        var precisouPerguntar = false;

        if (string.IsNullOrWhiteSpace(config.ApiUrl))
        {
            Console.Write("URL da API do Monitor (ex.: http://192.168.1.162:5094): ");
            config.ApiUrl = (Console.ReadLine() ?? string.Empty).Trim();
            precisouPerguntar = true;
        }

        if (string.IsNullOrWhiteSpace(config.Token))
        {
            Console.Write("Token do Agente (mon_... copiado do Dashboard): ");
            config.Token = (Console.ReadLine() ?? string.Empty).Trim();
            precisouPerguntar = true;
        }

        config.ApiUrl = config.ApiUrl.TrimEnd('/');
        config.IntervaloSegundos = Math.Clamp(config.IntervaloSegundos, 5, 300);

        if (precisouPerguntar && !string.IsNullOrWhiteSpace(config.ApiUrl) && !string.IsNullOrWhiteSpace(config.Token))
        {
            try
            {
                File.WriteAllText(CaminhoPadrao, JsonSerializer.Serialize(config, JsonOpcoes));
                Console.WriteLine($"[INFO] Configuração salva em {CaminhoPadrao}");
            }
            catch
            {
                // Continua normalmente mesmo sem permissão de escrita na pasta
            }
        }

        return config;
    }
}
