using CDML.Aplicacao.Cobranca.Portas;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cobranca;

namespace CDML.Aplicacao.Cobranca;

/// <summary>
/// Transforma um envio planejado no envio da fila: escolhe o texto, gera o PIX copia e cola, monta
/// o link do WhatsApp e congela a mensagem. Uma regra, um lugar: usado pela régua e pelo envio manual.
/// </summary>
public sealed class MontadorDeEnvios(IGeradorDePix geradorDePix)
{
    public EnvioDeCobranca Montar(EnvioPlanejado planejado, DadosDaClinicaParaCobranca clinica, DateOnly dia, DateTimeOffset agora, string criadoPor, Guid? id = null)
    {
        ArgumentNullException.ThrowIfNull(planejado);
        ArgumentNullException.ThrowIfNull(clinica);
        var envioId = id ?? Guid.NewGuid();
        var faltas = clinica.FaltasNaIdentificacao();
        if (planejado.Canal != CanalDeCobranca.AvisoInterno && faltas.Count > 0)
        {
            // CDC art. 42-A: cobrança sem razão social, CNPJ e endereço do fornecedor não sai.
            planejado = planejado with
            {
                Canal = CanalDeCobranca.AvisoInterno,
                Destino = null,
                MotivoDoDesvio = $"Mensagem não enviada: falta {string.Join(", ", faltas)} da clínica no cadastro (toda cobrança precisa identificar a clínica, CDC art. 42-A). Complete o cadastro da clínica."
            };
        }

        var falaComOPaciente = planejado.Canal != CanalDeCobranca.AvisoInterno;
        var pix = falaComOPaciente ? GerarPix(clinica, planejado.Valor, envioId) : null;
        var valores = ValoresDaMensagem.Montar(
            planejado.NomeDoDevedor,
            planejado.Itens.Select(i => new ParcelaNaMensagem(i.Parcela.SaldoEmAberto, i.Parcela.Vencimento)).ToList(),
            planejado.DiasEmAtraso,
            pix,
            clinica.Nome,
            clinica.Telefone);

        var mensagem = MontarMensagem(planejado, valores);
        if (falaComOPaciente)
        {
            mensagem = ComIdentificacao(mensagem, clinica);
        }

        string? link = null;
        if (planejado.Canal == CanalDeCobranca.TarefaWhatsApp)
        {
            link = LinkDoWhatsApp(planejado.Destino, mensagem.TextoCurto);
        }

        var itens = planejado.Itens.Select(i => new ItemDoEnvio(
            Guid.NewGuid(), i.Parcela.ParcelaId, i.EtapaId, i.Parcela.SaldoEmAberto, i.Parcela.Vencimento, i.DiasEmAtraso));

        return new EnvioDeCobranca(
            envioId,
            planejado.DevedorId,
            planejado.NomeDoDevedor,
            planejado.Origem,
            planejado.Canal,
            planejado.Etapa is not null && planejado.Itens.Any(i => i.EtapaId is not null) ? planejado.Etapa.Id : null,
            planejado.PausaId is not null ? "Promessa vencida" : planejado.Etapa?.Nome ?? "Envio manual",
            planejado.Etapa?.DiasEmRelacaoAoVencimento,
            dia,
            agora,
            criadoPor,
            planejado.Destino,
            mensagem,
            link,
            planejado.MotivoDoDesvio,
            planejado.PausaId,
            itens);
    }

    /// <summary>wa.me com o número do cadastro (só dígitos, com 55) e o texto codificado.</summary>
    public static string? LinkDoWhatsApp(string? telefone, string texto)
    {
        var numero = PlanejadorDaRegua.TelefoneParaWhatsApp(telefone);
        return numero is null ? null : $"https://wa.me/{numero}?text={Uri.EscapeDataString(texto ?? string.Empty)}";
    }

