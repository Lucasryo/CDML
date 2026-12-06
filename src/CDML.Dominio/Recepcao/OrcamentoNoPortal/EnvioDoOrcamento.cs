using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CDML.Dominio.Financeiro;

namespace CDML.Dominio.Recepcao;

// Orçamento aceito pelo paciente no portal (docs/decisoes/orcamento-aceito-no-portal.md). A recepção envia o orçamento: nasce um
// link com token opaco (só o hash fica no banco), que vale até a validade do orçamento e pode ser revogado. O que o paciente vê é o
// que foi CONGELADO no envio (itens, valores, validade, condições e o texto exato); o aceite guarda data, hora, endereço de origem e
// esse texto, e não se desfaz.

/// <summary>Um item como foi congelado no envio: o paciente vê e aceita exatamente isto, mesmo que o preço mude depois.</summary>
public sealed record ItemCongeladoDoOrcamento(string Descricao, int Quantidade, decimal ValorUnitario, decimal Total);

/// <summary>Onde o orçamento enviado está, na ordem da barra de passos da recepção: enviado › visto › aceito/recusado › pago.</summary>
public enum PassoDoOrcamentoNoPortal
{
    Enviado = 1,
    Visto = 2,
    Aceito = 3,
    Recusado = 4,
}

/// <summary>
/// O envio de um orçamento ao portal do paciente. Um envio ativo por orçamento: enviar de novo revoga o anterior. O token em texto
/// existe só na resposta do envio (para a recepção copiar o link); o banco guarda o SHA-256 dele.
/// Aceite e recusa são atos sem volta do paciente: os campos são gravados uma vez e nunca mudam (trilha imutável).
/// </summary>
public sealed class EnvioDoOrcamento
{
    public const int MotivoMaximo = 300;
    public const int EnderecoMaximo = 64;

    /// <summary>Bytes aleatórios do token (256 bits): base64url com 43 caracteres.</summary>
    public const int BytesDoToken = 32;
    public const int TamanhoDoToken = 43;

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private EnvioDoOrcamento()
    {
        HashDoToken = ItensCongelados = TextoCongelado = ImpressaoDoTexto = EnviadoPorNome = string.Empty;
    }

    public Guid Id { get; private set; }

    public Guid OrcamentoId { get; private set; }

    /// <summary>O paciente do cadastro, dono do acesso ao portal: só ele abre o link (o link sozinho não mostra nada).</summary>
    public Guid PacienteId { get; private set; }

    /// <summary>SHA-256 do token, em hexadecimal minúsculo (64 caracteres).</summary>
    public string HashDoToken { get; private set; }

    public int NumeroDoOrcamento { get; private set; }

    /// <summary>Os itens congelados no envio (JSON de <see cref="ItemCongeladoDoOrcamento"/>).</summary>
    public string ItensCongelados { get; private set; }

    public decimal Subtotal { get; private set; }

    public decimal Desconto { get; private set; }

    public decimal Total { get; private set; }

    /// <summary>A validade do orçamento no envio: o link vale até o fim deste dia.</summary>
    public DateOnly ValidoAte { get; private set; }

    /// <summary>A observação do orçamento, mostrada ao paciente como "Condições".</summary>
    public string? Condicoes { get; private set; }

    /// <summary>O texto exato que o paciente lê e aceita (montado no envio por <see cref="MontarTexto"/>).</summary>
    public string TextoCongelado { get; private set; }

    /// <summary>SHA-256 do texto congelado: confere que o texto aceito é o enviado.</summary>
    public string ImpressaoDoTexto { get; private set; }

    public DateTimeOffset EnviadoEm { get; private set; }

    public string EnviadoPorNome { get; private set; }

    public DateTimeOffset? RevogadoEm { get; private set; }

    public string? RevogadoPorNome { get; private set; }

    /// <summary>A primeira vez que o paciente abriu o link já com a sessão do portal.</summary>
    public DateTimeOffset? VistoEm { get; private set; }

    public DateTimeOffset? AceitoEm { get; private set; }

    public DateTimeOffset? RecusadoEm { get; private set; }

    public string? MotivoDaRecusa { get; private set; }

    /// <summary>O endereço de origem do aceite ou da recusa, já resolvido pelo servidor (atrás do proxy, o do cliente).</summary>
    public string? EnderecoDaDecisao { get; private set; }

    /// <summary>A cópia do texto aceito, gravada no aceite (igual a <see cref="TextoCongelado"/>; fica para a trilha).</summary>
    public string? TextoAceito { get; private set; }

    public bool Revogado => RevogadoEm is not null;

    public bool Decidido => AceitoEm is not null || RecusadoEm is not null;

    /// <summary>O link ainda abre: não foi revogado e a validade não passou.</summary>
    public bool Vale(DateOnly hoje) => !Revogado && hoje <= ValidoAte;

    public PassoDoOrcamentoNoPortal Passo => AceitoEm is not null ? PassoDoOrcamentoNoPortal.Aceito
        : RecusadoEm is not null ? PassoDoOrcamentoNoPortal.Recusado
        : VistoEm is not null ? PassoDoOrcamentoNoPortal.Visto
        : PassoDoOrcamentoNoPortal.Enviado;

