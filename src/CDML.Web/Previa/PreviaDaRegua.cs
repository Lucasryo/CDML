using CDML.Aplicacao.Cobranca;
using CDML.Aplicacao.Cobranca.Portas;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cobranca;
using CDML.Web.Contratos;
using CDML.Web.Ligacoes;
using CanalDeCobranca = CDML.Dominio.Cobranca.CanalDeCobranca;
using OrigemDoTitulo = CDML.Dominio.Cobranca.OrigemDoTitulo;
using T = CDML.Web.Contratos;

namespace CDML.Web.Previa;

/// <summary>
/// A régua da prévia: a tela fala com a ligação DE VERDADE (<see cref="ReguaSobreOServico"/>) e com as classes
/// reais da régua, montadas sobre portas em memória com dados FICTÍCIOS. Nada aqui imita regra: quem decide é a régua.
/// </summary>
public sealed class ReguaDaPrevia(BancoDaPrevia b, IUsuarioAtual usuario, IRelogio relogio) : IReguaDeCobranca
{
    private ReguaSobreOServico Tela => b.Regua.Tela(usuario, relogio);

    public Task<ConfiguracaoDaReguaNaTela> ConfiguracaoAsync(CancellationToken ct = default) => Tela.ConfiguracaoAsync(ct);
    public Task<PreviaDaEtapa> PreviaAsync(ComandoDeEtapa etapa, CancellationToken ct = default) => Tela.PreviaAsync(etapa, ct);
    public Task<ResultadoDaAcao> LigarAsync(bool ligada, CancellationToken ct = default) => Tela.LigarAsync(ligada, ct);
    public Task<ResultadoDaAcao> DefinirHorarioAsync(TimeOnly? inicio, TimeOnly? fim, CancellationToken ct = default) => Tela.DefinirHorarioAsync(inicio, fim, ct);
    public Task<ResultadoDaAcao> SalvarEtapaAsync(ComandoDeEtapa etapa, CancellationToken ct = default) => Tela.SalvarEtapaAsync(etapa, ct);
    public Task<ResultadoDaAcao> LigarEtapaAsync(Guid etapaId, bool ligada, CancellationToken ct = default) => Tela.LigarEtapaAsync(etapaId, ligada, ct);
    public Task<T.PainelDeInadimplencia> InadimplenciaAsync(CancellationToken ct = default) => Tela.InadimplenciaAsync(ct);
    public Task<ProximosEnvios> ProximosEnviosAsync(CancellationToken ct = default) => Tela.ProximosEnviosAsync(ct);
    public Task<IReadOnlyList<T.TarefaDeWhatsApp>> TarefasAsync(CancellationToken ct = default) => Tela.TarefasAsync(ct);
    public Task<ResultadoDaAcao> MarcarEnviadaAsync(Guid tarefaId, CancellationToken ct = default) => Tela.MarcarEnviadaAsync(tarefaId, ct);
    public Task<ResultadoDaAcao> MarcarNaoConseguiuAsync(Guid tarefaId, Guid devedorId, string? motivo, CancellationToken ct = default) => Tela.MarcarNaoConseguiuAsync(tarefaId, devedorId, motivo, ct);
    public Task<ResultadoDaAcao> RegistrarPromessaAsync(Guid devedorId, DateOnly? ate, string? observacao, CancellationToken ct = default) => Tela.RegistrarPromessaAsync(devedorId, ate, observacao, ct);
    public Task<ResultadoDaAcao> RegistrarPausaAsync(Guid devedorId, MotivoDaPausaNaTela motivo, DateOnly? ate, string? observacao, CancellationToken ct = default) => Tela.RegistrarPausaAsync(devedorId, motivo, ate, observacao, ct);
    public Task<ResultadoDaAcao> EncerrarPausaAsync(Guid pausaId, CancellationToken ct = default) => Tela.EncerrarPausaAsync(pausaId, ct);
    public Task<ResultadoDaAcao> NaoQuerReceberAsync(Guid devedorId, bool naoQuer, CancellationToken ct = default) => Tela.NaoQuerReceberAsync(devedorId, naoQuer, ct);
    public Task<T.HistoricoDoDevedor?> HistoricoAsync(Guid devedorId, CancellationToken ct = default) => Tela.HistoricoAsync(devedorId, ct);
    public Task<IReadOnlyList<AvisoDaRegua>> AvisosAsync(CancellationToken ct = default) => Tela.AvisosAsync(ct);
    public Task<ResultadoDaAcao> ResolverAvisoAsync(Guid avisoId, CancellationToken ct = default) => Tela.ResolverAvisoAsync(avisoId, ct);
    public Task<EmailsQueNaoSairam> EmailsAsync(CancellationToken ct = default) => Tela.EmailsAsync(ct);
    public Task<ResultadoDaAcao> ReenviarEmailAsync(Guid envioId, CancellationToken ct = default) => Tela.ReenviarEmailAsync(envioId, ct);
    public Task<ResultadoDaAcao> ReenviarNaoConfiguradosAsync(CancellationToken ct = default) => Tela.ReenviarNaoConfiguradosAsync(ct);
    public Task<ResultadoDaAcao> EnviarAgoraAsync(Guid devedorId, Guid? etapaId, CancellationToken ct = default) => Tela.EnviarAgoraAsync(devedorId, etapaId, ct);
}

