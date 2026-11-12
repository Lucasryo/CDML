using CDML.Aplicacao.Cobranca;
using CDML.Aplicacao.Cobranca.Portas;
using CDML.Aplicacao.Portas;
using CDML.Dominio.Cobranca;
using FluentAssertions;

namespace CDML.Testes.Cobranca;

// Falsos da régua. Todos os dados são inventados.

internal sealed class RelogioFalso(DateTimeOffset agora) : IRelogio
{
    public DateTimeOffset Agora { get; set; } = agora;

    public DateOnly Hoje => DateOnly.FromDateTime(Agora.DateTime);

    public static RelogioFalso Em(int ano, int mes, int dia, int hora = 10) => new(new DateTimeOffset(ano, mes, dia, hora, 0, 0, TimeSpan.FromHours(-3)));

    public void IrPara(int ano, int mes, int dia, int hora = 10) => Agora = new DateTimeOffset(ano, mes, dia, hora, 0, 0, TimeSpan.FromHours(-3));
}

/// <summary>Fim de semana não é útil; feriados são os que o teste mandar.</summary>
internal sealed class CalendarioFalso(params DateOnly[] feriados) : ICalendarioDeDiasUteis
{
    private readonly HashSet<DateOnly> _feriados = [.. feriados];

    public bool EhDiaUtil(DateOnly data) => data.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && !_feriados.Contains(data);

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

    public IReadOnlyList<Feriado> FeriadosDoAno(int ano) => _feriados.Where(f => f.Year == ano).Select(f => new Feriado(f, "Feriado fictício", false)).ToList();
}

internal sealed class UsuarioFalso(params string[] permissoes) : IUsuarioAtual
{
    public Guid? Id { get; } = new Guid("00000000-0000-4000-8000-0000000000aa");

    public string Nome { get; } = "Pessoa Fictícia da Equipe";

    public bool Pode(string permissao) => permissoes.Contains(permissao);

    public static UsuarioFalso ComTudo() => new(PermissoesDaCobranca.Todas.ToArray());
}

internal sealed class EmailFalso : IEnvioDeEmail
{
    public bool Configurado { get; set; } = true;

    public DesfechoExterno Resposta { get; set; } = DesfechoExterno.Sucesso;

    public bool Explodir { get; set; }

    public List<MensagemDeEmail> Enviadas { get; } = [];

    public Task<RespostaDeEmail> EnviarAsync(MensagemDeEmail mensagem, CancellationToken ct = default)
    {
        if (!Configurado)
        {
            return Task.FromResult(new RespostaDeEmail(DesfechoExterno.NaoConfigurado, null, "Sem chave."));
        }

        if (Explodir)
        {
            throw new HttpRequestException("Rede caiu (falso).");
        }

        Enviadas.Add(mensagem);
        return Task.FromResult(new RespostaDeEmail(Resposta, Resposta == DesfechoExterno.Sucesso ? "id-falso-" + Enviadas.Count : null, Resposta.ToString()));
    }
}

internal sealed class PixFalso : IGeradorDePix
{
    public PixGerado Gerar(CobrancaPix cobranca) => new($"PIXFALSO|{cobranca.Valor:0.00}|{cobranca.Identificador}", "<svg/>");
}

internal sealed class ClinicaFalsa : IDadosDaClinicaParaCobranca
{
    public DadosDaClinicaParaCobranca Dados { get; set; } = new(
        "Clínica Exemplo", "(00) 0000-0000", "Clínica Exemplo Fictícia Ltda", "00.000.000/0000-00", "Rua Fictícia, 100, Cidade Exemplo",
        "chave-ficticia@exemplo.invalid", "CLINICA EXEMPLO", "CIDADE");

    public Task<DadosDaClinicaParaCobranca> ObterAsync(CancellationToken ct = default) => Task.FromResult(Dados);
}

/// <summary>O financeiro falso: a lista de parcelas, que o teste altera (pagar, cancelar).</summary>
internal sealed class TitulosFalsos : ILeituraDeTitulosParaCobranca
{
    public List<ParcelaParaCobranca> Parcelas { get; } = [];

    public Dictionary<Guid, DateOnly> QuitadasEm { get; } = [];

    public void Pagar(Guid parcelaId, DateOnly em)
    {
        var i = Parcelas.FindIndex(p => p.ParcelaId == parcelaId);
        Parcelas[i] = Parcelas[i] with { Situacao = SituacaoDaParcela.Paga };
        QuitadasEm[parcelaId] = em;
    }

