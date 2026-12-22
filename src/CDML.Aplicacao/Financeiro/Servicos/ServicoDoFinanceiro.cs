using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;

namespace CDML.Aplicacao.Financeiro.Servicos;

/// <summary>
/// O que todo caso de uso do financeiro faz igual: confere a permissão (com frase), traduz regra
/// violada em <see cref="Resultado"/>, registra a trilha no mesmo salvamento e passa toda data de
/// lançamento pelo guardião do mês fechado.
/// </summary>
public abstract class ServicoDoFinanceiro(IDadosDoFinanceiro dados, IUsuarioAtual usuario, IRelogio relogio)
{
    private HashSet<(int Ano, int Mes)>? _mesesFechados;

    protected IDadosDoFinanceiro Dados { get; } = dados;

    protected IUsuarioAtual Usuario { get; } = usuario;

    protected IRelogio Relogio { get; } = relogio;

    protected Autor Autor => new(Usuario.Id, string.IsNullOrWhiteSpace(Usuario.Nome) ? "Sem nome" : Usuario.Nome);

    protected DateOnly Hoje => Relogio.Hoje;

    protected DateTimeOffset Agora => Relogio.Agora;

    /// <summary>Frase de permissão negada: o que a pessoa tentou e a quem pedir.</summary>
    public static string FraseSemPermissao(string permissao) => permissao switch
    {
        PermissoesDoFinanceiro.Ver => "Você não tem acesso ao financeiro. Peça ao gestor para liberar.",
        PermissoesDoFinanceiro.Lancar => "Você não tem permissão para lançar contas. Peça ao gestor para liberar.",
        PermissoesDoFinanceiro.Receber => "Você não tem permissão para registrar recebimentos. Peça ao gestor para liberar.",
        PermissoesDoFinanceiro.Pagar => "Você não tem permissão para registrar pagamentos. Peça ao gestor para liberar.",
        PermissoesDoFinanceiro.Estornar => "Estornar é do gestor: peça a ele, explicando o motivo.",
        PermissoesDoFinanceiro.CancelarDocumentos => "Cancelar documento é do gestor: peça a ele, explicando o motivo.",
        PermissoesDoFinanceiro.DevolverAoPaciente => "Devolver dinheiro ao paciente é do gestor: peça a ele, explicando o motivo.",
        PermissoesDoFinanceiro.CorrigirFormaDePagamento => "Seu perfil não corrige a forma de pagamento: peça a quem corrige, dizendo a forma certa.",
        PermissoesDoFinanceiro.Aprovar => "Só o gestor aprova pagamentos acima do limite.",
        PermissoesDoFinanceiro.OperarCaixa => "Você não tem permissão para operar caixa. Peça ao gestor para liberar.",
        PermissoesDoFinanceiro.ReabrirCaixa => "Só o gestor reabre um caixa fechado.",
        PermissoesDoFinanceiro.FecharMes => "Só o gestor fecha o mês.",
        PermissoesDoFinanceiro.ReabrirMes => "Só o gestor reabre um mês fechado.",
        PermissoesDoFinanceiro.Conciliar => "Você não tem permissão para importar extrato e conciliar. Peça ao gestor para liberar.",
        PermissoesDoFinanceiro.Configurar => "Só a gerência muda a configuração do financeiro. Peça ao gerente.",
        Integracoes.PermissoesDasIntegracoes.Configurar => "Só o Master configura o e-mail e o WhatsApp da clínica. Peça a ele.",
        PermissoesDoFinanceiro.Exportar => "Você não tem permissão para exportar. Peça ao gestor para liberar.",
        PermissoesDoFinanceiro.ConfigurarRepasses => "Só o perfil Gerente cadastra e encerra regras de repasse.",
        PermissoesDoFinanceiro.FecharRepasses => $"{QuemPode.FecharORepasse} e gera a conta a pagar.",
        PermissoesDoFinanceiro.EditarCadastros => "Você não tem permissão para alterar cadastros. Peça ao gestor para liberar.",
        Faturamento.PermissoesDoFaturamento.Ver => "Você não tem acesso ao faturamento. Peça ao gestor para liberar.",
        Faturamento.PermissoesDoFaturamento.Lancar => "Você não tem permissão para lançar guias. Peça ao gestor para liberar.",
        Faturamento.PermissoesDoFaturamento.Baixar => "Você não tem permissão para dar baixa em guias. Peça ao gestor para liberar.",
        Faturamento.PermissoesDoFaturamento.Configurar => "Só o gestor configura convênios e tabela de preço.",
        Cadastros.Especialidades.PermissoesDasEspecialidades.Configurar => "Só a gerência configura as especialidades e os tipos de atendimento. Peça ao gerente.",
        Recepcao.PermissoesDaRecepcao.CorrigirProfissionalOuPaciente => "Você não tem permissão para corrigir o profissional ou o paciente do horário: peça ao gerente.",
        Recepcao.PermissoesDaRecepcao.AjustarValorDoAtendimento => "Você não tem permissão para ajustar o valor do atendimento: peça ao gerente.",
        Faturamento.PermissoesDoFaturamento.AprovarPerda => "Dar glosa como perda é da gestora: peça a aprovação dela, com o motivo.",
        _ => "Você não tem permissão para esta ação. Peça ao gestor para liberar.",
    };