/// <summary>
/// O mundo da régua na prévia: títulos, dados da clínica e as tabelas da régua, em memória. A régua padrão
/// nasce desligada (como na instalação) e o histórico dos últimos dias é o que o planejador DE VERDADE teria feito.
/// </summary>
public sealed class MundoDaReguaNaPrevia
{
    private const string Diego = "Diego Carvalho";

    public MundoDaReguaNaPrevia(DateOnly hoje, DateTimeOffset agora)
    {
        Titulos = new TitulosDaReguaNaPrevia(hoje);
        Semear(hoje, agora);
    }

    public RepositorioDaReguaNaPrevia Repositorio { get; } = new();

    public TitulosDaReguaNaPrevia Titulos { get; }

    public ClinicaDaReguaNaPrevia Clinica { get; } = new();

    public CalendarioDaReguaNaPrevia Calendario { get; } = new();

    /// <summary>A prévia nasce sem e-mail ligado, como a instalação: as etapas por e-mail ficam "não configurado".</summary>
    public EmailDaReguaNaPrevia Email { get; } = new();

    /// <summary>Tarefas de WhatsApp e avisos abertos: a contagem do menu e do painel.</summary>
    public int TarefasAbertas() => Repositorio.Contar(e => e.Situacao is SituacaoDoEnvio.AguardandoEquipe or SituacaoDoEnvio.AvisoAberto);

    /// <summary>A ligação da tela sobre as classes reais da régua, com quem está na tela.</summary>
    public ReguaSobreOServico Tela(IUsuarioAtual usuario, IRelogio relogio)
    {
        var montador = new MontadorDeEnvios(new PixDaReguaNaPrevia());
        var executor = new ExecutorDaRegua(Repositorio, Titulos, Clinica, montador, Email, Calendario, relogio);
        return new ReguaSobreOServico(
            new ConsultasDaCobranca(Repositorio, Titulos, Clinica, Email, Calendario, relogio),
            new ConfiguracaoDaRegua(Repositorio, Clinica, Email, usuario, relogio),
            new AcoesDaEquipe(Repositorio, Titulos, Clinica, montador, executor, Email, Calendario, usuario, relogio));
    }

