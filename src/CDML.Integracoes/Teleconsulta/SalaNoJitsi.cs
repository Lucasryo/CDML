using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CDML.Aplicacao.Consultorio.Teleconsulta;
using CDML.Aplicacao.Portas;

namespace CDML.Integracoes.Teleconsulta;

/// <summary>
/// v115: a sala no Jitsi Meet AUTOHOSPEDADO da clínica. O Jitsi cria a sala quando a primeira pessoa entra pelo endereço: este
/// adaptador não chama o servidor, só monta os links. O nome da sala é aleatório (128 bits, base32), sem nada do paciente nem do
/// horário, e não se adivinha. Com <see cref="OpcoesDoJitsi.AppId"/> e <see cref="OpcoesDoJitsi.Segredo"/>, cada link leva um
/// token (JWT HS256, o "token auth" do prosody) válido só para aquela sala e até o fim do horário; o médico entra como moderador.
/// Encerrar não chama o servidor: o sistema para de entregar o link e o token expira. Nada é gravado.
/// </summary>
public sealed class SalaNoJitsi(OpcoesDaTeleconsulta opcoes, IRelogio relogio) : ISalaDeVideo
{
    public const string Publico = "O serviço público do Jitsi só pode ser usado com a decisão da direção registrada. Use o servidor de vídeo da clínica.";

    public const string SemToken = "O servidor de vídeo está sem token: sem ele, quem descobrir o nome da sala entra. Configure o identificador e a chave do token, ou registre a decisão da direção de usar sem token. Fale com quem cuida do sistema.";

    public const string ChaveCurta = "A chave do token do servidor de vídeo é curta: use uma com pelo menos 32 caracteres. Fale com quem cuida do sistema.";

    /// <summary>HS256 com chave curta se quebra por força bruta: 32 bytes (256 bits) é o mínimo.</summary>
    public const int BytesMinimosDoSegredo = 32;

    private const string Alfabeto = "abcdefghijklmnopqrstuvwxyz234567";

    /// <summary>Os endereços do serviço público (e os subdomínios): envio a terceiro, só com a decisão da direção.</summary>
    private static readonly string[] DominiosPublicos = ["meet.jit.si", "jit.si", "8x8.vc"];

    private static readonly JsonSerializerOptions Json = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public string Adaptador => OpcoesDaTeleconsulta.AdaptadorJitsi;

    public bool Configurada => Pendencia is null;

    public bool PedeLinkExterno => false;

    public string? Pendencia
    {
        get
        {
            var j = opcoes.Jitsi;
            if (string.IsNullOrWhiteSpace(j.Endereco)) return "Falta o endereço do servidor de vídeo da clínica. Fale com quem cuida do sistema.";
            if (Base() is not { } b) return "O endereço do servidor de vídeo precisa começar com https://. Fale com quem cuida do sistema.";
            if (EhPublico(b.Host) && !j.ServicoPublicoAprovadoPelaDirecao) return Publico;
            if (string.IsNullOrWhiteSpace(j.AppId) != string.IsNullOrWhiteSpace(j.Segredo)) return "O token do servidor de vídeo está pela metade (falta o identificador ou a chave). Fale com quem cuida do sistema.";
            if (ComToken) return Encoding.UTF8.GetByteCount(j.Segredo!.Trim()) < BytesMinimosDoSegredo ? ChaveCurta : null;
            // O serviço público não aceita o token da clínica: quem aprovou o público já aceitou a sala sem ele.
            if (!j.SemTokenAprovadoPelaDirecao && !(EhPublico(b.Host) && j.ServicoPublicoAprovadoPelaDirecao)) return SemToken;
            return null;
        }
    }

    public bool ComToken => !string.IsNullOrWhiteSpace(opcoes.Jitsi.AppId) && !string.IsNullOrWhiteSpace(opcoes.Jitsi.Segredo);