    public IReadOnlyList<ItemCongeladoDoOrcamento> Itens() =>
        JsonSerializer.Deserialize<List<ItemCongeladoDoOrcamento>>(ItensCongelados) ?? [];

    /// <summary>Um token novo, aleatório (gerador criptográfico), em base64url sem preenchimento.</summary>
    public static string GerarToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(BytesDoToken)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    /// <summary>O token tem a forma de um token nosso (43 caracteres de base64url)? Nada mais é procurado no banco.</summary>
    public static bool FormaDeToken(string? token) =>
        token is { Length: TamanhoDoToken } && token.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    public static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token ?? string.Empty))).ToLowerInvariant();

    /// <summary>
    /// Envia o orçamento ao portal: congela itens, valores, validade, condições e o texto. Só o orçamento em aberto, dentro da validade
    /// e de um paciente do cadastro.
    /// </summary>
    /// <summary>
    /// O orçamento pode ir ao portal? Aberto, dentro da validade e de paciente do cadastro; senão, a frase que diz o que fazer. O serviço
    /// confere antes de olhar os links que já existem: o vencido diz que venceu, não que "já há link" (v115, revisão).
    /// </summary>
    public static void ConferirSeEnvia(OrcamentoDoParticular orcamento, DateOnly hoje)
    {
        ArgumentNullException.ThrowIfNull(orcamento);
        if (orcamento.Situacao != SituacaoDoOrcamento.Aberto) throw new RegraVioladaException("Este orçamento já foi convertido ou recusado: não dá para enviar.", "orcamento");
        if (orcamento.Vencido(hoje)) throw new RegraVioladaException($"O orçamento venceu em {orcamento.ValidoAte:dd/MM/yyyy}: faça um novo com os preços de hoje.", "orcamento");
        if (orcamento.PacienteId is null) throw new RegraVioladaException("Para enviar pelo portal, o orçamento precisa ser de um paciente do cadastro.", "paciente");
    }

    public static EnvioDoOrcamento Enviar(OrcamentoDoParticular orcamento, string hashDoToken, DateOnly hoje, Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(orcamento);
        ArgumentNullException.ThrowIfNull(autor);
        if (string.IsNullOrWhiteSpace(hashDoToken) || hashDoToken.Length != 64) throw new ArgumentException("O hash do token é obrigatório.", nameof(hashDoToken));
        ConferirSeEnvia(orcamento, hoje);
        var paciente = orcamento.PacienteId!.Value;

        // O item não guarda a posição: a ordem congelada é a da descrição, para o mesmo orçamento dar sempre o mesmo texto.
        var itens = orcamento.Itens.OrderBy(i => i.Descricao, StringComparer.Create(PtBr, ignoreCase: true)).ThenBy(i => i.ValorUnitario)
            .Select(i => new ItemCongeladoDoOrcamento(i.Descricao, i.Quantidade, i.ValorUnitario, i.Total)).ToList();
        var texto = MontarTexto(orcamento.Numero, itens, orcamento.Subtotal, orcamento.Desconto, orcamento.Total, orcamento.ValidoAte, orcamento.Observacao);
        return new EnvioDoOrcamento
        {
            Id = Guid.NewGuid(), OrcamentoId = orcamento.Id, PacienteId = paciente, HashDoToken = hashDoToken, NumeroDoOrcamento = orcamento.Numero,
            ItensCongelados = JsonSerializer.Serialize(itens), Subtotal = orcamento.Subtotal, Desconto = orcamento.Desconto, Total = orcamento.Total,
            ValidoAte = orcamento.ValidoAte, Condicoes = orcamento.Observacao, TextoCongelado = texto, ImpressaoDoTexto = Hash(texto),
            EnviadoEm = agora, EnviadoPorNome = autor.Nome,
        };
    }

    /// <summary>O texto que o paciente lê e aceita: os itens, os valores em reais (pt-BR), a validade, as condições e o que o aceite quer dizer.</summary>
    public static string MontarTexto(int numero, IReadOnlyList<ItemCongeladoDoOrcamento> itens, decimal subtotal, decimal desconto, decimal total, DateOnly validoAte,
        string? condicoes)
    {
        ArgumentNullException.ThrowIfNull(itens);
        var sb = new StringBuilder();
        sb.Append(CultureInfo.InvariantCulture, $"Orçamento nº {numero}").Append('\n');
        foreach (var i in itens)
        {
            sb.Append(PtBr, $"{i.Quantidade} × {i.Descricao}: {i.ValorUnitario.ToString("C", PtBr)} cada, {i.Total.ToString("C", PtBr)}").Append('\n');
        }

        if (desconto > 0) sb.Append(PtBr, $"Subtotal: {subtotal.ToString("C", PtBr)}. Desconto: {desconto.ToString("C", PtBr)}.").Append('\n');
        sb.Append(PtBr, $"Total: {total.ToString("C", PtBr)}").Append('\n');
        sb.Append(PtBr, $"Válido até {validoAte.ToString("dd/MM/yyyy", PtBr)}").Append('\n');
        if (!string.IsNullOrWhiteSpace(condicoes)) sb.Append("Condições: ").Append(condicoes.Trim()).Append('\n');
        sb.Append("Ao aceitar, concordo com os itens e os valores acima. O aceite não é o pagamento: a clínica confirma o pagamento à parte.");
        return sb.ToString();
    }

    /// <summary>O paciente abriu o link com a sessão do portal. Só a primeira vez conta; devolve verdadeiro quando marcou agora.</summary>
    public bool MarcarVisto(DateTimeOffset agora)
    {
        if (VistoEm is not null || Revogado) return false;
        VistoEm = agora;
        return true;
    }

    /// <summary>A recusa de aceite, com a frase do que fazer. Nula: pode aceitar agora.</summary>
    public string? PorQueNaoAceita(OrcamentoDoParticular orcamento, DateOnly hoje)
    {
        ArgumentNullException.ThrowIfNull(orcamento);
        if (RecusadoEm is not null) return "Você recusou este orçamento. Para um novo, fale com a recepção.";
        if (Revogado) return "Este link foi cancelado pela clínica. Peça um novo à recepção.";
        if (hoje > ValidoAte || orcamento.Vencido(hoje)) return $"Este orçamento venceu em {ValidoAte.ToString("dd/MM/yyyy", PtBr)}. Peça um novo à recepção.";
        if (orcamento.Situacao != SituacaoDoOrcamento.Aberto) return "Este orçamento já foi resolvido na recepção.";
        return null;
    }

    /// <summary>
    /// O paciente aceita o orçamento: grava data e hora, o endereço de origem e a cópia do texto congelado. Ato sem volta. O segundo
    /// aceite (toque duplo, F5) não muda nada e devolve falso. Orçamento vencido, recusado ou revogado não aceita.
    /// </summary>
    public bool Aceitar(OrcamentoDoParticular orcamento, DateOnly hoje, DateTimeOffset agora, string? endereco)
    {
        ArgumentNullException.ThrowIfNull(orcamento);
        if (orcamento.Id != OrcamentoId) throw new ArgumentException("O orçamento não é o deste envio.", nameof(orcamento));
        if (AceitoEm is not null) return false;
        if (PorQueNaoAceita(orcamento, hoje) is { } recusa) throw new RegraVioladaException(recusa, "orcamento");
        VistoEm ??= agora;
        AceitoEm = agora;
        EnderecoDaDecisao = Limpar(endereco, EnderecoMaximo);
        TextoAceito = TextoCongelado;
        return true;
    }

    /// <summary>
    /// O paciente recusa, com o motivo se quiser. O orçamento fica recusado (como a recusa marcada na recepção). A segunda recusa não
    /// muda nada e devolve falso; quem já aceitou não recusa mais.
    /// </summary>
    public bool Recusar(OrcamentoDoParticular orcamento, string? motivo, DateOnly hoje, DateTimeOffset agora, string? endereco)
    {
        ArgumentNullException.ThrowIfNull(orcamento);
        if (orcamento.Id != OrcamentoId) throw new ArgumentException("O orçamento não é o deste envio.", nameof(orcamento));
        if (RecusadoEm is not null) return false;
        if (AceitoEm is not null) throw new RegraVioladaException("Você já aceitou este orçamento. Para mudar, fale com a recepção.", "orcamento");
        if (Revogado) throw new RegraVioladaException("Este link foi cancelado pela clínica. Peça um novo à recepção.", "orcamento");
        if (orcamento.Situacao != SituacaoDoOrcamento.Aberto) throw new RegraVioladaException("Este orçamento já foi resolvido na recepção.", "orcamento");
        var limpo = motivo?.Trim();
        if (limpo?.Length > MotivoMaximo) throw new RegraVioladaException($"O motivo passa de {MotivoMaximo} letras.", "motivo");
        orcamento.Recusar();
        VistoEm ??= agora;
        RecusadoEm = agora;
        MotivoDaRecusa = string.IsNullOrEmpty(limpo) ? null : limpo;
        EnderecoDaDecisao = Limpar(endereco, EnderecoMaximo);
        return true;
    }

    /// <summary>A recepção cancela o link (enviado errado, mudou o combinado). Depois do aceite ou da recusa, não há o que revogar.</summary>
    public bool Revogar(Autor autor, DateTimeOffset agora)
    {
        ArgumentNullException.ThrowIfNull(autor);
        if (Revogado) return false;
        if (AceitoEm is not null) throw new RegraVioladaException("O paciente já aceitou este orçamento: o aceite não se desfaz.", "orcamento");
        if (RecusadoEm is not null) throw new RegraVioladaException("O paciente já recusou este orçamento.", "orcamento");
        RevogadoEm = agora;
        RevogadoPorNome = autor.Nome;
        return true;
    }

    private static string? Limpar(string? texto, int maximo)
    {
        var t = texto?.Trim();
        return string.IsNullOrEmpty(t) ? null : t.Length > maximo ? t[..maximo] : t;
    }
}