    private static MensagemPronta MontarMensagem(EnvioPlanejado planejado, IReadOnlyDictionary<string, string> valores)
    {
        var parcelas = planejado.Itens.Count == 1 ? "1 parcela" : $"{planejado.Itens.Count} parcelas";
        var resumo = $"{planejado.NomeDoDevedor}: {valores["valor"]} em aberto ({parcelas}), {valores["dias_em_atraso"]} dias de atraso.";

        if (planejado.PausaId is not null)
        {
            var texto = $"{planejado.MotivoDoDesvio}\n\n{resumo}\nLigue para combinar de novo ou registre uma nova promessa.";
            return new MensagemPronta($"Promessa vencida: {planejado.NomeDoDevedor}", texto, Html(texto), resumo);
        }

        if (planejado.Origem == OrigemDoTitulo.Convenio)
        {
            var texto = $"Convênio com valor vencido. {resumo}\n{planejado.MotivoDoDesvio}";
            return new MensagemPronta($"Convênio em atraso: {planejado.NomeDoDevedor}", texto, Html(texto), resumo);
        }

        var etapa = planejado.Etapa ?? throw new InvalidOperationException("Envio ao paciente sem etapa nem modelo.");
        var pronta = etapa.Modelo.Renderizar(valores);
        if (planejado.Canal == CanalDeCobranca.AvisoInterno && etapa.Canal != CanalDeCobranca.AvisoInterno)
        {
            // Não pôde falar com o paciente: vira tarefa da equipe, com o motivo e o texto que iria.
            var texto = $"Tarefa manual. {planejado.MotivoDoDesvio}\n\n{resumo}\n\nMensagem que a régua enviaria:\n{pronta.TextoCurto}";
            return new MensagemPronta($"Cobrança manual: {planejado.NomeDoDevedor}", texto, Html(texto), resumo);
        }

        return pronta;
    }

    /// <summary>A linha que toda mensagem ao paciente leva e que o modelo não consegue tirar.</summary>
    public const string LinhaParar = "Para não receber, responda PARAR.";

    /// <summary>
    /// O rodapé obrigatório de toda mensagem ao paciente: a identificação da clínica (razão social,
    /// CNPJ e endereço, CDC art. 42-A) e, se o texto não tiver, "Para não receber, responda PARAR."
    /// </summary>
    public static MensagemPronta ComIdentificacao(MensagemPronta mensagem, DadosDaClinicaParaCobranca clinica)
    {
        ArgumentNullException.ThrowIfNull(mensagem);
        ArgumentNullException.ThrowIfNull(clinica);
        mensagem = ComParar(mensagem);
        if (clinica.FaltasNaIdentificacao().Count > 0)
        {
            return mensagem;
        }

        var linha = clinica.Identificacao;
        var html = mensagem.Html + "<p style=\"margin:16px 0 0 0;font-size:12px;line-height:16px;color:#52606d\">"
            + System.Net.WebUtility.HtmlEncode(linha) + "</p>";
        return mensagem with
        {
            Texto = mensagem.Texto + "\n\n--\n" + linha,
            Html = html,
            TextoCurto = mensagem.TextoCurto + " (" + linha + ")"
        };
    }

    private static MensagemPronta ComParar(MensagemPronta mensagem)
    {
        static bool Tem(string texto) => texto.Contains("PARAR", StringComparison.Ordinal);
        return mensagem with
        {
            Texto = Tem(mensagem.Texto) ? mensagem.Texto : mensagem.Texto + "\n\n" + LinhaParar,
            Html = Tem(mensagem.Html) ? mensagem.Html : mensagem.Html + "<p style=\"margin:16px 0 0 0\">" + System.Net.WebUtility.HtmlEncode(LinhaParar) + "</p>",
            TextoCurto = Tem(mensagem.TextoCurto) ? mensagem.TextoCurto : mensagem.TextoCurto + " " + LinhaParar
        };
    }

    private static string Html(string texto) => new ModeloDeMensagem("-", texto, "-").Renderizar(new Dictionary<string, string>()).Html;

    private string? GerarPix(DadosDaClinicaParaCobranca clinica, decimal valor, Guid envioId)
    {
        if (string.IsNullOrWhiteSpace(clinica.ChavePix))
        {
            return null;
        }

        try
        {
            var identificador = ("COB" + envioId.ToString("N").ToUpperInvariant())[..25];
            return geradorDePix.Gerar(new CobrancaPix(
                clinica.ChavePix,
                clinica.NomeDoRecebedorPix ?? clinica.Nome,
                clinica.CidadePix ?? string.Empty,
                valor,
                identificador,
                null)).CopiaECola;
        }
#pragma warning disable CA1031 // PIX que não gera não pode impedir o lembrete: a mensagem diz para falar com a clínica.
        catch (Exception)
#pragma warning restore CA1031
        {
            return null;
        }
    }
}