    public Task<IReadOnlyList<ParcelaParaCobranca>> ParcelasEmAbertoAsync(DateOnly vencendoAte, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<ParcelaParaCobranca>>(Parcelas.Where(p => p.Situacao == SituacaoDaParcela.EmAberto && p.SaldoEmAberto > 0 && p.Vencimento <= vencendoAte).ToList());

    public Task<IReadOnlyList<SituacaoAtualDaParcela>> SituacaoDasParcelasAsync(IReadOnlyCollection<Guid> parcelas, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<SituacaoAtualDaParcela>>(Parcelas.Where(p => parcelas.Contains(p.ParcelaId))
            .Select(p => new SituacaoAtualDaParcela(
                p.ParcelaId,
                p.Situacao,
                p.Situacao == SituacaoDaParcela.Paga ? 0 : p.SaldoEmAberto,
                QuitadasEm.TryGetValue(p.ParcelaId, out var q) ? q : null,
                p.Situacao == SituacaoDaParcela.Paga ? p.SaldoEmAberto : 0))
            .ToList());
}

/// <summary>Repositório em memória. Conta os salvamentos e só "grava" o que estava pendente quando salva.</summary>
internal sealed class RepositorioEmMemoria : IRepositorioDaCobranca
{
    private readonly List<object> _pendentes = [];

    public Regua? Regua { get; private set; }

    public List<EnvioDeCobranca> Envios { get; } = [];

    public List<PausaDaCobranca> Pausas { get; } = [];

    public List<RecusaDeContato> Recusas { get; } = [];

    public List<RegistroDaTrilhaDeCobranca> Trilha { get; } = [];

    public int Salvamentos { get; private set; }

    public Task<Regua?> ObterReguaAsync(CancellationToken ct = default) => Task.FromResult(Regua);

    public void Adicionar(Regua regua) => _pendentes.Add(regua);

    public void Adicionar(EnvioDeCobranca envio) => _pendentes.Add(envio);

    public void Adicionar(PausaDaCobranca pausa) => _pendentes.Add(pausa);

    public void Adicionar(RecusaDeContato recusa) => _pendentes.Add(recusa);

    public void Adicionar(RegistroDaTrilhaDeCobranca registro) => _pendentes.Add(registro);

    public Task<IReadOnlyList<PausaDaCobranca>> PausasEmVigorAsync(DateOnly dia, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<PausaDaCobranca>>(Pausas.Where(p => p.EncerradaEm is null && (p.Ate >= dia || (p.Motivo == MotivoDaPausa.PromessaDePagamento && !p.AvisoDeVencimentoGerado))).ToList());

    public Task<IReadOnlyList<PausaDaCobranca>> PausasDoDevedorAsync(Guid devedorId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<PausaDaCobranca>>(Pausas.Where(p => p.DevedorId == devedorId).ToList());

    public Task<PausaDaCobranca?> ObterPausaAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Pausas.FirstOrDefault(p => p.Id == id));

    public Task<IReadOnlySet<Guid>> DevedoresComRecusaAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlySet<Guid>>(Recusas.Where(r => r.Ativa).Select(r => r.DevedorId).ToHashSet());

    public Task<RecusaDeContato?> RecusaAtivaAsync(Guid devedorId, CancellationToken ct = default) =>
        Task.FromResult(Recusas.FirstOrDefault(r => r.DevedorId == devedorId && r.Ativa));

    public Task<IReadOnlySet<MarcaDeEtapa>> MarcasDasParcelasAsync(IReadOnlyCollection<Guid> parcelas, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlySet<MarcaDeEtapa>>(Envios.SelectMany(e => e.Itens)
            .Where(i => i.EtapaId is not null && parcelas.Contains(i.ParcelaId))
            .Select(i => new MarcaDeEtapa(i.ParcelaId, i.EtapaId!.Value)).ToHashSet());

    public Task<IReadOnlyList<MensagemAoPaciente>> MensagensAoPacienteAsync(DateOnly de, DateOnly ate, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<MensagemAoPaciente>>(Envios
            .Where(e => e.DiaDeReferencia >= de && e.DiaDeReferencia <= ate && e.FalaComOPaciente && e.Situacao != SituacaoDoEnvio.Cancelado)
            .Select(e => new MensagemAoPaciente(e.DevedorId, e.DiaDeReferencia)).ToList());

    public Task<bool> EtapaJaFoiUsadaAsync(Guid etapaId, CancellationToken ct = default) =>
        Task.FromResult(Envios.Any(e => e.EtapaId == etapaId || e.Itens.Any(i => i.EtapaId == etapaId)));

    public Task<EnvioDeCobranca?> ObterEnvioAsync(Guid id, CancellationToken ct = default) => Task.FromResult(Envios.FirstOrDefault(e => e.Id == id));

    public Task<IReadOnlyList<EnvioDeCobranca>> EnviosNaSituacaoAsync(SituacaoDoEnvio situacao, CanalDeCobranca? canal, int maximo, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<EnvioDeCobranca>>(Envios.Where(e => e.Situacao == situacao && (canal is null || e.Canal == canal)).Take(maximo).ToList());

    public Task<IReadOnlyList<EnvioDeCobranca>> EnviosEmAbertoAsync(int maximo, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<EnvioDeCobranca>>(Envios.Where(e => e.EmAberto && e.Situacao != SituacaoDoEnvio.NaoSeSabe).Take(maximo).ToList());

    public Task<IReadOnlyList<EnvioDeCobranca>> EnviosEmAbertoDasParcelasAsync(IReadOnlyCollection<Guid> parcelas, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<EnvioDeCobranca>>(Envios.Where(e => e.EmAberto && e.Situacao != SituacaoDoEnvio.NaoSeSabe && e.Itens.Any(i => parcelas.Contains(i.ParcelaId))).ToList());

    public Task<IReadOnlyList<EnvioDeCobranca>> EnviosDoDevedorAsync(Guid devedorId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<EnvioDeCobranca>>(Envios.Where(e => e.DevedorId == devedorId).ToList());

    public Task<IReadOnlyList<EnvioDeCobranca>> EnviosDoPeriodoAsync(DateOnly de, DateOnly ate, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<EnvioDeCobranca>>(Envios.Where(e => e.DiaDeReferencia >= de && e.DiaDeReferencia <= ate).ToList());

    public Task<IReadOnlyList<RegistroDaTrilhaDeCobranca>> TrilhaAsync(Guid? alvoId, int maximo, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<RegistroDaTrilhaDeCobranca>>(Trilha.Where(t => alvoId is null || t.AlvoId == alvoId).Take(maximo).ToList());

    public Task SalvarAsync(CancellationToken ct = default)
    {
        foreach (var o in _pendentes)
        {
            switch (o)
            {
                case Regua r: Regua = r; break;
                case EnvioDeCobranca e: Envios.Add(e); break;
                case PausaDaCobranca p: Pausas.Add(p); break;
                case RecusaDeContato r: Recusas.Add(r); break;
                case RegistroDaTrilhaDeCobranca t: Trilha.Add(t); break;
            }
        }

        _pendentes.Clear();
        Salvamentos++;
        return Task.CompletedTask;
    }
}

/// <summary>Monta parcelas fictícias com poucos parâmetros.</summary>
internal static class Fabrica
{
    public static readonly Guid Ana = new("00000000-0000-4000-8000-000000000a01");
    public static readonly Guid Bruno = new("00000000-0000-4000-8000-000000000b02");
    public static readonly Guid ConvenioX = new("00000000-0000-4000-8000-000000000c03");

    public static ParcelaParaCobranca Parcela(
        DateOnly vencimento,
        decimal valor = 200m,
        Guid? devedor = null,
        string nome = "Ana Exemplo Fictícia",
        string? email = "ana@exemplo.invalid",
        string? telefone = "(00) 90000-0001",
        bool autorizaEmail = true,
        bool autorizaWhatsApp = true,
        bool pediuParaNaoReceber = false,
        OrigemDoTitulo origem = OrigemDoTitulo.Particular,
        Guid? id = null) =>
        new(id ?? Guid.NewGuid(), Guid.NewGuid(), origem, devedor ?? Ana, nome, email, telefone, autorizaEmail, autorizaWhatsApp,
            pediuParaNaoReceber, valor, vencimento, SituacaoDaParcela.EmAberto, "Pacote fictício 1/3");

    public static DateOnly D(int dia, int mes = 3) => new(2027, mes, dia);
}

/// <summary>O módulo montado com falsos, como o contêiner montaria.</summary>
internal sealed class Cenario
{
    public Cenario(RelogioFalso? relogio = null, IRepositorioDaCobranca? repositorio = null, params DateOnly[] feriados)
    {
        Relogio = relogio ?? RelogioFalso.Em(2027, 3, 1);
        Calendario = new CalendarioFalso(feriados);
        Repositorio = repositorio ?? new RepositorioEmMemoria();
        Montador = new MontadorDeEnvios(new PixFalso());
        Executor = new ExecutorDaRegua(Repositorio, Titulos, Clinica, Montador, Email, Calendario, Relogio, Modo);
        Configuracao = new ConfiguracaoDaRegua(Repositorio, Clinica, Email, Usuario, Relogio, Modo);
        Acoes = new AcoesDaEquipe(Repositorio, Titulos, Clinica, Montador, Executor, Email, Calendario, Usuario, Relogio, Modo);
        Consultas = new ConsultasDaCobranca(Repositorio, Titulos, Clinica, Email, Calendario, Relogio, null, Modo);
    }

    public RelogioFalso Relogio { get; }

    public CalendarioFalso Calendario { get; }

    public IRepositorioDaCobranca Repositorio { get; }

    public RepositorioEmMemoria Memoria => (RepositorioEmMemoria)Repositorio;

    public TitulosFalsos Titulos { get; } = new();

    public ClinicaFalsa Clinica { get; } = new();

    public EmailFalso Email { get; } = new();

    /// <summary>Entrega de verdade por padrão; falso imita o modo Arquivo (homologação).</summary>
    public ModoDoEmailFalso Modo { get; } = new();

    public UsuarioFalso Usuario { get; } = UsuarioFalso.ComTudo();

    public MontadorDeEnvios Montador { get; }

    public ExecutorDaRegua Executor { get; }

    public ConfiguracaoDaRegua Configuracao { get; }

    public AcoesDaEquipe Acoes { get; }

    public ConsultasDaCobranca Consultas { get; }

    public async Task<Regua> LigarReguaAsync()
    {
        (await Configuracao.LigarAsync(true)).Ok.Should().BeTrue();
        return (await Repositorio.ObterReguaAsync())!;
    }
}

internal sealed class ModoDoEmailFalso : IModoDoEmail
{
    public bool EntregaDeVerdade { get; set; } = true;
}