    protected async Task<Resultado> ExecutarAsync(string permissao, Func<Task> acao, CancellationToken ct, [System.Runtime.CompilerServices.CallerMemberName] string operacao = "")
    {
        var r = await ExecutarAsync(permissao, async () =>
        {
            await acao().ConfigureAwait(false);
            return true;
        }, ct, operacao).ConfigureAwait(false);
        return r.Sucesso ? Resultado.Ok() : r;
    }

    /// <summary>
    /// Executa o caso de uso: permissão, regra, conflito de gravação. Nunca deixa exceção de regra chegar à tela.
    /// v114 (Bloco 3i): toda recusa devolvida também é contada (<see cref="CDML.Aplicacao.Situacao.RecusasDoSistema"/>): o modelo da frase, o campo,
    /// a operação e o perfil, sem a pessoa.
    /// </summary>
    protected async Task<Resultado<T>> ExecutarAsync<T>(string permissao, Func<Task<T>> acao, CancellationToken ct, [System.Runtime.CompilerServices.CallerMemberName] string operacao = "")
    {
        var r = await TentarAsync(permissao, acao).ConfigureAwait(false);
        if (!r.Sucesso) CDML.Aplicacao.Situacao.RecusasDoSistema.Registrar(r, $"{GetType().Name}.{operacao}", Usuario, Hoje, Agora);
        return r;
    }

    private async Task<Resultado<T>> TentarAsync<T>(string permissao, Func<Task<T>> acao)
    {
        ArgumentNullException.ThrowIfNull(acao);
        if (!Usuario.Pode(permissao))
        {
            return Resultado.Falha<T>(FraseSemPermissao(permissao), null, MotivoDaFalha.SemPermissao);
        }

        try
        {
            return Resultado.Ok(await acao().ConfigureAwait(false));
        }
        catch (SemPermissaoException e)
        {
            Dados.Descartar();
            return Resultado.Falha<T>(e.Message, null, MotivoDaFalha.SemPermissao);
        }
        catch (PeriodoFechadoException e)
        {
            Dados.Descartar();
            return Resultado.Falha<T>(e.Message, e.Campo, MotivoDaFalha.PeriodoFechado);
        }
        catch (NaoEncontradoException e)
        {
            Dados.Descartar();
            return Resultado.Falha<T>(e.Message, e.Campo, MotivoDaFalha.NaoEncontrado);
        }
        catch (RegrasVioladasException e) when (e.Erros.Count > 0)
        {
            Dados.Descartar();
            return Resultado.Falha<T>(e.Erros);
        }
        catch (RegraVioladaException e)
        {
            Dados.Descartar();
            return Resultado.Falha<T>(e.Message, e.Campo, MotivoDaFalha.Regra);
        }
        catch (ConflitoDitoException e)
        {
            Dados.Descartar();
            return Resultado.Falha<T>(e.Message, null, MotivoDaFalha.Conflito);
        }
        catch (GravacaoConcorrenteException)
        {
            Dados.Descartar();
            return Resultado.Falha<T>("Outra pessoa alterou este lançamento agora há pouco. Recarregue a tela, confira e tente de novo.", null, MotivoDaFalha.Conflito);
        }
        catch (RegistroRepetidoException e)
        {
            Dados.Descartar();
            return Resultado.Falha<T>(FraseDeRepetido(e.Indice), null, MotivoDaFalha.Conflito);
        }
    }