    public Task<ResultadoDaSala> AbrirAsync(PedidoDaSala pedido, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        if (Pendencia is { } falta) return Task.FromResult(ResultadoDaSala.Recusada(falta));
        if (Base() is not { } b) return Task.FromResult(ResultadoDaSala.Recusada(SemSalaDeVideo.Frase));
        var sala = pedido.SalaAberta is { Length: > 0 } aberta && NomeValido(aberta) ? aberta : NovoNome();
        var medico = Link(b, sala, pedido.NomeDoProfissional, moderador: true, pedido.ValidaAte);
        var paciente = Link(b, sala, ServicoDaTeleconsulta.NomeDoPaciente, moderador: false, pedido.PacienteValidoAte ?? pedido.ValidaAte);
        return Task.FromResult(ResultadoDaSala.Pronta(new SalaDeVideo(sala, medico, paciente)));
    }

    public Task<RespostaDaSalaDeVideo> EncerrarAsync(string sala, CancellationToken ct = default) => Task.FromResult(RespostaDaSalaDeVideo.Pronta);

    /// <summary>26 letras e números (128 bits do gerador criptográfico). Nada do paciente, do médico nem do horário.</summary>
    public static string NovoNome()
    {
        Span<byte> bytes = stackalloc byte[16];
        RandomNumberGenerator.Fill(bytes);
        var sb = new StringBuilder(26);
        int buffer = 0, bits = 0;
        foreach (var x in bytes)
        {
            buffer = (buffer << 8) | x;
            bits += 8;
            while (bits >= 5)
            {
                sb.Append(Alfabeto[(buffer >> (bits - 5)) & 31]);
                bits -= 5;
            }
        }

        if (bits > 0) sb.Append(Alfabeto[(buffer << (5 - bits)) & 31]);
        return sb.ToString();
    }

    /// <summary>O nome que este adaptador gera: 26 letras minúsculas e algarismos de 2 a 7.</summary>
    public static bool NomeValido(string sala) => sala.Length == 26 && sala.All(c => Alfabeto.Contains(c, StringComparison.Ordinal));

    public static bool EhPublico(string host) =>
        DominiosPublicos.Any(d => host.Equals(d, StringComparison.OrdinalIgnoreCase) || host.EndsWith("." + d, StringComparison.OrdinalIgnoreCase));

    private Uri? Base() =>
        Uri.TryCreate(opcoes.Jitsi.Endereco?.Trim().TrimEnd('/'), UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps && u.Host.Length > 0 && u.UserInfo.Length == 0
            ? u
            : null;

    private Uri Link(Uri b, string sala, string nome, bool moderador, DateTimeOffset validaAte)
    {
        var raiz = b.GetLeftPart(UriPartial.Path).TrimEnd('/');
        var consulta = ComToken ? "?jwt=" + Token(b.Host, sala, nome, moderador, validaAte) : string.Empty;
        // O nome de quem entra vai no fragmento (depois do #): o navegador não o manda ao servidor nem aos registros de acesso.
        var fragmento = "#userInfo.displayName=" + Uri.EscapeDataString(JsonSerializer.Serialize(nome, Json));
        return new Uri($"{raiz}/{sala}{consulta}{fragmento}");
    }

    /// <summary>O JWT do "token auth" do Jitsi (HS256): só esta sala, do agora até o fim do horário; moderador só o médico.</summary>
    private string Token(string dominio, string sala, string nome, bool moderador, DateTimeOffset validaAte)
    {
        var agora = relogio.Agora.ToUnixTimeSeconds();
        var cabecalho = new Dictionary<string, object> { ["alg"] = "HS256", ["typ"] = "JWT" };
        var corpo = new Dictionary<string, object>
        {
            ["aud"] = "jitsi",
            ["iss"] = opcoes.Jitsi.AppId!.Trim(),
            ["sub"] = dominio,
            ["room"] = sala,
            ["nbf"] = agora - 60,
            ["exp"] = Math.Max(validaAte.ToUnixTimeSeconds(), agora + 300),
            ["context"] = new Dictionary<string, object> { ["user"] = new Dictionary<string, object> { ["name"] = nome, ["moderator"] = moderador } },
        };
        var assinado = B64(JsonSerializer.SerializeToUtf8Bytes(cabecalho, Json)) + "." + B64(JsonSerializer.SerializeToUtf8Bytes(corpo, Json));
        var assinatura = HMACSHA256.HashData(Encoding.UTF8.GetBytes(opcoes.Jitsi.Segredo!), Encoding.ASCII.GetBytes(assinado));
        return assinado + "." + B64(assinatura);
    }

    private static string B64(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
