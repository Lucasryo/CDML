using CDML.Aplicacao.Cobranca.Portas;
using CDML.Aplicacao.Email;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cobranca;

namespace CDML.Aplicacao.Cobranca;

/// <summary>O que uma rodada da régua fez, para o registro da tarefa em segundo plano.</summary>
public sealed record ResumoDoCiclo(
    bool Planejou,
    string? PorQueNaoPlanejou,
    int EnviosCriados,
    int EmailsEntregues,
    int EmailsSemConfirmacao,
    int EmailsRecusados,
    int EmailsNaoConfigurados,
    int Cancelados,
    int Interrompidos,
    int EmailsSoEmArquivo = 0);

/// <summary>
/// Uma rodada da régua: recupera entregas interrompidas, cancela o que não precisa mais (pago),
/// planeja o dia e grava a fila no mesmo salvamento, e entrega os e-mails da fila. Chamado pela
/// tarefa em segundo plano em intervalo configurável; pode rodar várias vezes no dia sem repetir nada.
/// </summary>
public sealed class ExecutorDaRegua(
    IRepositorioDaCobranca repositorio,
    ILeituraDeTitulosParaCobranca titulos,
    IDadosDaClinicaParaCobranca dadosDaClinica,
    MontadorDeEnvios montador,
    IEnvioDeEmail email,
    ICalendarioDeDiasUteis calendario,
    IRelogio relogio,
    IModoDoEmail? modoDoEmail = null,
    EnderecoPublicoDoSistema? enderecoPublico = null)
{
    /// <summary>Modo Arquivo (homologação): o e-mail é gravado, não sai ao paciente.</summary>
    public bool SoEmArquivo => modoDoEmail is { EntregaDeVerdade: false };

    /// <summary>Entrega parada há mais que isto em "entregando" é dada como interrompida.</summary>
    public static readonly TimeSpan PrazoDeEntrega = TimeSpan.FromMinutes(15);

    public const int EmailsPorRodada = 50;

    public async Task<ResumoDoCiclo> ExecutarCicloAsync(CancellationToken ct = default)
    {
        var interrompidos = await RecuperarInterrompidosAsync(ct);
        var regua = await ReguaDaInstalacaoAsync(repositorio, relogio, ct);
        var cancelados = await CancelarOsQueNaoPrecisamMaisAsync(await repositorio.EnviosEmAbertoAsync(500, ct), ct);

        var hoje = relogio.Hoje;
        string? porQue = null;
        var criados = 0;
        if (!regua.Ligada)
        {
            porQue = "A régua está desligada.";
        }
        else if (!calendario.EhDiaUtil(hoje))
        {
            porQue = "Hoje não é dia útil.";
        }
        else if (!regua.DentroDoHorario(TimeOnly.FromDateTime(relogio.Agora.DateTime)))
        {
            porQue = "Fora do horário de envio.";
        }
        else
        {
            criados = await PlanejarEGravarAsync(regua, hoje, ct);
        }

        var entregues = new int[4];
        var soEmArquivo = 0;
        if (porQue is null)
        {
            foreach (var envio in await repositorio.EnviosNaSituacaoAsync(SituacaoDoEnvio.Pendente, CanalDeCobranca.Email, EmailsPorRodada, ct))
            {
                var desfecho = await EntregarAsync(envio, ct);
                if (desfecho is not null && envio.Situacao == SituacaoDoEnvio.GravadoEmArquivo)
                {
                    soEmArquivo++;
                }
                else if (desfecho is not null)
                {
                    entregues[(int)desfecho.Value]++;
                }
                else
                {
                    cancelados++;
                }
            }
        }

        return new ResumoDoCiclo(porQue is null, porQue, criados,
            entregues[(int)DesfechoDaTentativa.Sucesso], entregues[(int)DesfechoDaTentativa.NaoSeSabe],
            entregues[(int)DesfechoDaTentativa.Recusado], entregues[(int)DesfechoDaTentativa.NaoConfigurado],
            cancelados, interrompidos, soEmArquivo);
    }

    /// <summary>Planeja o dia e grava a fila, as marcas de idempotência e a trilha num salvamento só.</summary>
    public async Task<int> PlanejarEGravarAsync(Regua regua, DateOnly dia, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(regua);
        var entrada = await MontarEntradaAsync(regua, dia, ct);
        var plano = PlanejadorDaRegua.Planejar(entrada);
        if (plano.Envios.Count == 0)
        {
            return 0;
        }

        var clinica = await dadosDaClinica.ObterAsync(ct);
        foreach (var planejado in plano.Envios)
        {
            repositorio.Adicionar(montador.Montar(planejado, clinica, dia, relogio.Agora, Trilha.Sistema));
            if (planejado.PausaId is { } pausaId)
            {
                entrada.Pausas.First(p => p.Id == pausaId).MarcarAvisoDeVencimentoGerado();
            }
        }

        var porCanal = plano.Envios.GroupBy(e => e.Canal).Select(g => $"{RotulosDaCobranca.Canal(g.Key)}: {g.Count()}");
        Trilha.Registrar(repositorio, relogio, null, "Régua planejou o dia", null,
            $"{ValoresDaMensagem.Data(dia)}: {plano.Envios.Count} envio(s) ({string.Join("; ", porCanal)}).");
        await repositorio.SalvarAsync(ct);
        return plano.Envios.Count;
    }

    /// <summary>Os dados de entrada do planejador para um dia, lidos das portas.</summary>
    internal async Task<EntradaDoPlanejador> MontarEntradaAsync(Regua regua, DateOnly dia, CancellationToken ct)
    {
        var parcelas = await titulos.ParcelasEmAbertoAsync(dia.AddDays(regua.MaiorAntecedenciaEmDias), ct);
        var marcas = await repositorio.MarcasDasParcelasAsync(parcelas.Select(p => p.ParcelaId).ToList(), ct);
        return new EntradaDoPlanejador(
            dia,
            regua,
            parcelas,
            await repositorio.PausasEmVigorAsync(dia, ct),
            await repositorio.DevedoresComRecusaAsync(ct),
            marcas,
            await repositorio.MensagensAoPacienteAsync(dia.AddDays(-6), dia, ct),
            calendario.EhDiaUtil);
    }

    /// <summary>
    /// Entrega um e-mail da fila. Confere antes se as parcelas continuam em aberto (para sozinho ao
    /// pagar). Grava "entregando" antes de chamar o provedor: se cair no meio, vira "sem confirmação"
    /// e não é repetido sozinho. Devolve nulo quando cancelou.
    /// </summary>
    public async Task<DesfechoDaTentativa?> EntregarAsync(EnvioDeCobranca envio, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(envio);
        if (await CancelarOsQueNaoPrecisamMaisAsync([envio], ct) > 0)
        {
            return null;
        }

        if (!email.Configurado)
        {
            envio.RegistrarDesfecho(DesfechoDaTentativa.NaoConfigurado, relogio.Agora, null,
                "O e-mail não está configurado nesta instalação. Nada foi tentado; reenvie quando ele for ligado.");
            await repositorio.SalvarAsync(ct);
            return DesfechoDaTentativa.NaoConfigurado;
        }

        envio.IniciarTentativa(relogio.Agora);
        await repositorio.SalvarAsync(ct);

        RespostaDeEmail resposta;
        try
        {
            var clinica = await dadosDaClinica.ObterAsync(ct);
            resposta = await email.EnviarAsync(MensagemNaMoldura(envio.Destino, envio.Assunto, envio.Html, envio.Texto, envio.ChaveDeIdempotencia, clinica, ValorDoEnvio(envio), enderecoPublico?.Raiz), ct);
        }
#pragma warning disable CA1031 // Qualquer falha do adaptador é "não sei": nunca "recusado", nunca repetido sozinho.
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            resposta = new RespostaDeEmail(DesfechoExterno.NaoSeSabe, null, "Falha ao falar com o provedor de e-mail. Confira antes de reenviar.");
        }

        var desfecho = Converter(resposta.Desfecho);
        envio.RegistrarDesfecho(desfecho, relogio.Agora, resposta.IdentificadorNoProvedor,
            desfecho == DesfechoDaTentativa.Sucesso && SoEmArquivo ? "Gravado em arquivo (homologação): nada foi enviado ao paciente." : resposta.Mensagem,
            SoEmArquivo);
        await repositorio.SalvarAsync(CancellationToken.None);
        return desfecho;
    }

    /// <summary>Entregas que ficaram em "entregando" (o sistema caiu no meio) viram "sem confirmação".</summary>
    public async Task<int> RecuperarInterrompidosAsync(CancellationToken ct = default)
    {
        var agora = relogio.Agora;
        var presos = (await repositorio.EnviosNaSituacaoAsync(SituacaoDoEnvio.Enviando, CanalDeCobranca.Email, 500, ct))
            .Where(e => agora - (e.Tentativas.Count > 0 ? e.Tentativas[^1].Em : e.CriadoEm) > PrazoDeEntrega)
            .ToList();
        foreach (var envio in presos)
        {
            envio.MarcarInterrompido(agora);
        }

        if (presos.Count > 0)
        {
            Trilha.Registrar(repositorio, relogio, null, "Entregas interrompidas", null,
                $"{presos.Count} e-mail(s) ficaram sem confirmação porque o sistema parou durante a entrega.");
            await repositorio.SalvarAsync(ct);
        }

        return presos.Count;
    }

    /// <summary>
    /// O "evento" parcela paga: cancela o que ainda não saiu para parcelas que não estão mais em
    /// aberto. Quem integra pode chamar isto quando o financeiro dá baixa; a rodada chama sempre.
    /// </summary>
    public async Task<int> ParcelasMudaramDeSituacaoAsync(IReadOnlyCollection<Guid> parcelas, CancellationToken ct = default) =>
        await CancelarOsQueNaoPrecisamMaisAsync(await repositorio.EnviosEmAbertoDasParcelasAsync(parcelas, ct), ct);

    internal async Task<int> CancelarOsQueNaoPrecisamMaisAsync(IReadOnlyList<EnvioDeCobranca> envios, CancellationToken ct)
    {
        var candidatos = envios.Where(e => e.Itens.Count > 0 && e.Situacao != SituacaoDoEnvio.NaoSeSabe && e.EmAberto).ToList();
        if (candidatos.Count == 0)
        {
            return 0;
        }

        var situacoes = (await titulos.SituacaoDasParcelasAsync(candidatos.SelectMany(e => e.Itens.Select(i => i.ParcelaId)).Distinct().ToList(), ct))
            .ToDictionary(s => s.ParcelaId);
        var cancelados = 0;
        foreach (var envio in candidatos)
        {
            var naoAbertas = envio.Itens
                .Select(i => situacoes.GetValueOrDefault(i.ParcelaId))
                .Where(s => s is not null && (s.Situacao != SituacaoDaParcela.EmAberto || s.SaldoEmAberto <= 0))
                .ToList();
            if (naoAbertas.Count == 0)
            {
                continue;
            }

            var motivo = naoAbertas[0]!.Situacao switch
            {
                SituacaoDaParcela.Cancelada => "A parcela foi cancelada no financeiro antes do envio.",
                SituacaoDaParcela.Renegociada => "A parcela entrou num acordo antes do envio.",
                _ => "A parcela foi paga antes do envio."
            };
            if (envio.Cancelar(relogio.Agora, motivo))
            {
                cancelados++;
            }
        }

        if (cancelados > 0)
        {
            await repositorio.SalvarAsync(ct);
        }

        return cancelados;
    }

    /// <summary>A régua da instalação; na primeira vez, cria a padrão (desligada), com trilha.</summary>
    internal static async Task<Regua> ReguaDaInstalacaoAsync(IRepositorioDaCobranca repositorio, IRelogio relogio, CancellationToken ct)
    {
        var regua = await repositorio.ObterReguaAsync(ct);
        if (regua is not null)
        {
            return regua;
        }

        regua = ReguaPadrao.Criar();
        repositorio.Adicionar(regua);
        Trilha.Registrar(repositorio, relogio, null, "Régua padrão criada", regua.Id, "Régua padrão com 6 etapas, desligada. O gestor revê os textos e liga.");
        await repositorio.SalvarAsync(ct);
        return regua;
    }

    internal static DesfechoDaTentativa Converter(DesfechoExterno desfecho) => desfecho switch
    {
        DesfechoExterno.Sucesso => DesfechoDaTentativa.Sucesso,
        DesfechoExterno.Recusado => DesfechoDaTentativa.Recusado,
        DesfechoExterno.NaoConfigurado => DesfechoDaTentativa.NaoConfigurado,
        _ => DesfechoDaTentativa.NaoSeSabe
    };

    /// <summary>
    /// O e-mail da régua (cobrança, lembrete) na moldura única: o texto continua vindo do modelo configurável; a moldura põe o
    /// valor grande com o vencimento num cartão, o PIX do modelo numa caixa própria, o título e o rodapé da clínica.
    /// </summary>
    public static MensagemDeEmail MensagemNaMoldura(string? destino, string assunto, string html, string texto, string chave,
        DadosDaClinicaParaCobranca? clinica, ValorEmDestaque? valor = null, string? enderecoPublico = null)
    {
        var corpo = MolduraDoEmail.Embrulhar(assunto, html, texto,
            new RodapeDoEmail(clinica?.Nome, clinica?.Telefone, clinica?.Endereco, enderecoPublico), TipoDeEmail.Cobranca, valor);
        return new MensagemDeEmail(destino ?? string.Empty, assunto, corpo.Html, corpo.Texto, chave);
    }

    /// <summary>O valor do envio e o vencimento mais antigo das parcelas: "Vence em …" ou "Venceu em …".</summary>
    public static ValorEmDestaque? ValorDoEnvio(EnvioDeCobranca envio)
    {
        ArgumentNullException.ThrowIfNull(envio);
        if (envio.Valor <= 0 || envio.Itens.Count == 0)
        {
            return null;
        }

        var primeira = envio.Itens.OrderBy(i => i.Vencimento).First();
        var data = primeira.Vencimento.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture);
        return new ValorEmDestaque(envio.Valor, primeira.DiasEmAtraso > 0 ? $"Venceu em {data}" : $"Vence em {data}");
    }
}
