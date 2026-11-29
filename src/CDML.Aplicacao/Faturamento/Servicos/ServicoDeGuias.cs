using System.Globalization;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Faturamento.Servicos;

/// <summary>
/// O ciclo da guia: rascunho, conferência, pronta, baixa (com o número do portal e o recebível do
/// convênio no mesmo salvamento), retorno da operadora e perda aprovada.
/// </summary>
public sealed class ServicoDeGuias(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario)
    : ServicoDoFinanceiro(dados, usuario, relogio), IServicoDeGuias
{
    /// <summary>Chave do recebível do convênio por competência (única entre os títulos).</summary>
    public static string ChaveDoRecebivel(Guid convenioId, DateOnly competencia) =>
        $"faturamento:{convenioId:N}:{competencia.ToString("yyyy-MM", CultureInfo.InvariantCulture)}";

    public Task<Resultado<Guid>> CriarAsync(DadosDaGuia dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFaturamento.Lancar, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            for (var tentativa = 1; ; tentativa++)
            {
                var guia = await AdicionarRascunhoAsync(Dados, dados, Autor, Agora, null, ct).ConfigureAwait(false);
                try
                {
                    await Dados.SalvarAsync(ct).ConfigureAwait(false);
                    return guia.Id;
                }
                catch (RegistroRepetidoException) when (tentativa < 5)
                {
                    // Outra guia pegou o mesmo número no mesmo instante: tenta o próximo.
                    Dados.Descartar();
                }
            }
        }, ct);

    public Task<Resultado> EditarAsync(Guid guiaId, DadosDaGuia dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFaturamento.Lancar, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            var guia = await GuiaAsync(guiaId, ct).ConfigureAwait(false);
            await ConferirCadastrosAsync(dados, exigirConvenioAtivo: dados.ConvenioId != guia.ConvenioId, ct).ConfigureAwait(false);
            guia.Editar(dados);
            await ConferenciaCompleta.PrecificarAsync(Dados, guia, ct).ConfigureAwait(false);
            Auditar("guia.editada", nameof(Guia), guia.Id, $"Guia {guia.Numero} editada (volta a rascunho)");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado<ConferenciaDaGuia>> ConferirAsync(Guid guiaId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFaturamento.Ver, async () =>
        {
            var guia = await GuiaAsync(guiaId, ct).ConfigureAwait(false);
            var conferencia = await ConferirAsync(guia, ct).ConfigureAwait(false);
            Dados.Descartar();
            return conferencia;
        }, ct);

    public Task<Resultado<ConferenciaDaGuia>> MarcarProntaAsync(Guid guiaId, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFaturamento.Lancar, async () =>
        {
            var guia = await GuiaAsync(guiaId, ct).ConfigureAwait(false);
            var conferencia = await ConferirAsync(guia, ct).ConfigureAwait(false);
            guia.MarcarPronta(conferencia.Pendencias);
            Auditar("guia.pronta", nameof(Guia), guia.Id, $"Guia {guia.Numero} conferida e pronta para registrar: {Moeda(conferencia.Valor)}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
            return conferencia;
        }, ct);

    public Task<Resultado> CancelarAsync(Guid guiaId, string motivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFaturamento.Lancar, async () =>
        {
            var guia = await GuiaAsync(guiaId, ct).ConfigureAwait(false);
            guia.Cancelar(motivo);
            Auditar("guia.cancelada", nameof(Guia), guia.Id, $"Guia {guia.Numero} cancelada", motivo);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado<ResumoDaBaixa>> BaixarAsync(LoteDeBaixa lote, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFaturamento.Baixar, async () =>
        {
            ArgumentNullException.ThrowIfNull(lote);
            for (var tentativa = 1; ; tentativa++)
            {
                try
                {
                    return await BaixarUmaVezAsync(lote, ct).ConfigureAwait(false);
                }
                catch (RegistroRepetidoException e) when (tentativa < 3 && e.Indice?.Contains("ChaveDeOrigem", StringComparison.Ordinal) == true)
                {
                    // Outro lote criou o recebível da mesma competência agora: refaz somando nele.
                    Dados.Descartar();
                }
            }
        }, ct);

    public async Task<string?> ConferirNumeroDoPortalAsync(Guid guiaId, string? numero, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDoFaturamento.Ver);
        var guia = await Dados.PrimeiroAsync(Dados.Ler<Guia>().Where(g => g.Id == guiaId).Select(g => new { g.ConvenioId, g.Numero }), ct).ConfigureAwait(false);
        if (guia is null)
        {
            return "Guia não encontrada.";
        }

        var limpo = (numero ?? string.Empty).Trim();
        if (limpo.Length == 0)
        {
            return $"Informe o número que o portal da operadora gerou para a guia {guia.Numero}.";
        }

        if (limpo.Length > 20)
        {
            return "O número do portal passa de 20 caracteres (limite do TISS): confira.";
        }

        var outra = await Dados.PrimeiroAsync(Dados.Ler<Guia>().Where(g => g.ConvenioId == guia.ConvenioId && g.Id != guiaId && g.NumeroNoPortal == limpo).Select(g => (long?)g.Numero), ct).ConfigureAwait(false);
        return outra is { } n ? $"Este número do portal já está na guia {n} do mesmo convênio: confira o número." : null;
    }

    public Task<Resultado> CorrigirNumeroDoPortalAsync(Guid guiaId, string novoNumero, string motivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFaturamento.Baixar, async () =>
        {
            if (string.IsNullOrWhiteSpace(motivo))
            {
                throw new RegraVioladaException("Diga o motivo da correção (por exemplo, \"digitado errado\").", "motivo");
            }

            var guia = await GuiaAsync(guiaId, ct).ConfigureAwait(false);
            var antigo = guia.CorrigirNumeroDoPortal(novoNumero);
            Auditar("guia.numero.corrigido", nameof(Guia), guia.Id, $"Número do portal da guia {guia.Numero}: de {antigo} para {guia.NumeroNoPortal}", motivo);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> RegistrarRetornoAsync(Guid guiaId, decimal valorPago, string? motivoDaGlosa = null, DateOnly? data = null, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFaturamento.Baixar, async () =>
        {
            var guia = await GuiaAsync(guiaId, ct).ConfigureAwait(false);
            guia.RegistrarRetorno(valorPago, motivoDaGlosa, data ?? Hoje);
            var resumo = guia.Situacao == SituacaoDaGuia.Paga
                ? $"Guia {guia.Numero} paga pela operadora: {Moeda(valorPago)}"
                : $"Guia {guia.Numero} glosada em {Moeda(guia.ValorGlosado!.Value)} (paga {Moeda(valorPago)}); vai para recurso";
            Auditar(guia.Situacao == SituacaoDaGuia.Paga ? "guia.paga" : "guia.glosada", nameof(Guia), guia.Id, resumo, motivoDaGlosa);
            if (guia.ValorGlosado > 0)
            {
                await AbaterGlosaAsync(guia, ct).ConfigureAwait(false);
            }

            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> PrepararRecursoAsync(Guid guiaId, string justificativa, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFaturamento.Baixar, async () =>
        {
            var guia = await GuiaAsync(guiaId, ct).ConfigureAwait(false);
            var recurso = await RecursoAsync(guiaId, ct).ConfigureAwait(false);
            if (recurso is null)
            {
                recurso = RecursoDeGlosa.Preparar(guia, justificativa, Autor, Agora);
                Dados.Adicionar(recurso);
                Auditar(AcaoDeRecursoPreparado, nameof(Guia), guia.Id, $"Recurso da glosa da guia {guia.Numero} preparado: {Moeda(recurso.ValorRecorrido)} em disputa", recurso.Justificativa);
            }
            else
            {
                recurso.ReescreverJustificativa(justificativa, Autor, Agora);
                Auditar(AcaoDeRecursoPreparado, nameof(Guia), guia.Id, $"Justificativa do recurso da guia {guia.Numero} reescrita", recurso.Justificativa);
            }

            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> RegistrarEnvioDoRecursoAsync(Guid guiaId, DateOnly data, string protocolo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFaturamento.Baixar, async () =>
        {
            var guia = await GuiaAsync(guiaId, ct).ConfigureAwait(false);
            var recurso = await RecursoAsync(guiaId, ct).ConfigureAwait(false)
                ?? throw new RegraVioladaException("Prepare o recurso (a justificativa) antes de registrar o envio.", "etapa");
            if (guia.Situacao is not (SituacaoDaGuia.Glosada or SituacaoDaGuia.EmRecurso))
            {
                throw new RegraVioladaException($"A guia {guia.Numero} não está mais em recurso.", "situacao");
            }

            recurso.RegistrarEnvio(data, protocolo, guia.RetornoEm, Hoje, Autor, Agora);
            Auditar("guia.recurso.enviado", nameof(Guia), guia.Id, $"Recurso da guia {guia.Numero} registrado como enviado ao convênio em {data:dd/MM/yyyy}, protocolo {recurso.Protocolo}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> RegistrarRespostaDoRecursoAsync(Guid guiaId, RespostaDoRecurso resposta, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFaturamento.Baixar, async () =>
        {
            ArgumentNullException.ThrowIfNull(resposta);
            var guia = await GuiaAsync(guiaId, ct).ConfigureAwait(false);
            var recurso = await RecursoAsync(guiaId, ct).ConfigureAwait(false)
                ?? throw new RegraVioladaException("Esta guia não tem recurso preparado.", "etapa");
            recurso.RegistrarResposta(guia, resposta.Data, resposta.Resultado, resposta.ValorRecuperado, Hoje, Autor, Agora);
            var recuperado = recurso.ValorRecuperado ?? 0m;
            var frase = resposta.Resultado switch
            {
                ResultadoDoRecurso.Acatado => $"Recurso da guia {guia.Numero} acatado: {Moeda(recuperado)} recuperados; guia paga",
                ResultadoDoRecurso.AcatadoEmParte => $"Recurso da guia {guia.Numero} acatado em parte: {Moeda(recuperado)} recuperados; {Moeda(guia.GlosaEmAberto)} continuam em recurso até a decisão da gestora",
                _ => $"Recurso da guia {guia.Numero} negado; {Moeda(guia.GlosaEmAberto)} continuam em recurso até a decisão da gestora",
            };
            Auditar(AcaoDeRecursoRespondido, nameof(Guia), guia.Id, frase, $"Resposta do convênio em {resposta.Data:dd/MM/yyyy}, protocolo {recurso.Protocolo}");

            if (recuperado > 0)
            {
                var titulo = await TituloDaGuiaAsync(guia, ct).ConfigureAwait(false);
                var devolver = GlosaNoTitulo.ADevolver(guia, titulo, recuperado);
                if (devolver > 0)
                {
                    var competencia = await CompetenciaDoAjusteAsync(titulo!, resposta.Data, ct).ConfigureAwait(false);
                    var ajuste = GlosaNoTitulo.Devolver(guia, titulo, recuperado, resposta.Data, competencia, recurso.Protocolo ?? string.Empty, Autor, Agora)!;
                    Dados.Adicionar(ajuste);
                    Auditar("titulo.acrescido", nameof(Titulo), titulo!.Id,
                        $"Recurso acatado da guia {guia.Numero} devolvido ao recebível: + {Moeda(devolver)} (conta em {competencia:MM/yyyy})", ajuste.Motivo);
                }
                else
                {
                    Auditar("guia.recurso.sem-devolucao", nameof(Guia), guia.Id,
                        $"O recuperado da guia {guia.Numero} ({Moeda(recuperado)}) não voltou ao recebível: {(titulo is null || titulo.Cancelado ? "o recebível do convênio está cancelado ou não existe" : "nada da glosa tinha sido abatido")}. Lance no financeiro, se for o caso.");
                }
            }

            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> InformarAutorizacaoAsync(Guid guiaId, DadosDaAutorizacao dados, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFaturamento.Lancar, async () =>
        {
            ArgumentNullException.ThrowIfNull(dados);
            if (dados.Data is { } data && data > Hoje)
            {
                throw new RegraVioladaException("A data da autorização não pode ser futura.", "dataDaAutorizacao");
            }

            var guia = await GuiaAsync(guiaId, ct).ConfigureAwait(false);
            guia.InformarAutorizacao(dados.Senha, dados.Data, dados.Validade);

            var validade = guia.ValidadeDaSenha is { } v ? $"válida até {v:dd/MM/yyyy}" : "sem validade informada";
            Auditar(ConsultasDoFaturamento.AcaoDeAutorizacao, nameof(Guia), guia.Id, $"Autorização da guia {guia.Numero} informada: de {guia.DataDaAutorizacao:dd/MM/yyyy}, {validade}");
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> DarComoPerdaAsync(Guid guiaId, string motivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFaturamento.AprovarPerda, async () =>
        {
            var guia = await GuiaAsync(guiaId, ct).ConfigureAwait(false);
            RecursoDeGlosa.ConferirPerda(await RecursoAsync(guiaId, ct).ConfigureAwait(false));
            guia.DarComoPerda(motivo, Autor);

            // O recebível não muda aqui: a glosa já foi abatida do título no retorno (docs/decisoes/glosa-e-recurso.md).
            Auditar(ConsultasDoFaturamento.AcaoDePerda, nameof(Guia), guia.Id, $"Glosa da guia {guia.Numero} dada como perda: {Moeda(guia.GlosaEmAberto)}", motivo);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public const string AcaoDeRecursoPreparado = "guia.recurso.preparado";
    public const string AcaoDeRecursoRespondido = "guia.recurso.respondido";

    // ───────────── Peças ─────────────

    /// <summary>
    /// A glosa abate o recebível do convênio no mesmo salvamento do retorno (decisão do dono, 15/11/2026): até o saldo em aberto,
    /// com o ajuste gravado no título e a trilha. Título cancelado ou já recebido não é abatido; a trilha da guia diz isso.
    /// </summary>
    private async Task AbaterGlosaAsync(Guia guia, CancellationToken ct)
    {
        var titulo = await TituloDaGuiaAsync(guia, ct).ConfigureAwait(false);
        var aAbater = GlosaNoTitulo.AAbater(guia, titulo);
        if (aAbater <= 0)
        {
            GlosaNoTitulo.Abater(guia, titulo, Hoje, Autor, Agora);
            Auditar("guia.glosa.sem-abatimento", nameof(Guia), guia.Id,
                $"A glosa da guia {guia.Numero} não abateu o recebível: {(titulo is null ? "a guia não está em recebível" : titulo.Cancelado ? "o recebível do convênio foi cancelado no financeiro" : "o recebível já foi todo recebido")}. Confira no financeiro.");
            return;
        }

        var competencia = await CompetenciaDoAjusteAsync(titulo!, guia.RetornoEm ?? Hoje, ct).ConfigureAwait(false);
        var ajuste = GlosaNoTitulo.Abater(guia, titulo, competencia, Autor, Agora)!;
        Dados.Adicionar(ajuste);
        var parcial = aAbater < guia.ValorGlosado
            ? $" ({Moeda(guia.ValorGlosado!.Value - aAbater)} da glosa não foram abatidos: o recebível já tinha recebido esse valor; confira a baixa no financeiro)"
            : string.Empty;
        Auditar("titulo.abatido", nameof(Titulo), titulo!.Id, $"Glosa da guia {guia.Numero} abatida do recebível: − {Moeda(aAbater)} (conta em {competencia:MM/yyyy}){parcial}", ajuste.Motivo);
    }

    /// <summary>O mês em que o ajuste do título conta: a competência dele, se aberta; senão o mês do fato (que precisa estar aberto).</summary>
    private async Task<DateOnly> CompetenciaDoAjusteAsync(Titulo titulo, DateOnly data, CancellationToken ct)
    {
        try
        {
            await ConferirPeriodoAsync(titulo.Competencia, "competencia", ct).ConfigureAwait(false);
            return titulo.Competencia;
        }
        catch (PeriodoFechadoException)
        {
            await ConferirPeriodoAsync(data, "data", ct).ConfigureAwait(false);
            return Titulo.PrimeiroDia(data);
        }
    }

    private async Task<Titulo?> TituloDaGuiaAsync(Guia guia, CancellationToken ct) =>
        guia.TituloId is { } id ? await Dados.PrimeiroAsync(Dados.Consultar<Titulo>().Where(t => t.Id == id), ct).ConfigureAwait(false) : null;

    private Task<RecursoDeGlosa?> RecursoAsync(Guid guiaId, CancellationToken ct) =>
        Dados.PrimeiroAsync(Dados.Consultar<RecursoDeGlosa>().Where(r => r.GuiaId == guiaId), ct);

    private async Task<ResumoDaBaixa> BaixarUmaVezAsync(LoteDeBaixa lote, CancellationToken ct)
    {
        if (lote.Guias is null || lote.Guias.Count == 0)
        {
            throw new RegraVioladaException("Escolha ao menos uma guia para baixar.", "guias");
        }

        if (lote.Data > Hoje)
        {
            throw new RegraVioladaException("A data da baixa não pode ser futura.", "data");
        }

        var repetidosNoLote = lote.Guias.GroupBy(b => b.GuiaId).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        if (repetidosNoLote.Count > 0)
        {
            throw new RegraVioladaException("A mesma guia aparece duas vezes no lote.", "guias");
        }

        await ConferirPeriodoAsync(lote.Data, "data", ct).ConfigureAwait(false);
        var ids = lote.Guias.Select(b => b.GuiaId).ToList();
        var guias = await Dados.ListarAsync(Dados.Consultar<Guia>().Where(g => ids.Contains(g.Id)), ct).ConfigureAwait(false);
        if (guias.Count != ids.Count)
        {
            throw new NaoEncontradoException("Alguma guia do lote não foi encontrada: recarregue a lista.", "guias");
        }

        var porId = guias.ToDictionary(g => g.Id);
        foreach (var b in lote.Guias)
        {
            var guia = porId[b.GuiaId];
            guia.CompletarAutorizacao(b.SenhaDaAutorizacao, b.DataDaAutorizacao, b.ValidadeDaSenha);
            guia.Baixar(b.NumeroNoPortal, lote.Data, Autor);
        }

        var numerosRepetidos = guias.GroupBy(g => new { g.ConvenioId, g.NumeroNoPortal }).Where(g => g.Count() > 1).Select(g => g.Key.NumeroNoPortal).ToList();
        if (numerosRepetidos.Count > 0)
        {
            throw new RegraVioladaException($"O número do portal {numerosRepetidos[0]} aparece em duas guias do mesmo convênio no lote.", "numeroNoPortal");
        }

        var convenioIds = guias.Select(g => g.ConvenioId).Distinct().ToList();
        var convenios = (await Dados.ListarAsync(Dados.Ler<ConvenioDeFaturamento>().Where(c => convenioIds.Contains(c.Id)), ct).ConfigureAwait(false)).ToDictionary(c => c.Id);
        var contraparteIds = convenios.Values.Select(c => c.ContraparteId).ToList();
        var nomes = (await Dados.ListarAsync(Dados.Ler<Contraparte>().Where(c => contraparteIds.Contains(c.Id)).Select(c => new { c.Id, c.Nome }), ct).ConfigureAwait(false)).ToDictionary(c => c.Id, c => c.Nome);
        var titulos = new List<Guid>();

        foreach (var grupo in guias.GroupBy(g => (g.ConvenioId, g.Competencia)))
        {
            var convenio = convenios[grupo.Key.ConvenioId];
            var nome = nomes.GetValueOrDefault(convenio.ContraparteId, "Convênio");

            // Competência fechada no financeiro: o recebível entra na competência da baixa (ajuste no mês aberto).
            var competencia = grupo.Key.Competencia;
            try
            {
                await ConferirPeriodoAsync(competencia, "competencia", ct).ConfigureAwait(false);
            }
            catch (PeriodoFechadoException)
            {
                competencia = new DateOnly(lote.Data.Year, lote.Data.Month, 1);
            }

            var valor = grupo.Sum(g => g.ValorBaixado ?? 0m);
            var chave = ChaveDoRecebivel(convenio.Id, competencia);
            var titulo = await Dados.PrimeiroAsync(Dados.Consultar<Titulo>().Where(t => t.ChaveDeOrigem == chave), ct).ConfigureAwait(false);
            if (titulo is not null && !titulo.Cancelado)
            {
                titulo.AcrescentarAoValor(valor);
                Auditar("titulo.acrescido", nameof(Titulo), titulo.Id, $"Guias baixadas somadas ao recebível de {nome} ({competencia:MM/yyyy}): + {Moeda(valor)}");
            }
            else
            {
                if (titulo is not null)
                {
                    throw new RegraVioladaException($"O a receber de {nome} do mês {competencia:MM/yyyy} foi cancelado no financeiro: reative-o lá ou fale com o financeiro antes de registrar a guia.", "guias");
                }

                var categoria = await ObterAsync(Dados.Ler<Categoria>().Where(c => c.Id == convenio.CategoriaDeReceitaId), "A categoria de receita do convênio não existe mais: ajuste o convênio.", "categoria", ct).ConfigureAwait(false);
                categoria.ConferirLancamento(NaturezaDaCategoria.Receita);
                var combinado = lote.Data.AddDays(convenio.PrazoDePagamentoEmDias);
                titulo = Titulo.Criar(NaturezaDoTitulo.Receber, convenio.ContraparteId, $"{nome} · competência {competencia:MM/yyyy}", null, categoria.Id, competencia,
                    [new ParcelaPlanejada(valor, combinado, calendario.ProximoDiaUtil(combinado))], null, null, OrigemDoTitulo.LoteDeConvenio, Autor, Agora, chave);
                Dados.Adicionar(titulo);
                Auditar("titulo.lancado", nameof(Titulo), titulo.Id, $"Recebível de {nome} ({competencia:MM/yyyy}) aberto com {Moeda(valor)}, vencimento em {titulo.Parcelas[0].Vencimento:dd/MM/yyyy}");
            }

            foreach (var guia in grupo)
            {
                guia.LigarAoTitulo(titulo.Id);
                Auditar("guia.baixada", nameof(Guia), guia.Id, $"Guia {guia.Numero} registrada no portal com o número {guia.NumeroNoPortal} em {lote.Data:dd/MM/yyyy}: {Moeda(guia.ValorBaixado ?? 0)}");
            }

            titulos.Add(titulo.Id);
        }

        await Dados.SalvarAsync(ct).ConfigureAwait(false);
        return new ResumoDaBaixa(guias.Count, guias.Sum(g => g.ValorBaixado ?? 0m), titulos.Distinct().ToList());
    }

    protected override string FraseDeRepetido(string? indice) =>
        indice?.Contains("NumeroNoPortalPorConvenio", StringComparison.Ordinal) == true
            ? "Este número do portal já está em outra guia do mesmo convênio: confira o número."
            : base.FraseDeRepetido(indice);

    private async Task<Guia> GuiaAsync(Guid id, CancellationToken ct) =>
        await ObterAsync(Dados.Consultar<Guia>().Where(g => g.Id == id), "Guia não encontrada.", null, ct).ConfigureAwait(false);

    /// <summary>Aplica os preços vigentes na data do atendimento e devolve o que falta.</summary>
    private async Task<ConferenciaDaGuia> ConferirAsync(Guia guia, CancellationToken ct)
    {
        var convenio = await ObterAsync(Dados.Ler<ConvenioDeFaturamento>().Where(c => c.Id == guia.ConvenioId), "Convênio da guia não encontrado.", "convenio", ct).ConfigureAwait(false);
        return await ConferenciaCompleta.ConferirAsync(Dados, guia, convenio, Hoje, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// O caso de uso de criar o rascunho, sem gravar: confere os cadastros, numera, aplica o preço vigente, acrescenta a guia e a
    /// trilha a <paramref name="dados"/>. Quem chama grava no MESMO salvamento: o faturamento (<see cref="CriarAsync"/>) e a
    /// recepção, que cria o rascunho quando o atendimento de convênio é marcado atendido (docs/decisoes/recepcao.md). A permissão
    /// é de quem chama. Numeração repetida no salvar (outra guia no mesmo instante) se resolve tentando de novo.
    /// </summary>
    /// <param name="origem">De onde veio o rascunho, para a trilha ("pela recepção, do atendimento de 12/11 às 09:00"); nulo no faturamento.</param>
    internal static async Task<Guia> AdicionarRascunhoAsync(IDadosDoFinanceiro dados, DadosDaGuia d, Autor autor, DateTimeOffset agora, string? origem, CancellationToken ct)
    {
        await ConferirCadastrosAsync(dados, d, exigirConvenioAtivo: true, ct).ConfigureAwait(false);
        var numero = (await dados.PrimeiroAsync(dados.Ler<Guia>().OrderByDescending(g => g.Numero).Select(g => (long?)g.Numero), ct).ConfigureAwait(false) ?? 0) + 1;
        var guia = Guia.Criar(numero, d, autor, agora);
        await ConferenciaCompleta.PrecificarAsync(dados, guia, ct).ConfigureAwait(false);
        dados.Adicionar(guia);
        var resumo = $"Guia {numero} criada: {guia.PacienteNome}, atendimento em {guia.DataDoAtendimento:dd/MM/yyyy}" + (origem is null ? string.Empty : $" ({origem})");
        dados.Adicionar(RegistroDeAuditoria.Novo("guia.criada", nameof(Guia), guia.Id, resumo, null, autor, agora));
        return guia;
    }

    private Task ConferirCadastrosAsync(DadosDaGuia dados, bool exigirConvenioAtivo, CancellationToken ct) =>
        ConferirCadastrosAsync(Dados, dados, exigirConvenioAtivo, ct);

    private static async Task ConferirCadastrosAsync(IDadosDoFinanceiro banco, DadosDaGuia dados, bool exigirConvenioAtivo, CancellationToken ct)
    {
        var convenio = await banco.PrimeiroAsync(banco.Ler<ConvenioDeFaturamento>().Where(c => c.Id == dados.ConvenioId), ct).ConfigureAwait(false)
            ?? throw new NaoEncontradoException("Escolha o convênio (o faturamento dele não está configurado).", "convenio");
        if (!convenio.EhOperadoraAns)
        {
            throw new RegraVioladaException(ConvenioDeFaturamento.FraseSemTiss, "convenio");
        }

        if (exigirConvenioAtivo && convenio.Situacao != SituacaoDoConvenio.Ativo)
        {
            throw new RegraVioladaException(convenio.Situacao == SituacaoDoConvenio.Pausado
                ? "Este convênio está pausado: não aceita guia nova."
                : "Este convênio está encerrado: não aceita guia nova.", "convenio");
        }

        var paciente = await banco.PrimeiroAsync(banco.Ler<Contraparte>().Where(c => c.Id == dados.PacienteId), ct).ConfigureAwait(false)
            ?? throw new NaoEncontradoException("Paciente não encontrado.", "paciente");
        if (paciente.Tipo != TipoDeContraparte.Paciente)
        {
            throw new RegraVioladaException($"{paciente.Nome} não está cadastrado como paciente.", "paciente");
        }
    }
}