    private void Semear(DateOnly hoje, DateTimeOffset agora)
    {
        Repositorio.Adicionar(ReguaPadrao.Criar());
        var ligada = ReguaPadrao.Criar();
        ligada.Ligar();
        var montador = new MontadorDeEnvios(new PixDaReguaNaPrevia());
        var dados = Clinica.Dados;

        var joao = Titulos.DevedorDe("João Vitor Costa");
        Repositorio.Adicionar(new RecusaDeContato(Guid.NewGuid(), joao, "Pediu por telefone para não receber mensagens.", agora.AddDays(-20), null, Diego));

        var marcas = new HashSet<MarcaDeEtapa>();
        var mensagens = new List<MensagemAoPaciente>();
        // As tarefas de WhatsApp do dia MAIS RECENTE que teve tarefa ficam abertas; as anteriores, feitas pela equipe. Antes, só as
        // de "hoje" ficavam abertas: no sábado, no domingo (a régua não planeja em dia não útil) ou num dia útil sem etapa de
        // WhatsApp vencendo, a aba Tarefas nascia sem nenhuma tarefa (a contagem seguia positiva só pelos avisos).
        var tarefas = new List<(int Dia, EnvioDeCobranca Envio, DateTimeOffset Depois)>();
        for (var d = -14; d <= 0; d++)
        {
            var dia = hoje.AddDays(d);
            var plano = PlanejadorDaRegua.Planejar(new EntradaDoPlanejador(dia, ligada, Titulos.Parcelas, [], new HashSet<Guid> { joao }, marcas, mensagens, Calendario.EhDiaUtil));
            foreach (var planejado in plano.Envios)
            {
                var envio = montador.Montar(planejado, dados, dia, new DateTimeOffset(dia.ToDateTime(new TimeOnly(9, 0)), agora.Offset), "Régua automática");
                foreach (var i in planejado.Itens.Where(i => i.EtapaId is not null))
                {
                    marcas.Add(new MarcaDeEtapa(i.Parcela.ParcelaId, i.EtapaId!.Value));
                }

                if (planejado.Canal != CanalDeCobranca.AvisoInterno)
                {
                    mensagens.Add(new MensagemAoPaciente(planejado.DevedorId, dia));
                }

                var depois = new DateTimeOffset(dia.ToDateTime(new TimeOnly(10, 12)), agora.Offset);
                if (envio.Canal == CanalDeCobranca.Email)
                {
                    envio.RegistrarDesfecho(DesfechoDaTentativa.NaoConfigurado, envio.CriadoEm, null, "E-mail não configurado nesta instalação. Nada foi tentado.");
                }
                else if (envio.Canal == CanalDeCobranca.TarefaWhatsApp)
                {
                    tarefas.Add((d, envio, depois));
                }
                else if (d < -3 && envio.Canal == CanalDeCobranca.AvisoInterno)
                {
                    envio.ResolverAviso(depois, Diego, "Liguei; fica para a próxima semana.");
                }

                Repositorio.Adicionar(envio);
            }
        }

        var maisRecente = tarefas.Count == 0 ? 0 : tarefas.Max(t => t.Dia);
        foreach (var (_, envio, depois) in tarefas.Where(t => t.Dia < maisRecente))
        {
            if (envio.NomeDoDevedor.StartsWith("Carlos", StringComparison.Ordinal))
            {
                envio.MarcarEquipeNaoConseguiu(depois, Diego, "Sem resposta");
            }
            else
            {
                envio.MarcarFeitoPelaEquipe(depois, BancoDaPrevia.Usuaria, null);
            }
        }

        Repositorio.Adicionar(new PausaDaCobranca(Guid.NewGuid(), Titulos.DevedorDe("Carlos Eduardo Silva"), MotivoDaPausa.PromessaDePagamento, hoje.AddDays(7),
            "Disse por telefone que paga na semana que vem.", hoje, agora, null, BancoDaPrevia.Usuaria));
        Repositorio.SalvarAsync().GetAwaiter().GetResult();
    }
}

/// <summary>Só fim de semana não é útil (a prévia não conhece feriado).</summary>
public sealed class CalendarioDaReguaNaPrevia : ICalendarioDeDiasUteis
{
    public bool EhDiaUtil(DateOnly data) => data.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);

    public DateOnly ProximoDiaUtil(DateOnly data)
    {
        while (!EhDiaUtil(data))
        {
            data = data.AddDays(1);
        }

        return data;
    }

    public DateOnly SomarDiasUteis(DateOnly data, int dias)
    {
        for (var i = 0; i < dias; i++)
        {
            data = ProximoDiaUtil(data.AddDays(1));
        }

        return data;
    }

    public IReadOnlyList<Feriado> FeriadosDoAno(int ano) => [];
}