    protected virtual string FraseDeRepetido(string? indice) => indice switch
    {
        _ when indice?.Contains("ChaveDeIdempotencia", StringComparison.Ordinal) == true => "Este lançamento já foi registrado (clique repetido). Confira na lista.",
        _ when indice?.Contains("ChaveDeOrigem", StringComparison.Ordinal) == true => "Esta conta já foi lançada (clique repetido ou geração repetida). Confira na lista.",
        _ when indice?.Contains("UmaAbertaPorConta", StringComparison.Ordinal) == true => "Este caixa já está aberto por outra pessoa.",
        _ when indice?.Contains("UmVigente", StringComparison.Ordinal) == true => "Este mês já está fechado.",
        _ when indice?.Contains("Codigo", StringComparison.Ordinal) == true => "Já existe um cadastro com este código.",
        _ when indice?.Contains("Nome", StringComparison.Ordinal) == true => "Já existe um cadastro com este nome.",
        // v107: o número da guia (o finalizar do consultório cria a guia): outra guia nasceu no mesmo instante.
        "IX_Guias_Numero" => "Outra guia foi criada no mesmo instante: nada foi gravado. Clique de novo para concluir.",
        _ when indice?.Contains("Numero", StringComparison.Ordinal) == true => "Outra pessoa emitiu um recibo no mesmo instante. Tente de novo.",
        _ => "Este registro já existe. Recarregue a tela e confira.",
    };

    /// <summary>Permissão que só se sabe no meio do caso de uso (receber × pagar depende do título).</summary>
    protected void Exigir(string permissao)
    {
        if (!Usuario.Pode(permissao))
        {
            throw new SemPermissaoException(FraseSemPermissao(permissao));
        }
    }

    /// <summary>Barreira das leituras: sem a permissão de ver, recusa com a frase (a tela já devia ter escondido).</summary>
    /// <summary>Barreira das leituras de outro módulo (faturamento): recusa com a frase da permissão.</summary>
    protected void ExigirLeitura(string permissao, [System.Runtime.CompilerServices.CallerMemberName] string operacao = "")
    {
        if (!Usuario.Pode(permissao))
        {
            CDML.Aplicacao.Situacao.RecusasDoSistema.RegistrarLeituraNegada(FraseSemPermissao(permissao), $"{GetType().Name}.{operacao}", Usuario, Hoje, Agora);
            throw new UnauthorizedAccessException(FraseSemPermissao(permissao));
        }
    }

    protected void ExigirVer([System.Runtime.CompilerServices.CallerMemberName] string operacao = "")
    {
        if (!Usuario.Pode(PermissoesDoFinanceiro.Ver))
        {
            CDML.Aplicacao.Situacao.RecusasDoSistema.RegistrarLeituraNegada(FraseSemPermissao(PermissoesDoFinanceiro.Ver), $"{GetType().Name}.{operacao}", Usuario, Hoje, Agora);
            throw new UnauthorizedAccessException(FraseSemPermissao(PermissoesDoFinanceiro.Ver));
        }
    }

    /// <summary>Salva; se outra pessoa gravou a mesma linha no meio, a falha diz <paramref name="fraseDoConflito"/> (não a genérica).</summary>
    protected async Task SalvarDizendoAsync(string fraseDoConflito, CancellationToken ct)
    {
        try
        {
            await Dados.SalvarAsync(ct).ConfigureAwait(false);
        }
        catch (GravacaoConcorrenteException e)
        {
            throw new ConflitoDitoException(fraseDoConflito, e);
        }
    }

    protected void Auditar(string acao, string entidade, Guid? id, string resumo, string? motivo = null) =>
        Dados.Adicionar(RegistroDeAuditoria.Novo(acao, entidade, id, resumo, motivo, Autor, Agora));

    /// <summary>Recusa a data se cair em mês fechado (a frase diz o que fazer).</summary>
    protected async Task ConferirPeriodoAsync(DateOnly data, string campo, CancellationToken ct)
    {
        _mesesFechados ??= (await Dados.ListarAsync(Dados.Ler<FechamentoDeMes>().Where(f => f.ReabertoEm == null).Select(f => new { f.Ano, f.Mes }), ct).ConfigureAwait(false))
            .Select(f => (f.Ano, f.Mes)).ToHashSet();
        GuardiaoDoPeriodo.Conferir(data, _mesesFechados, campo);
    }

