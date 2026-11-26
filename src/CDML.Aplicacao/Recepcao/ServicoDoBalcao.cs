using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Servicos;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Aplicacao.Recepcao;

/// <summary>
/// O pagamento do particular no balcão (docs/decisoes/pagamento-no-balcao.md). A recepção recebe com o valor da tabela já
/// preenchido; o recebimento cria (ou usa) a conta a receber do atendimento e dá a baixa forma a forma — o dinheiro no caixa
/// aberto dela, o PIX e o cartão nas contas que o financeiro definiu — tudo no MESMO salvamento, com a trilha. O caixa abre com o
/// troco e fecha às cegas: a recepção conta sem ver o esperado; a diferença vai para o financeiro conferir. Estorno: a recepção
/// pede, o financeiro estorna.
/// </summary>
public sealed class ServicoDoBalcao(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio, ICalendarioDeDiasUteis calendario, IGeradorDePix geradorDePix)
    : BaseDaRecepcao(dados, usuario, relogio, calendario), IServicoDoBalcao, IContaDoAtendimento, IPagamentoDoAtendimento, IRecebimentoNaVenda
{
    private const string JustificativaCega = "Contagem cega do balcão: a diferença vai para a conferência do financeiro.";

    /// <summary>A chave da conta a receber de um atendimento: um atendimento, uma conta (o banco recusa a segunda).</summary>
    public static string ChaveDoAtendimento(Guid agendamentoId) => $"atendimento:{agendamentoId:N}";

    /// <summary>A chave da conta do EXTRA (o que o médico acrescentou depois de a consulta ter sido paga): uma por atendimento.</summary>
    public static string ChaveDoExtra(Guid agendamentoId) => $"atendimento:{agendamentoId:N}:extra";

    // ───────────── Receber na venda (porta do pacote) ─────────────

    public async Task<decimal> ReceberPrimeiraParcelaSemSalvarAsync(Titulo titulo, FormaNoBalcao forma, bool pixConferido, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(titulo);
        if (!Usuario.Pode(PermissoesDaRecepcao.ReceberNoBalcao) && !Usuario.Pode(PermissoesDoFinanceiro.Receber))
        {
            throw new UnauthorizedAccessException(FraseSemPermissao(PermissoesDaRecepcao.ReceberNoBalcao));
        }

        var config = await Dados.PrimeiroAsync(Dados.Ler<ConfiguracaoDoBalcao>().Where(c => c.Id == ConfiguracaoDoBalcao.IdUnico), ct).ConfigureAwait(false);
        var formasCadastradas = await FormasCadastradasAsync(ct).ConfigureAwait(false);
        var disponivel = Disponibilidade(forma, config, formasCadastradas);
        if (!disponivel.Disponivel) throw new RegraVioladaException(disponivel.Motivo!, "forma");
        if (forma == FormaNoBalcao.Pix && !pixConferido)
        {
            throw new RegraVioladaException("Confira que o PIX foi pago (no celular do paciente ou no aplicativo do banco) e marque a confirmação.", "pixConferido");
        }

        Guid contaId;
        if (forma == FormaNoBalcao.Dinheiro)
        {
            var sessao = await MinhaSessaoDoBalcaoAsync(rastrear: false, ct).ConfigureAwait(false)
                ?? throw new RegraVioladaException(await HaGavetaAsync(ct).ConfigureAwait(false) ? "Abra o seu caixa do balcão para receber em dinheiro." : FraseSemGaveta, "forma");
            contaId = sessao.ContaFinanceiraId;
        }
        else
        {
            contaId = forma == FormaNoBalcao.Pix ? config!.ContaDoPixId!.Value : config!.ContaDosCartoesId!.Value;
        }

        var (_, sessaoDoMovimento) = await PrepararMovimentoAsync(contaId, Hoje, ct, RegrasDoBalcao.Campo(forma)).ConfigureAwait(false);
        var parcela = titulo.Parcelas.OrderBy(p => p.Numero).First();
        var movimento = titulo.Baixar(
            new DadosDaBaixa(parcela.Id, contaId, Hoje, parcela.Valor, 0m, 0m, 0m, formasCadastradas[TipoDaForma(forma)], null, sessaoDoMovimento, null, "Recebido na venda"),
            null, Autor, Agora);
        Dados.Adicionar(movimento);
        Auditar("movimento.baixa", nameof(Titulo), titulo.Id, $"Recebido na venda: {Moeda(parcela.Valor)} em {RegrasDoBalcao.Nome(forma)} · {titulo.Descricao}");
        return parcela.Valor;
    }

    // ───────────── A finalização (porta da Clínica) ─────────────

    public async Task<decimal?> LancarNaFinalizacaoSemSalvarAsync(Guid agendamentoId, CancellationToken ct = default)
    {
        var a = await Dados.PrimeiroAsync(Dados.Ler<Agendamento>().Where(x => x.Id == agendamentoId), ct).ConfigureAwait(false);
        if (a is null || a.ConvenioId is not null || await CobertoPorPacoteAsync(a.Id, ct).ConfigureAwait(false) is not null) return null;
        var preco = await PrecoAsync(a, ct).ConfigureAwait(false);
        var total = await ValorDaTabelaAsync(a, preco, ct).ConfigureAwait(false) ?? 0m;
        if (total <= 0) return null;
        var config = await Dados.PrimeiroAsync(Dados.Ler<ConfiguracaoDoBalcao>().Where(c => c.Id == ConfiguracaoDoBalcao.IdUnico), ct).ConfigureAwait(false);
        if (config?.CategoriaDaReceitaId is not { } categoria) return null; // sem a categoria, o balcão cobra o todo na saída

        var principal = await TituloDoAtendimentoAsync(a.Id, rastrear: true, ct).ConfigureAwait(false);
        // A conta prevista da marcação, ainda sem pagamento: os procedimentos do consultório somam nela (uma cobrança só no balcão).
        if (principal is { Parcelas.Count: 1 } && principal.Parcelas[0].ValorBaixado == 0 && total > principal.ValorTotal)
        {
            var acrescimo = total - principal.ValorTotal;
            principal.AcrescentarAoValor(acrescimo);
            Auditar("titulo.valor", nameof(Titulo), principal.Id, $"Procedimentos do atendimento somados à conta a receber: +{Moeda(acrescimo)} ({principal.Descricao})");
            return acrescimo;
        }

        var chaveDoExtra = ChaveDoExtra(a.Id);
        var extraJa = await Dados.ExisteAsync(Dados.Ler<Titulo>().Where(t => t.ChaveDeOrigem == chaveDoExtra && t.CanceladoEm == null), ct).ConfigureAwait(false);
        decimal valor;
        string chave, referente;
        if (principal is null)
        {
            (valor, chave, referente) = (total, ChaveDoAtendimento(a.Id), Referente(a, preco, await NomeDoProfissionalAsync(a.ProfissionalId, ct).ConfigureAwait(false)));
        }
        else if (!extraJa && total > principal.ValorTotal)
        {
            var extras = await Dados.ListarAsync(Dados.Ler<Dominio.Consultorio.ProcedimentoNoAtendimento>().Where(p => p.AgendamentoId == a.Id && p.Ativo).Select(p => p.Descricao), ct).ConfigureAwait(false);
            (valor, chave, referente) = (total - principal.ValorTotal, chaveDoExtra, $"Extra do atendimento de {a.Data:dd/MM/yyyy}: {string.Join(", ", extras)}");
        }
        else
        {
            return null;
        }

        await ConferirPeriodoAsync(Hoje, "data", ct).ConfigureAwait(false);
        var titulo = Titulo.Criar(NaturezaDoTitulo.Receber, a.PacienteId, referente, null, categoria, a.Data, [new ParcelaPlanejada(valor, Hoje, Hoje)], null, null,
            OrigemDoTitulo.Atendimento, Autor, Agora, chave);
        Dados.Adicionar(titulo);
        Auditar("titulo.lancado", nameof(Titulo), titulo.Id, $"Conta a receber do atendimento lançada na finalização (pendente na saída): {referente}, {Moeda(valor)}");
        return valor;
    }

    // ───────────── A cobrança ─────────────

    /// <summary>
    /// O impedimento de quem está sem o caixa do balcão aberto. É o único que não impede o "Receber agora" de existir: a
    /// confirmação do Agendar mostra o valor e diz para abrir o caixa (ou receber na chegada).
    /// </summary>
    public const string FraseDoCaixaFechado = "Abra o seu caixa do balcão para receber.";

    /// <summary>Sem gaveta, para quem cadastra contas: o "Abrir o caixa" cadastra na hora (dono, 26/11/2026).</summary>
    public const string FraseSemGavetaParaQuemCadastra = "Ainda não há gaveta cadastrada. Cadastre a gaveta agora, no Abrir o caixa (Caixa do balcão).";

    /// <summary>Sem gaveta, para a recepção: quem resolve e onde.</summary>
    public const string FraseSemGavetaParaARecepcao =
        "Ainda não há gaveta cadastrada. Peça a quem administra: Configuração › Cadastros › Contas financeiras › Nova conta, tipo Caixa (dinheiro).";

    public const string NomePadraoDaGaveta = "Gaveta da recepção";
    public const string AcaoSemGaveta = "balcao.sem-gaveta";

    /// <summary>Cadastra conta quem configura o financeiro ou edita cadastros (o Master e o financeiro).</summary>
    private bool PodeCadastrarGaveta => Usuario.Pode(PermissoesDoFinanceiro.Configurar) || Usuario.Pode(PermissoesDoFinanceiro.EditarCadastros);

    private string FraseSemGaveta => PodeCadastrarGaveta ? FraseSemGavetaParaQuemCadastra : FraseSemGavetaParaARecepcao;

    private Task<bool> HaGavetaAsync(CancellationToken ct) =>
        Dados.ExisteAsync(Dados.Ler<ContaFinanceira>().Where(c => c.Tipo == TipoDeContaFinanceira.CaixaFisico && c.Ativa), ct);

    public async Task<CobrancaNoBalcao?> CobrancaAsync(Guid agendamentoId, CancellationToken ct = default)
    {
        ExigirLeitura(PermissoesDaRecepcao.ReceberNoBalcao);
        var a = await Dados.PrimeiroAsync(Dados.Ler<Agendamento>().Where(x => x.Id == agendamentoId), ct).ConfigureAwait(false);
        if (a is null)
        {
            return null;
        }

        var (paciente, _, _) = await PacienteAsync(a.PacienteId, ct).ConfigureAwait(false);
        var profissional = await NomeDoProfissionalAsync(a.ProfissionalId, ct).ConfigureAwait(false);
        var preco = await PrecoAsync(a, ct).ConfigureAwait(false);
        var titulo = await TituloParaReceberAsync(a.Id, rastrear: false, ct).ConfigureAwait(false);
        decimal? emAberto = titulo is null ? null : titulo.Parcelas.Sum(p => p.Saldo);
        var recebido = await Dados.PrimeiroAsync(Dados.Ler<RecebimentoNoBalcao>().Where(r => r.AgendamentoId == a.Id && r.EstornadoEm == null)
            .OrderByDescending(r => r.RecebidoEm).Select(r => (Guid?)r.Id), ct).ConfigureAwait(false);
        var sessao = await MinhaSessaoDoBalcaoAsync(rastrear: false, ct).ConfigureAwait(false);

        string? impedimento = ImpedimentoDoAtendimento(a)
            ?? await CobertoPorPacoteAsync(a.Id, ct).ConfigureAwait(false)
            ?? (emAberto == 0 ? (recebido is null ? "Este atendimento já foi pago (registrado pelo financeiro)." : "Este atendimento já foi recebido.") : null)
            ?? (titulo is { Parcelas.Count: > 1 } ? "Este atendimento tem conta parcelada no financeiro: o recebimento é por lá." : null)
            ?? (sessao is null ? FraseDoCaixaFechado : null);

        var foraDaTabela = Usuario.Pode(PermissoesDaRecepcao.CobrarForaDaTabela);
        var semPreco = preco is null && emAberto is null
            ? $"A tabela do particular não tem preço para {Agendamento.Rotulo(a.Tipo).ToLowerInvariant()} com {profissional}. "
              + (foraDaTabela ? "Informe o valor e o motivo." : "Peça ao financeiro para cadastrar o preço; só quem tem a permissão cobra fora da tabela.")
            : null;

        var config = await Dados.PrimeiroAsync(Dados.Ler<ConfiguracaoDoBalcao>().Where(c => c.Id == ConfiguracaoDoBalcao.IdUnico), ct).ConfigureAwait(false);
        var formasCadastradas = await FormasCadastradasAsync(ct).ConfigureAwait(false);
        var formas = Enum.GetValues<FormaNoBalcao>().Select(f => Disponibilidade(f, config, formasCadastradas)).ToList();
        var pix = (await ConfiguracaoAsync(ct).ConfigureAwait(false)).PixConfigurado;
        return new CobrancaNoBalcao(a.Id, paciente, Referente(a, preco, profissional), profissional, a.Data, await ValorDaTabelaAsync(a, preco, ct).ConfigureAwait(false), semPreco, emAberto,
            emAberto == 0 ? recebido : null, impedimento, foraDaTabela && (titulo is null || ContaPrevistaIntocada(titulo, a.Id)), Usuario.Pode(PermissoesDaRecepcao.DarDesconto), formas, pix,
            a.ConvenioId is null ? RegraDoPagamentoDoParticular.Momento(a.Situacao, a.Data, Hoje) : null)
        {
            Itens = await ItensAsync(a, preco, titulo, ct).ConfigureAwait(false),
            Pacote = (await CoberturaAsync(a.Id, ct).ConfigureAwait(false))?.Frase,
            SemGaveta = sessao is null && !await HaGavetaAsync(ct).ConfigureAwait(false) ? FraseSemGaveta : null,
            SessoesSemHorario = a.ConvenioId is null
                ? (await CDML.Aplicacao.Financeiro.Particular.PacoteQueCobre.ParaMarcarAsync(Dados, a.PacienteId, a.Tipo, a.CodigoDoProcedimento, Hoje, ct).ConfigureAwait(false))?.SemHorario
                : null,
            CaixaDeOutroDia = sessao is { } s && s.DataDeAbertura < Hoje ? s.DataDeAbertura : null,
        };
    }

    /// <summary>A conta prevista da marcação, ainda sem pagamento: o valor fora da tabela (com a permissão) ajusta ela mesma.</summary>
    private static bool ContaPrevistaIntocada(Titulo titulo, Guid agendamentoId) =>
        titulo.Parcelas.Count == 1 && titulo.ChaveDeOrigem == ChaveDoAtendimento(agendamentoId) && titulo.Parcelas[0].ValorBaixado == 0;

    /// <summary>
    /// O atendimento já saiu de um pacote (sessão baixada e não devolvida): o paciente pagou o pacote, então o balcão não cobra
    /// a consulta de novo. Devolver a sessão (com motivo) libera a cobrança.
    /// </summary>
    /// <summary>
    /// A porta da trava "Chamar/Iniciar só com pagamento" (rodada v13; assinatura combinada com o Financeiro CDML): o mesmo critério
    /// do <see cref="CobrancaAsync"/>, só leitura, sem permissão e sem salvar. Nulo: convênio, falta ou cancelado, outro dia, sessão de
    /// pacote, já recebido no balcão, conta do atendimento quitada, ou sem preço na tabela e sem conta. Senão: o saldo da conta do
    /// atendimento ou, sem conta, o valor da tabela (consulta mais procedimentos).
    /// </summary>
    public async Task<decimal?> FaltaReceberParaEntrarAsync(Guid agendamentoId, CancellationToken ct = default)
    {
        var a = await Dados.PrimeiroAsync(Dados.Ler<Agendamento>().Where(x => x.Id == agendamentoId), ct).ConfigureAwait(false);
        if (a is null || a.ConvenioId is not null || a.Data != Hoje || a.Situacao is SituacaoDoAgendamento.Faltou or SituacaoDoAgendamento.Cancelado) return null;
        if (await CobertoPorPacoteAsync(a.Id, ct).ConfigureAwait(false) is not null) return null;
        if (await Dados.ExisteAsync(Dados.Ler<RecebimentoNoBalcao>().Where(r => r.AgendamentoId == a.Id && r.EstornadoEm == null), ct).ConfigureAwait(false)) return null;
        var titulo = await TituloDoAtendimentoAsync(a.Id, rastrear: false, ct).ConfigureAwait(false);
        if (titulo is not null)
        {
            var saldo = titulo.Parcelas.Sum(p => p.Saldo);
            return saldo > 0m ? saldo : null;
        }

        var total = await ValorDaTabelaAsync(a, await PrecoAsync(a, ct).ConfigureAwait(false), ct).ConfigureAwait(false);
        return total is > 0m ? total : null;
    }

    private async Task<string?> CobertoPorPacoteAsync(Guid agendamentoId, CancellationToken ct) =>
        await CoberturaAsync(agendamentoId, ct).ConfigureAwait(false) is { } c
            ? c.SessaoJaBaixada ? $"Coberto pelo pacote {c.Nome}: nada a cobrar no balcão." : $"{c.Frase}: nada a cobrar no balcão; a sessão baixa no atendimento."
            : null;

    /// <summary>O pacote que cobre o atendimento (B55): a sessão já baixada, ou o pacote ativo com saldo (PacoteQueCobre, a regra única).</summary>
    private async Task<CDML.Aplicacao.Financeiro.Particular.CoberturaDoPacote?> CoberturaAsync(Guid agendamentoId, CancellationToken ct)
    {
        var a = await Dados.PrimeiroAsync(Dados.Ler<Agendamento>().Where(x => x.Id == agendamentoId), ct).ConfigureAwait(false);
        return a is null ? null : await CDML.Aplicacao.Financeiro.Particular.PacoteQueCobre.DoAtendimentoAsync(Dados, a, Hoje, ct).ConfigureAwait(false);
    }

    public Task<Resultado<PixDoBalcao>> PixAsync(Guid agendamentoId, decimal valor, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.ReceberNoBalcao, async () =>
        {
            if (valor <= 0 || !Dinheiro.TemDuasCasas(valor))
            {
                throw new RegraVioladaException("Informe o valor em PIX (maior que zero, duas casas).", "pix");
            }

            var config = await ConfiguracaoAsync(ct).ConfigureAwait(false);
            if (!config.PixConfigurado)
            {
                throw new RegraVioladaException("A chave PIX da clínica não está configurada: mostre a chave ao paciente e confira o pagamento no aplicativo do banco.", "pix");
            }

            var gerado = geradorDePix.Gerar(new CobrancaPix(config.ChavePix!, Sem(config.NomeDoRecebedor!, 25), Sem(config.CidadeDoRecebedor!, 15), valor,
                "BALCAO" + agendamentoId.ToString("N")[..19].ToUpperInvariant(), "Atendimento particular"));
            return new PixDoBalcao(valor, gerado.CopiaECola, gerado.QrCodeSvg);
        }, ct);

    public Task<Resultado<ComprovanteDoBalcao>> ReceberAsync(PagamentoNoBalcao pagamento, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.ReceberNoBalcao, async () =>
        {
            ArgumentNullException.ThrowIfNull(pagamento);
            for (var tentativa = 1; ; tentativa++)
            {
                // Duplo clique (ou a resposta perdida e o "receber" de novo): a mesma chave devolve o mesmo comprovante.
                if (await RecebimentoPelaChaveAsync(pagamento.ChaveDeIdempotencia, ct).ConfigureAwait(false) is { } ja)
                {
                    return await MontarAsync(ja, ct).ConfigureAwait(false);
                }

                var recebimento = await PrepararRecebimentoAsync(pagamento, ct).ConfigureAwait(false);
                try
                {
                    await Dados.SalvarAsync(ct).ConfigureAwait(false);
                    return await MontarAsync(recebimento, ct).ConfigureAwait(false);
                }
                catch (RegistroRepetidoException) when (tentativa < 5)
                {
                    // Outro recebimento pegou o mesmo número, ou o mesmo clique chegou duas vezes: refaz desde a leitura.
                    Dados.Descartar();
                }
            }
        }, ct);

    /// <summary>Monta tudo sem salvar: a conta a receber (nova ou a que existe), uma baixa por forma, o recebimento e a trilha.</summary>
    private async Task<RecebimentoNoBalcao> PrepararRecebimentoAsync(PagamentoNoBalcao p, CancellationToken ct)
    {
        var a = await ObterAsync(Dados.Ler<Agendamento>().Where(x => x.Id == p.AgendamentoId), "Atendimento não encontrado: recarregue a fila.", null, ct).ConfigureAwait(false);
        if ((ImpedimentoDoAtendimento(a) ?? await CobertoPorPacoteAsync(a.Id, ct).ConfigureAwait(false)) is { } impedimento)
        {
            throw new RegraVioladaException(impedimento, "atendimento");
        }

        var sessao = await MinhaSessaoDoBalcaoAsync(rastrear: false, ct).ConfigureAwait(false)
            ?? throw new RegraVioladaException(await HaGavetaAsync(ct).ConfigureAwait(false) ? FraseDoCaixaFechado : FraseSemGaveta, "caixa");
        var titulo = await TituloParaReceberAsync(a.Id, rastrear: true, ct).ConfigureAwait(false);
        var preco = await PrecoAsync(a, ct).ConfigureAwait(false);
        var profissional = await NomeDoProfissionalAsync(a.ProfissionalId, ct).ConfigureAwait(false);
        var referente = titulo?.ChaveDeOrigem == ChaveDoExtra(a.Id) ? titulo.Descricao : Referente(a, preco, profissional);

        decimal? sugerido;
        var jaExistia = titulo is not null;
        if (titulo is not null)
        {
            if (titulo.Parcelas.Count > 1)
            {
                throw new RegraVioladaException("Este atendimento tem conta parcelada no financeiro: o recebimento é por lá.", "atendimento");
            }

            sugerido = titulo.Parcelas[0].Saldo;
            if (sugerido == 0)
            {
                throw new RegraVioladaException("Este atendimento já foi recebido.", "atendimento");
            }
        }
        else
        {
            sugerido = await ValorDaTabelaAsync(a, preco, ct).ConfigureAwait(false);
        }

        var valor = p.Valor ?? sugerido ?? throw new RegraVioladaException("A tabela do particular não tem preço para este atendimento: peça ao financeiro para cadastrar.", "valor");
        if (valor != sugerido)
        {
            var prevista = titulo is { Parcelas.Count: 1 } && titulo.ChaveDeOrigem == ChaveDoAtendimento(a.Id) && titulo.Parcelas[0].ValorBaixado == 0;
            if (titulo is not null && !prevista)
            {
                throw new RegraVioladaException($"Este atendimento já tem conta a receber de {Moeda(sugerido!.Value)}: o valor dela vale. Para mudar, fale com o financeiro.", "valor");
            }

            Exigir(PermissoesDaRecepcao.CobrarForaDaTabela);
            if (titulo is not null)
            {
                // A conta prevista da marcação, ainda intocada: o valor fora da tabela ajusta a mesma conta, com motivo e trilha.
                if (string.IsNullOrWhiteSpace(p.Motivo)) throw new RegraVioladaException("Diga o motivo do valor fora da tabela.", "motivo");
                if (valor <= 0) throw new RegraVioladaException("O valor é maior que zero.", "valor");
                var ajuste = valor < sugerido
                    ? titulo.AbaterDoValor(sugerido!.Value - valor, Hoje, titulo.Competencia, "Balcão", a.Id, p.Motivo.Trim(), Autor, Agora)
                    : titulo.DevolverAoValor(valor - sugerido!.Value, Hoje, titulo.Competencia, "Balcão", a.Id, p.Motivo.Trim(), Autor, Agora);
                Dados.Adicionar(ajuste);
            }
        }

        if (p.Desconto != 0)
        {
            Exigir(PermissoesDaRecepcao.DarDesconto);
        }

        var partes = RegrasDoBalcao.ConferirPagamento(valor, p.Desconto, p.Formas);
        if (partes.Any(x => x.Forma == FormaNoBalcao.Pix) && !p.PixConferido)
        {
            throw new RegraVioladaException("Confira que o PIX foi pago (no celular do paciente ou no aplicativo do banco) e marque a confirmação.", "pixConferido");
        }

        var config = await Dados.PrimeiroAsync(Dados.Ler<ConfiguracaoDoBalcao>().Where(c => c.Id == ConfiguracaoDoBalcao.IdUnico), ct).ConfigureAwait(false);
        var formasCadastradas = await FormasCadastradasAsync(ct).ConfigureAwait(false);
        await ConferirPeriodoAsync(Hoje, "data", ct).ConfigureAwait(false);

        var chave = ChaveDoAtendimento(a.Id);
        if (titulo is null)
        {
            var categoria = config?.CategoriaDaReceitaId
                ?? throw new RegraVioladaException("O financeiro ainda não definiu a categoria da receita do particular (Configuração > Tabela do particular).", "atendimento");
            await ValidacaoDeCadastros.ConferirAsync(Dados, NaturezaDoTitulo.Receber, a.PacienteId, categoria, null, ct).ConfigureAwait(false);
            await ConferirPeriodoAsync(a.Data, "data", ct).ConfigureAwait(false);
            titulo = Titulo.Criar(NaturezaDoTitulo.Receber, a.PacienteId, referente, null, categoria, a.Data, [new ParcelaPlanejada(valor, Hoje, Hoje)], null, null,
                OrigemDoTitulo.Atendimento, Autor, Agora, chave);
            Dados.Adicionar(titulo);
            Auditar("titulo.lancado", nameof(Titulo), titulo.Id, $"Conta a receber do atendimento lançada no balcão: {referente}, {Moeda(valor)}");
        }

        var parcela = titulo.Parcelas[0];
        var baixas = new List<(ParteConferida, Guid)>(partes.Count);
        foreach (var parte in partes)
        {
            var disponivel = Disponibilidade(parte.Forma, config, formasCadastradas);
            if (!disponivel.Disponivel)
            {
                throw new RegraVioladaException(disponivel.Motivo!, RegrasDoBalcao.Campo(parte.Forma));
            }

            var contaId = parte.Forma switch
            {
                FormaNoBalcao.Dinheiro => sessao.ContaFinanceiraId,
                FormaNoBalcao.Pix => config!.ContaDoPixId!.Value,
                _ => config!.ContaDosCartoesId!.Value,
            };

            // A mesma porta de entrada de dinheiro do financeiro: conta ativa, mês aberto e, no dinheiro, o caixa DELA aberto.
            var (_, sessaoDoMovimento) = await PrepararMovimentoAsync(contaId, Hoje, ct, RegrasDoBalcao.Campo(parte.Forma)).ConfigureAwait(false);
            var movimento = titulo.Baixar(
                new DadosDaBaixa(parcela.Id, contaId, Hoje, parte.Principal, 0m, 0m, parte.Desconto, formasCadastradas[TipoDaForma(parte.Forma)], null,
                    sessaoDoMovimento, null, ObservacaoDaBaixa(parte)),
                null, Autor, Agora);
            Dados.Adicionar(movimento);
            baixas.Add((parte, movimento.Id));
        }

        var numero = (await Dados.PrimeiroAsync(Dados.Ler<RecebimentoNoBalcao>().OrderByDescending(r => r.Numero).Select(r => (long?)r.Numero), ct).ConfigureAwait(false) ?? 0) + 1;
        var recebimento = RecebimentoNoBalcao.Registrar(numero, a.Id, a.PacienteId, titulo.Id, sessao.Id, referente, sugerido,
            valor, p.Desconto, p.Motivo, baixas, p.ChaveDeIdempotencia, Hoje, Autor, Agora);
        Dados.Adicionar(recebimento);
        var (paciente, _, _) = await PacienteAsync(a.PacienteId, ct).ConfigureAwait(false);
        Auditar("balcao.recebido", nameof(RecebimentoNoBalcao), recebimento.Id,
            $"Recebido no balcão (comprovante {recebimento.NumeroFormatado}): {paciente}, {referente}, {Moeda(recebimento.Total)} em {Formas(recebimento.Partes.Select(x => x.Forma))}"
            + (p.Desconto > 0 ? $", com desconto de {Moeda(p.Desconto)}" : string.Empty)
            + (recebimento.ValorDaTabela is { } tabela && tabela != valor ? $", fora da tabela ({Moeda(tabela)})" : recebimento.ValorDaTabela is null ? ", sem preço na tabela" : string.Empty),
            recebimento.Motivo);
        return recebimento;
    }

    public async Task<ComprovanteDoBalcao?> ComprovanteAsync(Guid recebimentoId, CancellationToken ct = default)
    {
        var financeiro = Usuario.Pode(PermissoesDoFinanceiro.Ver);
        if (!financeiro)
        {
            ExigirLeitura(PermissoesDaRecepcao.ReceberNoBalcao);
        }

        var r = await Dados.PrimeiroAsync(Dados.Ler<RecebimentoNoBalcao>().Where(x => x.Id == recebimentoId), ct).ConfigureAwait(false);

        // A recepção reabre só o que ELA recebeu HOJE (decisão do dono): outro dia ou outra pessoa é "não encontrado".
        if (r is null || (!financeiro && (r.RecebidoPorId != Usuario.Id || r.Data != Hoje)))
        {
            return null;
        }

        return await MontarAsync(r, ct).ConfigureAwait(false);
    }

    // ───────────── O caixa do balcão ─────────────

    public async Task<TurnoNoBalcao> TurnoAsync(CancellationToken ct = default)
    {
        if (!Usuario.Pode(PermissoesDaRecepcao.ReceberNoBalcao))
        {
            ExigirLeitura(PermissoesDaRecepcao.AbrirFecharCaixaDoBalcao);
        }

        var eu = Usuario.Id;
        var minhas = await Dados.ListarAsync(
            from c in Dados.Ler<CaixaDoBalcao>().Where(c => c.OperadorId == eu && (c.FechadoEm == null || c.Data == Hoje))
            join s in Dados.Ler<SessaoDeCaixa>() on c.Id equals s.Id
            join g in Dados.Ler<ContaFinanceira>() on s.ContaFinanceiraId equals g.Id
            select new { c.Id, c.AbertoEm, c.FechadoEm, Gaveta = g.Nome }, ct).ConfigureAwait(false);
        var aberta = minhas.Where(m => m.FechadoEm is null).OrderByDescending(m => m.AbertoEm).FirstOrDefault();
        var fechada = minhas.Where(m => m.FechadoEm is not null).OrderByDescending(m => m.FechadoEm).FirstOrDefault();

        var gavetas = await Dados.ListarAsync(Dados.Ler<ContaFinanceira>().Where(c => c.Tipo == TipoDeContaFinanceira.CaixaFisico && c.Ativa).OrderBy(c => c.Nome)
            .Select(c => new { c.Id, c.Nome }), ct).ConfigureAwait(false);
        var ids = gavetas.Select(g => g.Id).ToList();
        var abertas = (await Dados.ListarAsync(Dados.Ler<SessaoDeCaixa>().Where(s => s.FechadaEm == null && ids.Contains(s.ContaFinanceiraId))
            .Select(s => new { s.ContaFinanceiraId, s.OperadorNome }), ct).ConfigureAwait(false)).ToDictionary(s => s.ContaFinanceiraId, s => s.OperadorNome);

        var meus = await Dados.ListarAsync(
            from r in Dados.Ler<RecebimentoNoBalcao>().Where(r => r.RecebidoPorId == eu && r.Data == Hoje)
            join c in Dados.Ler<Contraparte>() on r.PacienteId equals c.Id
            join f in Dados.Ler<Paciente>() on r.PacienteId equals f.Id into fichas
            from f in fichas.DefaultIfEmpty()
            select new { R = r, c.Nome, NomeSocial = f == null ? null : f.NomeSocial }, ct).ConfigureAwait(false);

        var estado = aberta is not null ? EstadoDoCaixaDoBalcao.Aberto : fechada is not null ? EstadoDoCaixaDoBalcao.FechadoHoje : EstadoDoCaixaDoBalcao.NaoAberto;
        var atual = aberta ?? fechada;
        return new TurnoNoBalcao(estado, atual?.Gaveta, atual?.AbertoEm, aberta is null ? fechada?.FechadoEm : null,
            gavetas.Select(g => new GavetaDoBalcao(g.Id, g.Nome, abertas.GetValueOrDefault(g.Id))).ToList(),
            meus.OrderByDescending(m => m.R.RecebidoEm).Select(m => new RecebimentoDoTurno(m.R.Id, m.R.Numero, m.R.NumeroFormatado, m.R.RecebidoEm,
                Paciente.NomeParaChamar(m.Nome, m.NomeSocial), m.R.Referente, m.R.Total, Formas(m.R.Partes.Select(x => x.Forma)),
                m.R.Estornado ? SituacaoDoRecebimento.Estornado : m.R.EstornoPedido ? SituacaoDoRecebimento.EstornoPedido : SituacaoDoRecebimento.Recebido)).ToList())
        {
            PodeCadastrarGaveta = PodeCadastrarGaveta,
        };
    }

    public Task<Resultado<Guid>> AbrirCaixaAsync(Guid? gavetaId, decimal contado, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.AbrirFecharCaixaDoBalcao, async () =>
        {
            var gavetas = await Dados.ListarAsync(Dados.Ler<ContaFinanceira>().Where(c => c.Tipo == TipoDeContaFinanceira.CaixaFisico && c.Ativa), ct).ConfigureAwait(false);
            if (gavetas.Count == 0)
            {
                // Dono, 26/11/2026: quem cadastra, cadastra na hora (CadastrarGavetaEAbrirAsync); a recepção sabe quem resolve, e quem
                // cadastra recebe o aviso no sino (a tentativa fica na trilha, gravada antes da recusa).
                if (!PodeCadastrarGaveta)
                {
                    Auditar(AcaoSemGaveta, nameof(ContaFinanceira), null, $"{Autor.Nome} tentou abrir o caixa do balcão: falta cadastrar a gaveta");
                    await Dados.SalvarAsync(ct).ConfigureAwait(false);
                }

                throw new RegraVioladaException(FraseSemGaveta, "gaveta");
            }

            var conta = gavetaId is { } id
                ? gavetas.FirstOrDefault(g => g.Id == id) ?? throw new RegraVioladaException("Gaveta não encontrada: escolha de novo.", "gaveta")
                : gavetas.Count == 1 ? gavetas[0] : throw new RegraVioladaException("Escolha a gaveta que você vai usar.", "gaveta");
            return await AbrirNaGavetaSemSalvarAsync(conta, contado, ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado<Guid>> CadastrarGavetaEAbrirAsync(string? nome, decimal contado, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.AbrirFecharCaixaDoBalcao, async () =>
        {
            if (!PodeCadastrarGaveta)
            {
                throw new RegraVioladaException(FraseSemGavetaParaARecepcao, "gaveta"); // quem não cadastra conta sabe quem resolve
            }

            if (await HaGavetaAsync(ct).ConfigureAwait(false))
            {
                throw new RegraVioladaException("Já há gaveta cadastrada: abra o caixa nela.", "gaveta");
            }

            if (contado < 0 || !Dinheiro.TemDuasCasas(contado))
            {
                throw new RegraVioladaException("Conte o troco da gaveta e informe o valor (zero ou mais, duas casas).", "contado");
            }

            // O saldo inicial é o troco contado: o caixa abre sem diferença (o esperado é o que está na gaveta agora).
            var conta = ContaFinanceira.Criar(string.IsNullOrWhiteSpace(nome) ? NomePadraoDaGaveta : nome, TipoDeContaFinanceira.CaixaFisico, contado, Hoje, Agora);
            Dados.Adicionar(conta);
            Auditar("conta.criada", nameof(ContaFinanceira), conta.Id,
                $"Gaveta {conta.Nome} (Caixa em dinheiro) cadastrada na hora, ao abrir o caixa do balcão, com saldo inicial de {Moeda(contado)} em {Hoje:dd/MM/yyyy}");
            return await AbrirNaGavetaSemSalvarAsync(conta, contado, ct).ConfigureAwait(false);
        }, ct);

    public async Task<GavetaPedida?> GavetaPedidaAsync(CancellationToken ct = default)
    {
        if (!PodeCadastrarGaveta || await HaGavetaAsync(ct).ConfigureAwait(false)) return null;
        var desde = Agora.AddDays(-7);
        var ultima = await Dados.PrimeiroAsync(Dados.Ler<RegistroDeAuditoria>().Where(r => r.Acao == AcaoSemGaveta && r.Momento >= desde).OrderByDescending(r => r.Momento)
            .Select(r => new { r.UsuarioNome, r.Momento }), ct).ConfigureAwait(false);
        return ultima is null ? null : new GavetaPedida(ultima.UsuarioNome, ultima.Momento);
    }

    /// <summary>Abre o caixa do balcão na gaveta, sem salvar até o fim: a sessão, a diferença da abertura cega e a trilha.</summary>
    private async Task<Guid> AbrirNaGavetaSemSalvarAsync(ContaFinanceira conta, decimal contado, CancellationToken ct)
    {
        conta.ConferirMovimento(Hoje);
        await ConferirPeriodoAsync(Hoje, "data", ct).ConfigureAwait(false);
        var aberta = await Dados.PrimeiroAsync(Dados.Ler<SessaoDeCaixa>().Where(s => s.FechadaEm == null && (s.ContaFinanceiraId == conta.Id || s.OperadorId == Usuario.Id)), ct).ConfigureAwait(false);
        if (aberta is not null)
        {
            throw new RegraVioladaException(
                aberta.OperadorId == Usuario.Id
                    ? "Você já tem um caixa aberto: feche-o antes de abrir outro."
                    : $"Esta gaveta está aberta por {aberta.OperadorNome}: ela precisa fechar antes.",
                "gaveta");
        }

        if (contado < 0 || !Dinheiro.TemDuasCasas(contado))
        {
            throw new RegraVioladaException("Conte o troco da gaveta e informe o valor (zero ou mais, duas casas).", "contado");
        }

        // Abertura cega: a recepção não vê o que deveria haver na gaveta. A diferença, se houver, vira diferença de caixa
        // (o saldo fica verdadeiro) e vai para a conferência do financeiro.
        var esperado = await SaldoAsync(conta, ct).ConfigureAwait(false);
        var sessao = SessaoDeCaixa.Abrir(conta.Id, Autor, esperado, contado, contado == esperado ? null : JustificativaCega, Hoje, Agora);
        Dados.Adicionar(sessao);
        Dados.Adicionar(CaixaDoBalcao.Abrir(sessao.Id, Autor, Hoje, Agora));
        if (sessao.DiferencaNaAbertura != 0)
        {
            var categoria = await CategoriaDoPapelAsync(PapelDaCategoria.DiferencaDeCaixa, ct).ConfigureAwait(false);
            Dados.Adicionar(Movimento.DeDiferencaDeCaixa(conta.Id, Hoje, sessao.DiferencaNaAbertura, categoria, sessao.Id, JustificativaCega + " (na abertura)", Autor, Agora));
        }

        Auditar("balcao.caixa-aberto", nameof(SessaoDeCaixa), sessao.Id,
            $"Caixa do balcão {conta.Nome} aberto por {Autor.Nome} com {Moeda(contado)} contados às cegas"
            + (sessao.DiferencaNaAbertura != 0 ? $" (esperado {Moeda(esperado)}, diferença {Moeda(sessao.DiferencaNaAbertura)} a conferir)" : string.Empty));
        await Dados.SalvarAsync(ct).ConfigureAwait(false);
        return sessao.Id;
    }

    public Task<Resultado> FecharCaixaAsync(ContagemDoCaixa contado, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.AbrirFecharCaixaDoBalcao, async () =>
        {
            ArgumentNullException.ThrowIfNull(contado);
            var sessao = await MinhaSessaoDoBalcaoAsync(rastrear: true, ct).ConfigureAwait(false)
                ?? throw new RegraVioladaException("Você não tem caixa do balcão aberto.", "caixa");
            var caixa = await ObterAsync(Dados.Consultar<CaixaDoBalcao>().Where(c => c.Id == sessao.Id), "Caixa do balcão não encontrado.", "caixa", ct).ConfigureAwait(false);
            RegrasDoBalcao.ConferirContagem(contado);
            var conta = await ObterAsync(Dados.Ler<ContaFinanceira>().Where(c => c.Id == sessao.ContaFinanceiraId), "Gaveta não encontrada.", "caixa", ct).ConfigureAwait(false);
            await ConferirPeriodoAsync(Hoje, "data", ct).ConfigureAwait(false);

            var esperado = await EsperadoAsync(sessao, conta, ct).ConfigureAwait(false);
            var diferenca = sessao.Fechar(esperado.Dinheiro, contado.Dinheiro, contado.Dinheiro == esperado.Dinheiro ? null : JustificativaCega, Autor, Agora);
            if (diferenca != 0)
            {
                var categoria = await CategoriaDoPapelAsync(PapelDaCategoria.DiferencaDeCaixa, ct).ConfigureAwait(false);
                Dados.Adicionar(Movimento.DeDiferencaDeCaixa(conta.Id, Hoje, diferenca, categoria, sessao.Id, JustificativaCega, Autor, Agora));
            }

            caixa.FecharCego(contado, esperado, Autor, Agora);
            var dif = caixa.Diferenca!;
            Auditar("balcao.caixa-fechado", nameof(SessaoDeCaixa), sessao.Id,
                $"Caixa do balcão {conta.Nome} fechado às cegas por {Autor.Nome}: contado {Moeda(contado.Total)}, esperado {Moeda(esperado.Total)}"
                + (dif.Zerada ? ", sem diferença" : $", diferença de {Moeda(dif.Total)} a conferir pelo financeiro"));
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> PedirEstornoAsync(Guid recebimentoId, string? motivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDaRecepcao.ReceberNoBalcao, async () =>
        {
            var r = await ObterAsync(Dados.Consultar<RecebimentoNoBalcao>().Where(x => x.Id == recebimentoId), "Recebimento não encontrado: recarregue a lista.", null, ct).ConfigureAwait(false);
            r.PedirEstorno(motivo, Autor, Agora);
            Auditar("balcao.estorno-pedido", nameof(RecebimentoNoBalcao), r.Id, $"Estorno do comprovante {r.NumeroFormatado} pedido por {Autor.Nome}", r.MotivoDoPedidoDeEstorno);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    // ───────────── O financeiro confere e estorna ─────────────

    public async Task<ConferenciaDoBalcao> ConferenciaAsync(CancellationToken ct = default)
    {
        ExigirVer();
        var caixas = await Dados.ListarAsync(
            from c in Dados.Ler<CaixaDoBalcao>().Where(c => c.FechadoEm != null && c.ConferidoEm == null)
            join s in Dados.Ler<SessaoDeCaixa>() on c.Id equals s.Id
            join g in Dados.Ler<ContaFinanceira>() on s.ContaFinanceiraId equals g.Id
            select new { C = c, s.ContadoNaAbertura, s.SaldoEsperadoNaAbertura, Gaveta = g.Nome }, ct).ConfigureAwait(false);
        var sessoes = caixas.Select(c => c.C.Id).ToList();
        var porSessao = (await Dados.ListarAsync(Dados.Ler<RecebimentoNoBalcao>().Where(r => sessoes.Contains(r.SessaoDeCaixaId)).Select(r => r.SessaoDeCaixaId), ct).ConfigureAwait(false))
            .GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count());
        var fechamentos = caixas.OrderByDescending(c => c.C.FechadoEm).Select(c => new FechamentoParaConferir(c.C.Id, c.C.OperadorNome, c.Gaveta, c.C.Data, c.C.AbertoEm,
            c.C.FechadoEm!.Value, c.ContadoNaAbertura, c.ContadoNaAbertura - c.SaldoEsperadoNaAbertura,
            Enum.GetValues<FormaNoBalcao>().Select(f => new LinhaDoFechamentoCego(f, c.C.Esperado!.De(f), c.C.Contado!.De(f))).ToList(),
            porSessao.GetValueOrDefault(c.C.Id))).ToList();

        var pedidos = await Dados.ListarAsync(
            from r in Dados.Ler<RecebimentoNoBalcao>().Where(r => r.EstornoPedidoEm != null && r.EstornadoEm == null)
            join c in Dados.Ler<Contraparte>() on r.PacienteId equals c.Id
            select new { R = r, c.Nome }, ct).ConfigureAwait(false);
        return new ConferenciaDoBalcao(fechamentos, pedidos.OrderBy(p => p.R.EstornoPedidoEm).Select(p => new PedidoDeEstornoNoBalcao(p.R.Id, p.R.NumeroFormatado, p.Nome,
            p.R.Referente, p.R.Total, Formas(p.R.Partes.Select(x => x.Forma)), p.R.RecebidoEm, p.R.RecebidoPorNome, p.R.EstornoPedidoEm!.Value, p.R.MotivoDoPedidoDeEstorno ?? string.Empty,
            p.R.Partes.Any(x => x.Forma == FormaNoBalcao.Dinheiro))).ToList());
    }

    public Task<Resultado> ConferirFechamentoAsync(Guid sessaoId, string? observacao, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.OperarCaixa, async () =>
        {
            var caixa = await ObterAsync(Dados.Consultar<CaixaDoBalcao>().Where(c => c.Id == sessaoId), "Fechamento não encontrado: recarregue a lista.", null, ct).ConfigureAwait(false);
            caixa.Conferir(observacao, Autor, Agora);
            Auditar("balcao.fechamento-conferido", nameof(SessaoDeCaixa), caixa.Id,
                $"Fechamento cego do caixa de {caixa.OperadorNome} ({caixa.Data:dd/MM/yyyy}) conferido" + (caixa.Diferenca!.Zerada ? ", sem diferença" : $", diferença de {Moeda(caixa.Diferenca.Total)}"),
                caixa.ObservacaoDaConferencia);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    public Task<Resultado> EstornarAsync(Guid recebimentoId, string? motivo, CancellationToken ct = default) =>
        ExecutarAsync(PermissoesDoFinanceiro.Estornar, async () =>
        {
            var r = await ObterAsync(Dados.Consultar<RecebimentoNoBalcao>().Where(x => x.Id == recebimentoId), "Recebimento não encontrado: recarregue a lista.", null, ct).ConfigureAwait(false);
            r.RegistrarEstorno(motivo, Autor, Agora);
            var titulo = await ObterAsync(Dados.Consultar<Titulo>().Where(t => t.Id == r.TituloId), "Conta do recebimento não encontrada.", null, ct).ConfigureAwait(false);
            var ids = r.Partes.Select(x => x.MovimentoId).ToList();
            var movimentos = await Dados.ListarAsync(Dados.Consultar<Movimento>().Where(m => ids.Contains(m.Id)), ct).ConfigureAwait(false);
            foreach (var m in movimentos.Where(m => m.Vivo))
            {
                var conta = await ObterAsync(Dados.Ler<ContaFinanceira>().Where(c => c.Id == m.ContaFinanceiraId), "Conta do movimento não encontrada.", null, ct).ConfigureAwait(false);
                Guid? sessaoDoEstorno;
                var doTurno = conta.Tipo == TipoDeContaFinanceira.CaixaFisico
                    ? await Dados.PrimeiroAsync(Dados.Ler<SessaoDeCaixa>().Where(s => s.Id == r.SessaoDeCaixaId && s.FechadaEm == null && s.ContaFinanceiraId == conta.Id), ct).ConfigureAwait(false)
                    : null;
                if (doTurno is not null)
                {
                    // O caixa do turno ainda está aberto: o dinheiro volta ao paciente pela mesma gaveta (o financeiro autoriza; a
                    // recepção entrega). É a única entrada numa gaveta que não é do próprio operador, e só para estorno.
                    conta.ConferirMovimento(Hoje);
                    await ConferirPeriodoAsync(Hoje, "data", ct).ConfigureAwait(false);
                    sessaoDoEstorno = doTurno.Id;
                }
                else
                {
                    (_, sessaoDoEstorno) = await PrepararMovimentoAsync(conta.Id, Hoje, ct, "recebimento").ConfigureAwait(false);
                }

                Dados.Adicionar(titulo.EstornarBaixa(m, r.MotivoDoEstorno!, Hoje, sessaoDoEstorno, Autor, Agora));
            }

            // Horário já cancelado (ou falta): devolvido o dinheiro, a conta do atendimento sai junto (ContaDoAgendamento), com a trilha.
            if (await Dados.PrimeiroAsync(Dados.Consultar<Agendamento>().Where(x => x.Id == r.AgendamentoId), ct).ConfigureAwait(false) is { } agendamento)
            {
                await AlinharContaDoAtendimentoAsync(agendamento, ct).ConfigureAwait(false);
            }

            Auditar("balcao.estornado", nameof(RecebimentoNoBalcao), r.Id,
                $"Comprovante {r.NumeroFormatado} estornado ({Moeda(r.Total)} em {Formas(r.Partes.Select(x => x.Forma))}); a conta a receber do atendimento volta a ficar em aberto",
                r.MotivoDoEstorno);
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }, ct);

    // ───────────── Apoio ─────────────

    /// <summary>Por que este atendimento não se recebe no balcão agora; nulo quando pode.</summary>
    private string? ImpedimentoDoAtendimento(Agendamento a) =>
        a.ConvenioId is not null ? "Atendimento de convênio: não se cobra no balcão (vai para o faturamento)."
        // Particular paga ao MARCAR ou na CHEGADA, nunca depois da consulta (dono, 19/11/2026, rodada v13); o que sobra depois
        // (o extra do médico) é pendência na saída. A regra mora em RegraDoPagamentoDoParticular.
        : RegraDoPagamentoDoParticular.Impedimento(a.Situacao, a.Data, Hoje);

    /// <summary>O caixa do balcão aberto da pessoa logada (a sessão de caixa que tem o <see cref="CaixaDoBalcao"/>); nulo se não há.</summary>
    private async Task<SessaoDeCaixa?> MinhaSessaoDoBalcaoAsync(bool rastrear, CancellationToken ct)
    {
        var eu = Usuario.Id;
        var id = await Dados.PrimeiroAsync(
            from s in Dados.Ler<SessaoDeCaixa>().Where(s => s.OperadorId == eu && s.FechadaEm == null)
            join c in Dados.Ler<CaixaDoBalcao>() on s.Id equals c.Id
            select (Guid?)s.Id, ct).ConfigureAwait(false);
        return id is null ? null : await Dados.PrimeiroAsync((rastrear ? Dados.Consultar<SessaoDeCaixa>() : Dados.Ler<SessaoDeCaixa>()).Where(s => s.Id == id), ct).ConfigureAwait(false);
    }

    /// <summary>
    /// A conta que o balcão recebe agora: a do atendimento enquanto tem saldo; paga, a do extra (se a finalização lançou). Sem
    /// saldo em nenhuma, devolve a do atendimento (o "já foi recebido").
    /// </summary>
    private async Task<Titulo?> TituloParaReceberAsync(Guid agendamentoId, bool rastrear, CancellationToken ct)
    {
        var principal = await TituloDoAtendimentoAsync(agendamentoId, rastrear, ct).ConfigureAwait(false);
        if (principal is null || principal.Parcelas.Sum(p => p.Saldo) > 0) return principal;
        var chave = ChaveDoExtra(agendamentoId);
        var extra = await Dados.PrimeiroAsync((rastrear ? Dados.Consultar<Titulo>() : Dados.Ler<Titulo>()).Where(t => t.ChaveDeOrigem == chave && t.CanceladoEm == null), ct).ConfigureAwait(false);
        return extra is { } e && e.Parcelas.Sum(p => p.Saldo) > 0 ? e : principal;
    }

    /// <summary>O que se cobra, item a item: a consulta e os procedimentos do médico; na conta do extra, só os procedimentos.</summary>
    private async Task<IReadOnlyList<ItemDaCobranca>> ItensAsync(Agendamento a, PrecoDoParticular? preco, Titulo? titulo, CancellationToken ct)
    {
        var procedimentos = await Dados.ListarAsync(Dados.Ler<Dominio.Consultorio.ProcedimentoNoAtendimento>().Where(p => p.AgendamentoId == a.Id && p.Ativo)
            .OrderBy(p => p.MarcadoEm).Select(p => new ItemDaCobranca(p.Descricao, p.Valor)), ct).ConfigureAwait(false);
        if (titulo?.ChaveDeOrigem == ChaveDoExtra(a.Id) || preco is null) return procedimentos;
        return [new ItemDaCobranca(preco.Descricao, preco.Valor), .. procedimentos];
    }

    private Task<Titulo?> TituloDoAtendimentoAsync(Guid agendamentoId, bool rastrear, CancellationToken ct)
    {
        var chave = ChaveDoAtendimento(agendamentoId);
        return Dados.PrimeiroAsync((rastrear ? Dados.Consultar<Titulo>() : Dados.Ler<Titulo>()).Where(t => t.ChaveDeOrigem == chave && t.CanceladoEm == null), ct);
    }

    // O preço, o valor e a descrição da conta moram em ContaDoAgendamento: a marcação e o balcão contam igual.
    private Task<decimal?> ValorDaTabelaAsync(Agendamento a, PrecoDoParticular? preco, CancellationToken ct) => ContaDoAgendamento.ValorDaTabelaAsync(Dados, a, preco, ct);

    private Task<PrecoDoParticular?> PrecoAsync(Agendamento a, CancellationToken ct) => ContaDoAgendamento.PrecoAsync(Dados, a, ct);

    private static string Referente(Agendamento a, PrecoDoParticular? preco, string profissional) => ContaDoAgendamento.Referente(a, preco, profissional);

    private Task<string> NomeDoProfissionalAsync(Guid id, CancellationToken ct) => ContaDoAgendamento.NomeDoProfissionalAsync(Dados, id, ct);

    /// <summary>O nome para chamar, o nome civil (o do comprovante) e o CPF, se houver.</summary>
    private async Task<(string ParaChamar, string Civil, string? Documento)> PacienteAsync(Guid id, CancellationToken ct)
    {
        var c = await ObterAsync(Dados.Ler<Contraparte>().Where(x => x.Id == id), "Paciente não encontrado.", null, ct).ConfigureAwait(false);
        var social = await Dados.PrimeiroAsync(Dados.Ler<Paciente>().Where(x => x.Id == id).Select(x => x.NomeSocial), ct).ConfigureAwait(false);
        return (Paciente.NomeParaChamar(c.Nome, social), c.Nome, c.TipoDeDocumento == TipoDeDocumento.Cpf ? c.Documento : null);
    }

    /// <summary>As formas de pagamento cadastradas no financeiro (ativas), pelo tipo: o balcão usa a primeira de cada tipo.</summary>
    private async Task<Dictionary<TipoDeFormaDePagamento, Guid>> FormasCadastradasAsync(CancellationToken ct) =>
        (await Dados.ListarAsync(Dados.Ler<FormaDePagamento>().Where(f => f.Ativa).OrderBy(f => f.Nome).Select(f => new { f.Tipo, f.Id }), ct).ConfigureAwait(false))
            .GroupBy(f => f.Tipo).ToDictionary(g => g.Key, g => g.First().Id);

    private static FormaDisponivel Disponibilidade(FormaNoBalcao forma, ConfiguracaoDoBalcao? config, Dictionary<TipoDeFormaDePagamento, Guid> cadastradas)
    {
        if (!cadastradas.ContainsKey(TipoDaForma(forma)))
        {
            return new(forma, false, $"A forma \"{RegrasDoBalcao.Nome(forma)}\" não está cadastrada (ou está desativada) no financeiro.");
        }

        return forma switch
        {
            FormaNoBalcao.Pix when config?.ContaDoPixId is null => new(forma, false, "O financeiro ainda não definiu a conta do PIX do balcão."),
            FormaNoBalcao.CartaoDeDebito or FormaNoBalcao.CartaoDeCredito when config?.ContaDosCartoesId is null => new(forma, false, "O financeiro ainda não definiu a conta dos cartões do balcão."),
            _ => new(forma, true, null),
        };
    }

    private static TipoDeFormaDePagamento TipoDaForma(FormaNoBalcao forma) => forma switch
    {
        FormaNoBalcao.Dinheiro => TipoDeFormaDePagamento.Dinheiro,
        FormaNoBalcao.Pix => TipoDeFormaDePagamento.Pix,
        FormaNoBalcao.CartaoDeDebito => TipoDeFormaDePagamento.CartaoDeDebito,
        _ => TipoDeFormaDePagamento.CartaoDeCredito,
    };

    private static string? ObservacaoDaBaixa(ParteConferida p) => p.Forma switch
    {
        FormaNoBalcao.Dinheiro when p.Troco is > 0 => $"Balcão · entregue {Moeda(p.Entregue!.Value)}, troco {Moeda(p.Troco.Value)}",
        FormaNoBalcao.CartaoDeCredito => $"Balcão · crédito em {p.Parcelas}x" + (p.Autorizacao is { } a ? $" · autorização {a}" : string.Empty),
        FormaNoBalcao.CartaoDeDebito => "Balcão · débito" + (p.Autorizacao is { } a ? $" · autorização {a}" : string.Empty),
        _ => "Balcão",
    };

    public static string Formas(IEnumerable<FormaNoBalcao> formas) => string.Join(" + ", formas.Select(f => f switch
    {
        FormaNoBalcao.Dinheiro => "Dinheiro",
        FormaNoBalcao.Pix => "PIX",
        FormaNoBalcao.CartaoDeDebito => "Débito",
        _ => "Crédito",
    }));

    private Task<RecebimentoNoBalcao?> RecebimentoPelaChaveAsync(Guid chave, CancellationToken ct) =>
        Dados.PrimeiroAsync(Dados.Ler<RecebimentoNoBalcao>().Where(r => r.ChaveDeIdempotencia == chave), ct);

    private async Task<decimal> SaldoAsync(ContaFinanceira conta, CancellationToken ct) =>
        conta.SaldoInicial + await Dados.SomarAsync(Dados.Ler<Movimento>().Where(m => m.ContaFinanceiraId == conta.Id).Select(m => m.Valor), ct).ConfigureAwait(false);

    /// <summary>
    /// O esperado do turno, forma a forma: em dinheiro, o saldo da gaveta (troco + entradas − saídas, como no caixa do dia); no
    /// PIX e nos cartões, a soma das formas dos recebimentos do turno que não foram estornados.
    /// </summary>
    private async Task<ContagemDoCaixa> EsperadoAsync(SessaoDeCaixa sessao, ContaFinanceira conta, CancellationToken ct)
    {
        var dinheiro = await SaldoAsync(conta, ct).ConfigureAwait(false);
        var recebimentos = await Dados.ListarAsync(Dados.Ler<RecebimentoNoBalcao>().Where(r => r.SessaoDeCaixaId == sessao.Id && r.EstornadoEm == null), ct).ConfigureAwait(false);
        decimal Soma(FormaNoBalcao f) => recebimentos.SelectMany(r => r.Partes).Where(x => x.Forma == f).Sum(x => x.Valor);
        return new ContagemDoCaixa(dinheiro, Soma(FormaNoBalcao.Pix), Soma(FormaNoBalcao.CartaoDeDebito), Soma(FormaNoBalcao.CartaoDeCredito));
    }

    private async Task<ComprovanteDoBalcao> MontarAsync(RecebimentoNoBalcao r, CancellationToken ct)
    {
        var (_, civil, documento) = await PacienteAsync(r.PacienteId, ct).ConfigureAwait(false);
        var config = await ConfiguracaoAsync(ct).ConfigureAwait(false);
        return new ComprovanteDoBalcao(r.Id, r.Numero, r.NumeroFormatado, r.Codigo, civil, CpfMascarado(documento), r.Data, r.RecebidoEm, r.Referente, r.Valor, r.Desconto,
            r.Desconto > 0 ? r.Motivo : null, r.Total, Extenso.Reais(r.Total),
            r.Partes.Select(x => new ParteNoComprovante(x.Forma, x.Valor, x.Entregue, x.Troco, x.Parcelas, x.Autorizacao)).ToList(),
            r.RecebidoPorNome, config.NomeDaClinica ?? config.RazaoSocial ?? "Clínica", config.EnderecoNoRecibo, config.TelefoneDaClinica,
            config.DocumentoDoRecebedor is { } doc ? DocumentoFiscal.Ler(doc).Formatado : null, r.Estornado);
    }

    /// <summary>O CPF no comprovante, só com os seis do meio (***.123.456-**): o comprovante circula, o CPF inteiro não precisa.</summary>
    public static string? CpfMascarado(string? cpf)
    {
        var d = new string((cpf ?? string.Empty).Where(char.IsAsciiDigit).ToArray());
        return d.Length == 11 ? $"***.{d[3..6]}.{d[6..9]}-**" : null;
    }

    private static string Sem(string texto, int maximo)
    {
        var limpo = TextoDeExtrato.Normalizar(texto);
        return limpo.Length > maximo ? limpo[..maximo] : limpo;
    }
}