/// <summary>PIX de mentira, só para a mensagem ter um copia e cola com cara de copia e cola.</summary>
public sealed class PixDaReguaNaPrevia : IGeradorDePix
{
    public PixGerado Gerar(CobrancaPix cobranca)
    {
        ArgumentNullException.ThrowIfNull(cobranca);
        return new($"00020126360014br.gov.bcb.pix0114EXEMPLO-FICTICIO5204000053039865802BR5915CLINICA EXEMPLO6009SAO PAULO6229{cobranca.Identificador}6304ABCD", "<svg/>");
    }
}

/// <summary>E-mail não ligado, como na instalação recém-feita.</summary>
public sealed class EmailDaReguaNaPrevia : IEnvioDeEmail
{
    public bool Configurado => false;

    public Task<RespostaDeEmail> EnviarAsync(MensagemDeEmail mensagem, CancellationToken ct = default) =>
        Task.FromResult(new RespostaDeEmail(DesfechoExterno.NaoConfigurado, null, "E-mail não configurado (prévia)."));
}

/// <summary>Os dados da clínica fictícia, completos (razão social, CNPJ e endereço), para as mensagens saírem.</summary>
public sealed class ClinicaDaReguaNaPrevia : IDadosDaClinicaParaCobranca
{
    public DadosDaClinicaParaCobranca Dados { get; set; } = new(
        "Clínica CDML", "(00) 0000-0000", "Clínica Exemplo Serviços Médicos Ltda", "93.847.261/0001-22", "Rua Fictícia, 100, Cidade Exemplo",
        "financeiro@clinicacdml.exemplo", "CLINICA CDML", "SAO PAULO");

    public Task<DadosDaClinicaParaCobranca> ObterAsync(CancellationToken ct = default) => Task.FromResult(Dados);
}

/// <summary>As parcelas fictícias que o financeiro "informaria" à régua, com datas relativas a hoje.</summary>
public sealed class TitulosDaReguaNaPrevia : ILeituraDeTitulosParaCobranca
{
    private readonly object _trava = new();

    public TitulosDaReguaNaPrevia(DateOnly hoje)
    {
        void Parcela(string nome, int dias, decimal valor, string? telefone, string? email, bool autorizaEmail = true, bool autorizaWhats = true, OrigemDoTitulo origem = OrigemDoTitulo.Particular)
        {
            var id = Parcelas.FirstOrDefault(p => p.NomeDoDevedor == nome)?.DevedorId ?? Guid.NewGuid();
            Parcelas.Add(new ParcelaParaCobranca(Guid.NewGuid(), Guid.NewGuid(), origem, id, nome, email, telefone, autorizaEmail, autorizaWhats, false,
                valor, hoje.AddDays(dias), SituacaoDaParcela.EmAberto, "Particular · descrição interna"));
        }

        Parcela("Carlos Eduardo Silva", -6, 947.80m, "(00) 90000-4821", "carlos@exemplo.invalid");
        Parcela("Maria José Santos", 0, 652.33m, "(00) 90000-1307", "maria@exemplo.invalid", autorizaEmail: false);
        Parcela("Luciana Pereira", -20, 670.00m, "(00) 90000-0268", "luciana@exemplo.invalid");
        Parcela("Luciana Pereira", -20, 670.00m, "(00) 90000-0268", "luciana@exemplo.invalid");
        Parcela("Patrícia Lima Duarte", -30, 349.80m, null, null, autorizaEmail: false, autorizaWhats: false);
        Parcela("João Vitor Costa", -95, 280.00m, "(00) 90000-7711", null);
        Parcela("Fernanda Oliveira", 3, 412.30m, "(00) 90000-3344", "fernanda@exemplo.invalid");
        Parcela("José Roberto Alves", 5, 418.90m, null, "jose@exemplo.invalid");
        Parcela("Operadora Exemplo", -23, 5118.64m, null, null, false, false, OrigemDoTitulo.Convenio);
    }

    public List<ParcelaParaCobranca> Parcelas { get; } = [];

    public Guid DevedorDe(string nome) => Parcelas.First(p => p.NomeDoDevedor == nome).DevedorId;

    public Task<IReadOnlyList<ParcelaParaCobranca>> ParcelasEmAbertoAsync(DateOnly vencendoAte, CancellationToken ct = default)
    {
        lock (_trava)
        {
            return Task.FromResult<IReadOnlyList<ParcelaParaCobranca>>(Parcelas
                .Where(p => p.Situacao == SituacaoDaParcela.EmAberto && p.SaldoEmAberto > 0 && p.Vencimento <= vencendoAte).ToList());
        }
    }