    protected void EsquecerMesesFechados() => _mesesFechados = null;

    protected async Task<ConfiguracaoDoFinanceiro> ConfiguracaoAsync(CancellationToken ct, bool paraAlterar = false)
    {
        var consulta = paraAlterar ? Dados.Consultar<ConfiguracaoDoFinanceiro>() : Dados.Ler<ConfiguracaoDoFinanceiro>();
        var config = await Dados.PrimeiroAsync(consulta.Where(c => c.Id == ConfiguracaoDoFinanceiro.IdUnico), ct).ConfigureAwait(false);
        if (config is null)
        {
            config = ConfiguracaoDoFinanceiro.Padrao();
            if (paraAlterar)
            {
                Dados.Adicionar(config);
            }
        }

        return config;
    }

    protected async Task<T> ObterAsync<T>(IQueryable<T> consulta, string frase, string? campo, CancellationToken ct)
        where T : class =>
        await Dados.PrimeiroAsync(consulta, ct).ConfigureAwait(false) ?? throw new NaoEncontradoException(frase, campo);

    /// <summary>
    /// A porta única de entrada de dinheiro numa conta: conta ativa e já iniciada, data não futura,
    /// mês aberto e, em caixa físico, o caixa do próprio operador aberto (data de hoje). Devolve a sessão.
    /// </summary>
    protected async Task<(ContaFinanceira Conta, Guid? SessaoId)> PrepararMovimentoAsync(Guid contaId, DateOnly data, CancellationToken ct, string campoConta = "conta")
    {
        var conta = await ObterAsync(Dados.Ler<ContaFinanceira>().Where(c => c.Id == contaId), "Conta não encontrada: escolha a conta de novo.", campoConta, ct).ConfigureAwait(false);
        conta.ConferirMovimento(data);
        if (data > Hoje)
        {
            throw new RegraVioladaException("A data não pode ser futura: registre o pagamento quando ele acontecer.", "data");
        }

        await ConferirPeriodoAsync(data, "data", ct).ConfigureAwait(false);
        if (conta.Tipo != TipoDeContaFinanceira.CaixaFisico)
        {
            return (conta, null);
        }

        if (data != Hoje)
        {
            throw new RegraVioladaException("No caixa em espécie, o lançamento é sempre do dia: use a data de hoje.", "data");
        }

        var sessao = await Dados.PrimeiroAsync(Dados.Ler<SessaoDeCaixa>().Where(s => s.ContaFinanceiraId == contaId && s.FechadaEm == null), ct).ConfigureAwait(false)
            ?? throw new RegraVioladaException($"O caixa \"{conta.Nome}\" está fechado: abra o seu caixa antes de lançar em dinheiro.", campoConta);
        if (sessao.ConferirMovimento(Autor, Usuario.Pode(PermissoesDoFinanceiro.OperarCaixa)))
        {
            Auditar("caixa.lancamento-na-gaveta-da-clinica", nameof(SessaoDeCaixa), sessao.Id,
                $"{Autor.Nome} lançou em dinheiro na gaveta aberta por {sessao.OperadorNome}");
        }

        return (conta, sessao.Id);
    }

    protected async Task<Guid> CategoriaDoPapelAsync(PapelDaCategoria papel, CancellationToken ct)
    {
        // Dono, 26/11/2026: sem a categoria do papel, nasce a do plano inicial (com a trilha), no mesmo salvamento do lançamento.
        return await CDML.Aplicacao.Implantacao.PadroesDoPrimeiroUso.CategoriaDoPapelAsync(Dados, papel, Auditar, ct).ConfigureAwait(false);
    }

    protected static string Moeda(decimal valor) => Dinheiro.Formatar(valor);
}

/// <summary>O registro pedido não existe (ou foi removido da tela por outra pessoa).</summary>
public sealed class NaoEncontradoException : RegraVioladaException
{
    public NaoEncontradoException()
    {
    }

    public NaoEncontradoException(string message)
        : base(message)
    {
    }

    public NaoEncontradoException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public NaoEncontradoException(string message, string? campo)
        : base(message, campo)
    {
    }
}

/// <summary>Permissão negada no meio do caso de uso.</summary>
public sealed class SemPermissaoException : RegraVioladaException
{
    public SemPermissaoException()
    {
    }

    public SemPermissaoException(string message)
        : base(message)
    {
    }

    public SemPermissaoException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