    public Task<IReadOnlyList<SituacaoAtualDaParcela>> SituacaoDasParcelasAsync(IReadOnlyCollection<Guid> parcelas, CancellationToken ct = default)
    {
        lock (_trava)
        {
            return Task.FromResult<IReadOnlyList<SituacaoAtualDaParcela>>(Parcelas.Where(p => parcelas.Contains(p.ParcelaId))
                .Select(p => new SituacaoAtualDaParcela(p.ParcelaId, p.Situacao, p.SaldoEmAberto, null, 0)).ToList());
        }
    }
}

/// <summary>As tabelas da régua em memória. Uma trava só: a tela e a tarefa em segundo plano podem usar ao mesmo tempo.</summary>
public sealed class RepositorioDaReguaNaPrevia : IRepositorioDaCobranca
{
    private readonly object _trava = new();
    private readonly List<object> _pendentes = [];
    private readonly List<EnvioDeCobranca> _envios = [];
    private readonly List<PausaDaCobranca> _pausas = [];
    private readonly List<RecusaDeContato> _recusas = [];
    private readonly List<RegistroDaTrilhaDeCobranca> _trilha = [];
    private Regua? _regua;

    public int Contar(Func<EnvioDeCobranca, bool> filtro)
    {
        lock (_trava)
        {
            return _envios.Count(filtro);
        }
    }

    public Task<Regua?> ObterReguaAsync(CancellationToken ct = default) => Ler(() => _regua);

    public void Adicionar(Regua regua) => Pendente(regua);

    public void Adicionar(EnvioDeCobranca envio) => Pendente(envio);

    public void Adicionar(PausaDaCobranca pausa) => Pendente(pausa);

    public void Adicionar(RecusaDeContato recusa) => Pendente(recusa);

    public void Adicionar(RegistroDaTrilhaDeCobranca registro) => Pendente(registro);

    public Task<IReadOnlyList<PausaDaCobranca>> PausasEmVigorAsync(DateOnly dia, CancellationToken ct = default) => Ler<IReadOnlyList<PausaDaCobranca>>(() =>
        _pausas.Where(p => p.EncerradaEm is null && (p.Ate >= dia || (p.Motivo == MotivoDaPausa.PromessaDePagamento && !p.AvisoDeVencimentoGerado))).ToList());

    public Task<IReadOnlyList<PausaDaCobranca>> PausasDoDevedorAsync(Guid devedorId, CancellationToken ct = default) =>
        Ler<IReadOnlyList<PausaDaCobranca>>(() => _pausas.Where(p => p.DevedorId == devedorId).ToList());

    public Task<PausaDaCobranca?> ObterPausaAsync(Guid id, CancellationToken ct = default) => Ler(() => _pausas.FirstOrDefault(p => p.Id == id));

    public Task<IReadOnlySet<Guid>> DevedoresComRecusaAsync(CancellationToken ct = default) =>
        Ler<IReadOnlySet<Guid>>(() => _recusas.Where(r => r.Ativa).Select(r => r.DevedorId).ToHashSet());

    public Task<RecusaDeContato?> RecusaAtivaAsync(Guid devedorId, CancellationToken ct = default) => Ler(() => _recusas.FirstOrDefault(r => r.DevedorId == devedorId && r.Ativa));

    public Task<IReadOnlySet<MarcaDeEtapa>> MarcasDasParcelasAsync(IReadOnlyCollection<Guid> parcelas, CancellationToken ct = default) => Ler<IReadOnlySet<MarcaDeEtapa>>(() =>
        _envios.SelectMany(e => e.Itens).Where(i => i.EtapaId is not null && parcelas.Contains(i.ParcelaId))
            .Select(i => new MarcaDeEtapa(i.ParcelaId, i.EtapaId!.Value)).ToHashSet());

    public Task<IReadOnlyList<MensagemAoPaciente>> MensagensAoPacienteAsync(DateOnly de, DateOnly ate, CancellationToken ct = default) => Ler<IReadOnlyList<MensagemAoPaciente>>(() =>
        _envios.Where(e => e.DiaDeReferencia >= de && e.DiaDeReferencia <= ate && e.FalaComOPaciente && e.Situacao != SituacaoDoEnvio.Cancelado)
            .Select(e => new MensagemAoPaciente(e.DevedorId, e.DiaDeReferencia)).ToList());

    public Task<bool> EtapaJaFoiUsadaAsync(Guid etapaId, CancellationToken ct = default) =>
        Ler(() => _envios.Any(e => e.EtapaId == etapaId || e.Itens.Any(i => i.EtapaId == etapaId)));

    public Task<EnvioDeCobranca?> ObterEnvioAsync(Guid id, CancellationToken ct = default) => Ler(() => _envios.FirstOrDefault(e => e.Id == id));

    public Task<IReadOnlyList<EnvioDeCobranca>> EnviosNaSituacaoAsync(SituacaoDoEnvio situacao, CanalDeCobranca? canal, int maximo, CancellationToken ct = default) =>
        Ler<IReadOnlyList<EnvioDeCobranca>>(() => _envios.Where(e => e.Situacao == situacao && (canal is null || e.Canal == canal)).OrderBy(e => e.CriadoEm).Take(maximo).ToList());

    public Task<IReadOnlyList<EnvioDeCobranca>> EnviosEmAbertoAsync(int maximo, CancellationToken ct = default) =>
        Ler<IReadOnlyList<EnvioDeCobranca>>(() => _envios.Where(e => e.EmAberto && e.Situacao != SituacaoDoEnvio.NaoSeSabe).OrderBy(e => e.CriadoEm).Take(maximo).ToList());

    public Task<IReadOnlyList<EnvioDeCobranca>> EnviosEmAbertoDasParcelasAsync(IReadOnlyCollection<Guid> parcelas, CancellationToken ct = default) =>
        Ler<IReadOnlyList<EnvioDeCobranca>>(() => _envios.Where(e => e.EmAberto && e.Situacao != SituacaoDoEnvio.NaoSeSabe && e.Itens.Any(i => parcelas.Contains(i.ParcelaId))).ToList());

    public Task<IReadOnlyList<EnvioDeCobranca>> EnviosDoDevedorAsync(Guid devedorId, CancellationToken ct = default) =>
        Ler<IReadOnlyList<EnvioDeCobranca>>(() => _envios.Where(e => e.DevedorId == devedorId).OrderBy(e => e.CriadoEm).ToList());

    public Task<IReadOnlyList<EnvioDeCobranca>> EnviosDoPeriodoAsync(DateOnly de, DateOnly ate, CancellationToken ct = default) =>
        Ler<IReadOnlyList<EnvioDeCobranca>>(() => _envios.Where(e => e.DiaDeReferencia >= de && e.DiaDeReferencia <= ate).OrderBy(e => e.CriadoEm).ToList());

    public Task<IReadOnlyList<RegistroDaTrilhaDeCobranca>> TrilhaAsync(Guid? alvoId, int maximo, CancellationToken ct = default) =>
        Ler<IReadOnlyList<RegistroDaTrilhaDeCobranca>>(() => _trilha.Where(t => alvoId is null || t.AlvoId == alvoId).OrderByDescending(t => t.Em).Take(maximo).ToList());

    public Task SalvarAsync(CancellationToken ct = default)
    {
        lock (_trava)
        {
            foreach (var o in _pendentes)
            {
                switch (o)
                {
                    case Regua r: _regua = r; break;
                    case EnvioDeCobranca e: _envios.Add(e); break;
                    case PausaDaCobranca p: _pausas.Add(p); break;
                    case RecusaDeContato r: _recusas.Add(r); break;
                    case RegistroDaTrilhaDeCobranca t: _trilha.Add(t); break;
                }
            }

            _pendentes.Clear();
        }

        return Task.CompletedTask;
    }

    private void Pendente(object o)
    {
        lock (_trava)
        {
            _pendentes.Add(o);
        }
    }

    private Task<T> Ler<T>(Func<T> ler)
    {
        lock (_trava)
        {
            return Task.FromResult(ler());
        }
    }
}
