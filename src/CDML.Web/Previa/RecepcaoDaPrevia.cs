using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Acesso;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Integracoes.Calendario;
using CDML.Web.Contratos;
using CDML.Web.Ligacoes;
using Contraparte = CDML.Dominio.Cadastros.Contraparte;

namespace CDML.Web.Previa;

/// <summary>
/// A porta de dados em memória da prévia da recepção: as mesmas consultas do motor rodam sobre listas (LINQ em objetos). O que
/// se acrescenta só entra no salvar; o que se altera num registro lido fica na hora (é prévia: não há banco para desfazer).
/// </summary>
public sealed class DadosEmMemoria : IDadosDoFinanceiro
{
    private readonly object _trava = new();
    private readonly Dictionary<Type, List<object>> _tabelas = [];
    private readonly List<object> _pendentes = [];

    public IQueryable<T> Consultar<T>()
        where T : class => Lista<T>().AsQueryable();

    public IQueryable<T> Ler<T>()
        where T : class => Lista<T>().AsQueryable();

    public void Adicionar<T>(T entidade)
        where T : class
    {
        lock (_trava) _pendentes.Add(entidade);
    }

    public IReadOnlyList<T> Pendentes<T>()
        where T : class
    {
        lock (_trava) return _pendentes.OfType<T>().ToList();
    }

    public void Remover<T>(T entidade)
        where T : class
    {
        lock (_trava)
        {
            if (_tabelas.TryGetValue(typeof(T), out var l)) l.Remove(entidade);
        }
    }

    public Task<List<T>> ListarAsync<T>(IQueryable<T> consulta, CancellationToken ct = default) => Task.FromResult(consulta.ToList());

    public Task<T?> PrimeiroAsync<T>(IQueryable<T> consulta, CancellationToken ct = default) => Task.FromResult(consulta.FirstOrDefault());

    public Task<int> ContarAsync<T>(IQueryable<T> consulta, CancellationToken ct = default) => Task.FromResult(consulta.Count());

    public Task<bool> ExisteAsync<T>(IQueryable<T> consulta, CancellationToken ct = default) => Task.FromResult(consulta.Any());

    public Task<decimal> SomarAsync(IQueryable<decimal> consulta, CancellationToken ct = default) => Task.FromResult(consulta.Sum());

    public Task SalvarAsync(CancellationToken ct = default)
    {
        lock (_trava)
        {
            foreach (var e in _pendentes)
            {
                Tabela(e.GetType()).Add(e);
            }

            _pendentes.Clear();
        }

        return Task.CompletedTask;
    }

    public void Descartar()
    {
        lock (_trava) _pendentes.Clear();
    }

    /// <summary>Semente: entra direto, sem passar pelo salvar.</summary>
    public T Por<T>(T entidade)
        where T : class
    {
        lock (_trava) Tabela(typeof(T)).Add(entidade);
        return entidade;
    }

    private List<T> Lista<T>()
    {
        lock (_trava) return Tabela(typeof(T)).Cast<T>().ToList();
    }

    private List<object> Tabela(Type tipo)
    {
        if (!_tabelas.TryGetValue(tipo, out var l))
        {
            l = [];
            _tabelas[tipo] = l;
        }

        return l;
    }
}

/// <summary>
/// A recepção na prévia: profissionais com grade, pacientes, convênios e a agenda de hoje e da semana, fictícios e em todos os
/// estados (agendado, confirmado, chegou, em atendimento, atendido com guia enviada e com guia pendente, faltou, cancelado,
/// encaixe; carteirinha vencida e ausente; profissional sem grade; férias). Os serviços são os do motor; só os dados são
/// de mentira. Na prévia, a pessoa logada (UsuarioDaPrevia) está ligada à Dra. Lívia Moraes, para a "Minha agenda" mostrar algo.
/// </summary>
public sealed partial class RecepcaoDaPrevia
{
    private static readonly TimeSpan Brasilia = TimeSpan.FromHours(-3);
    private readonly object _trava = new();
    private readonly ICalendarioDeDiasUteis _calendario = new CalendarioBancario(new SemFeriadosLocais());
    private DadosEmMemoria? _dados;
    private HashSet<Guid>? _pacientesDaSemente;

    public IPacientesNaTela Pacientes(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new PacientesSobreOMotor(new ServicoDePacientes(dados, usuario, relogio, _calendario, new CDML.Aplicacao.Recepcao.BuscaParecida.BuscaParecidaEmMemoria(dados)), new ServicoDeMescla(dados, usuario, relogio, _calendario));
    }

    public IFilaNaTela Fila(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new FilaSobreOMotor(new ServicoDaFila(dados, usuario, relogio, _calendario));
    }

    public IAgendaNaTela Agenda(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new AgendaSobreOMotor(new ServicoDaAgenda(dados, usuario, relogio, _calendario), new ServicoDoAtendimento(dados, usuario, relogio, _calendario),
            new ConsultasDaRecepcao(dados, usuario, relogio, _calendario));
    }

    /// <summary>O WhatsApp da recepção na prévia: o motor de verdade, sobre os mesmos dados, com um envio que nunca fala com a Meta.</summary>
    /// <summary>
    /// A agenda que o consultório da prévia usa para levar o "em atendimento" e o "atendido" à recepção (B26). No sistema real o
    /// serviço do consultório grava o horário direto (com a permissão de atender); aqui o ato da recepção ganha só a permissão de
    /// registrar a chegada. Quem chama confere a de atender antes.
    /// </summary>
    public IAgendaNaTela AgendaParaOConsultorio(IServiceProvider sp)
        => AgendaComMaisUmaPermissao(sp, CDML.Aplicacao.Recepcao.PermissoesDaRecepcao.RegistrarChegada);

    /// <summary>
    /// Paciente que a recepção cadastrou DEPOIS de a prévia semear os dados (B21): ele não ganha o histórico clínico inventado e
    /// começa com o prontuário vazio, como no sistema real. Os pacientes da semente continuam com o histórico de demonstração.
    /// </summary>
    internal bool CadastradoNaDemonstracao(Guid pacienteId)
    {
        lock (_trava)
        {
            if (_dados is null || _pacientesDaSemente is null || _pacientesDaSemente.Contains(pacienteId)) return false;
            return _dados.Ler<CDML.Dominio.Recepcao.Paciente>().Any(p => p.Id == pacienteId);
        }
    }

    /// <summary>
    /// v120 (Devolver à espera): o "em atendimento" do agendamento volta a "chegou" (a chegada fica), pela mesma regra do domínio.
    /// No sistema real o serviço do consultório grava isso no mesmo salvamento; aqui a agenda da prévia é a da recepção.
    /// </summary>
    /// <param name="chegouPeloAtender">A chegada foi o próprio Atender que registrou. Na produção chegada e início têm o mesmo
    /// instante e o domínio reconhece; aqui o relógio anda entre as duas chamadas, então a prévia diz e desfaz a chegada.</param>
    internal async Task DevolverAEsperaAsync(IServiceProvider sp, Guid agendamentoId, bool chegouPeloAtender, CancellationToken ct)
    {
        var (dados, usuario, relogio) = Partes(sp);
        if (dados.Consultar<CDML.Dominio.Recepcao.Agendamento>().FirstOrDefault(a => a.Id == agendamentoId) is { } a)
        {
            if (!a.DevolverAEspera() && chegouPeloAtender && a.Situacao == CDML.Dominio.Recepcao.SituacaoDoAgendamento.Chegou)
            {
                a.DesfazerChegada(new CDML.Dominio.Financeiro.Autor(usuario.Id, usuario.Nome ?? "Prévia"), relogio.Agora);
            }

            await dados.SalvarAsync(ct);
        }
    }

    private AgendaSobreOMotor AgendaComMaisUmaPermissao(IServiceProvider sp, string permissao)
    {
        var (dados, usuario, relogio) = Partes(sp);
        var leitor = new ComMaisUmaPermissao(usuario, permissao);
        return new AgendaSobreOMotor(new ServicoDaAgenda(dados, leitor, relogio, _calendario), new ServicoDoAtendimento(dados, leitor, relogio, _calendario),
            new ConsultasDaRecepcao(dados, leitor, relogio, _calendario));
    }

    private sealed class ComMaisUmaPermissao(IUsuarioAtual usuario, string extra) : IUsuarioAtual
    {
        public Guid? Id => usuario.Id;
        public string Nome => usuario.Nome;
        public bool Pode(string permissao) => permissao == extra || usuario.Pode(permissao);
    }

    public CDML.Web.Contratos.IWhatsAppNaTela WhatsApp(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new WhatsAppSobreOMotor(new CDML.Aplicacao.Recepcao.WhatsApp.ServicoDoWhatsApp(dados, usuario, relogio, _calendario, new WhatsAppDaPrevia.EnvioDaPrevia()));
    }

    /// <summary>O balcão na prévia: o motor de verdade (ServicoDoBalcao) sobre os mesmos dados fictícios.</summary>
    public IBalcaoNaTela Balcao(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new BalcaoSobreOMotor(new ServicoDoBalcao(dados, usuario, relogio, _calendario, Pix(sp)));
    }

    /// <summary>As entradas e saídas na prévia (caixa simples): o mesmo motor do balcão sobre os dados fictícios.</summary>
    public IEntradasESaidasNaTela EntradasESaidas(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new EntradasESaidasSobreOMotor(new ServicoDoBalcao(dados, usuario, relogio, _calendario, Pix(sp), sp.GetService<CDML.Aplicacao.Recursos.IServicoDeRecursos>()));
    }

    /// <summary>v100: trocar o atendimento e ajustar o valor na prévia: o motor de verdade sobre os dados fictícios.</summary>
    public ITrocaDeAtendimentoNaTela TrocaDeAtendimento(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new TrocaDeAtendimentoSobreOMotor(new ServicoDaTrocaDeAtendimento(dados, usuario, relogio, _calendario));
    }

    /// <summary>v118 (A1): corrigir o profissional ou o paciente do horário, na prévia: o motor de verdade sobre os dados fictícios.</summary>
    public ICorrecaoDoHorarioNaTela CorrecaoDoHorario(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new CorrecaoDoHorarioSobreOMotor(new ServicoDaCorrecaoDoHorario(dados, usuario, relogio, _calendario, new CDML.Aplicacao.Financeiro.ContaNaCorrecaoDoAtendimento(dados, usuario, relogio)));
    }

    /// <summary>v109: acrescentar procedimento na recepção, na prévia: o motor de verdade sobre os dados fictícios.</summary>
    public IProcedimentosNoBalcaoNaTela ProcedimentosNoBalcao(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new ProcedimentosNoBalcaoSobreOMotor(new ServicoDosProcedimentosNoBalcao(dados, usuario, relogio, _calendario));
    }

    public ITabelaDoParticularNaTela TabelaDoParticular(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new TabelaDoParticularSobreOMotor(new ServicoDaTabelaDoParticular(dados, usuario, relogio));
    }

    /// <summary>v93: Serviços e preços na prévia: o motor de verdade sobre os dados fictícios.</summary>
    public CDML.Web.Ligacoes.IServicosEPrecosNaTela ServicosEPrecos(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new CDML.Web.Ligacoes.ServicosEPrecosSobreOMotor(new CDML.Aplicacao.Cadastros.Servicos.ServicoDosServicosEPrecos(dados, usuario, relogio,
            new ServicoDaAgenda(dados, usuario, relogio, _calendario)));
    }

    /// <summary>O passo "Valores e repasse" do profissional (v88) na prévia: o motor de verdade sobre os dados fictícios.</summary>
    public CDML.Aplicacao.Cadastros.Profissionais.IGravacaoDosValoresDoProfissional ValoresDoProfissional(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new CDML.Aplicacao.Financeiro.Particular.GravacaoDosValoresDoProfissional(dados, usuario, relogio);
    }

    /// <summary>
    /// A central de relatórios na prévia: o motor de verdade (CentralDeRelatorios e as leituras que ela reusa) sobre os mesmos
    /// dados fictícios. O que está em aberto vem da leitura do financeiro.
    /// </summary>
    public CDML.Aplicacao.Analise.Relatorios.ICentralDeRelatorios Relatorios(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new CDML.Aplicacao.Analise.Relatorios.CentralDeRelatorios(dados, usuario, relogio,
            new CDML.Aplicacao.Financeiro.Particular.LeiturasDoParticular(dados, usuario, relogio),
            new CDML.Aplicacao.Financeiro.Servicos.RelatoriosDoFinanceiro(dados, usuario, relogio, _calendario),
            new CDML.Aplicacao.Faturamento.Servicos.ConsultasDoFaturamento(dados, usuario, relogio),
            new CDML.Aplicacao.Recepcao.Retencao.ServicoDaRetencao(dados, usuario, relogio, _calendario, new WhatsAppDaPrevia.EnvioDaPrevia()),
            recursos: sp.GetService<CDML.Aplicacao.Recursos.IServicoDeRecursos>(),
            repasses: sp.GetService<CDML.Aplicacao.Financeiro.IServicoDeRepasses>());
    }

    /// <summary>O estoque na prévia: o motor de verdade sobre os insumos fictícios.</summary>
    public CDML.Aplicacao.Financeiro.Estoque.ServicoDeEstoque Estoque(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new CDML.Aplicacao.Financeiro.Estoque.ServicoDeEstoque(dados, usuario, relogio);
    }

    /// <summary>A NFS-e na prévia: o motor de verdade sobre os pagamentos fictícios.</summary>
    public CDML.Aplicacao.Financeiro.Nfse.IServicoDaNfse Nfse(IServiceProvider sp)
    {
        var (dados, usuario, relogio) = Partes(sp);
        return new CDML.Aplicacao.Financeiro.Nfse.ServicoDaNfse(dados, usuario, relogio);
    }

    private static IGeradorDePix Pix(IServiceProvider sp) => sp.GetService<IGeradorDePix>() ?? new CDML.Integracoes.Pix.GeradorDePixEstatico();

    /// <summary>O nome do paciente na base da prévia, sem a permissão da recepção (o documento sem atendimento do consultório).</summary>
    internal string? NomeDoPaciente(IServiceProvider sp, Guid pacienteId)
    {
        var (dados, _, _) = Partes(sp);
        return dados.Ler<CDML.Dominio.Cadastros.Contraparte>()
            .Where(c => c.Id == pacienteId && c.Tipo == CDML.Dominio.Cadastros.TipoDeContraparte.Paciente).Select(c => c.Nome).FirstOrDefault();
    }

    /// <summary>As faltas do paciente na agenda da prévia, como itens do histórico (linha do tempo, 22/11/2026).</summary>
    internal IReadOnlyList<CDML.Aplicacao.Consultorio.ItemDoHistorico> FaltasDoPaciente(IServiceProvider sp, Guid pacienteId)
    {
        var (d, _, _) = Partes(sp);
        var nomes = d.Ler<ProfissionalDaClinica>().ToDictionary(p => p.Id, p => p.Nome);
        return d.Ler<Agendamento>().Where(a => a.PacienteId == pacienteId && a.Situacao == SituacaoDoAgendamento.Faltou).AsEnumerable()
            .Select(a =>
            {
                var quem = nomes.GetValueOrDefault(a.ProfissionalId) ?? "profissional";
                var em = a.FaltaEm ?? new DateTimeOffset(a.Data.ToDateTime(a.Inicio), TimeSpan.FromHours(-3));
                return new CDML.Aplicacao.Consultorio.ItemDoHistorico(CDML.Aplicacao.Consultorio.TipoNoHistorico.Falta, a.Id, null, em,
                    $"Faltou: {Agendamento.Rotulo(a.Tipo)} com {quem}",
                    $"{a.Data.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture)} às {a.Inicio.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture)}", quem);
            }).ToList();
    }

    /// <summary>v107: o id do profissional fictício dos documentos da prévia pelo nome (para o endereço da assinatura da prévia).</summary>
    internal Guid? ProfissionalPeloNome(IServiceProvider sp, string nome) =>
        Partes(sp).Item1.Ler<ProfissionalDaClinica>().FirstOrDefault(p => p.Nome == nome)?.Id;

    private (DadosEmMemoria, IUsuarioAtual, IRelogio) Partes(IServiceProvider sp)
    {
        var relogio = sp.GetRequiredService<IRelogio>();
        lock (_trava)
        {
            if (_dados is null)
            {
                _dados = Semear(relogio.Hoje, relogio.Agora, _calendario);
                BalcaoDaPrevia.Semear(_dados, relogio.Hoje, _calendario, Pix(sp));
                SemearAniversarios(_dados, relogio.Hoje, relogio.Agora);
                RecibosDaPrevia.Semear(_dados, relogio.Hoje);
                EstoqueDaPrevia.Semear(_dados, relogio.Hoje, relogio.Agora);
                SemearPacotes(_dados, relogio, _calendario);
                SemearPreConsulta(_dados, relogio.Hoje, relogio.Agora);
                if (sp.GetService<IConfiguration>()?["Previa:ReservadosDosRobos"] == "true") SemearReservadosDosRobos(_dados, relogio.Hoje, relogio.Agora);
                // v95: a mesma conversão da partida (o preço por especialidade ganha o tipo de atendimento dele).
                CDML.Aplicacao.Cadastros.Servicos.ServicosSemEspecialidade.RodarAsync(_dados, relogio.Agora).GetAwaiter().GetResult();
                _dados.Por(ConfiguracaoDaNfse.Definir(null, "4.01", "040101", 2m, "Serviço médico", new Autor(null, "Joana Exemplo"), relogio.Agora));
                _pacientesDaSemente = _dados.Ler<CDML.Dominio.Recepcao.Paciente>().Select(p => p.Id).ToHashSet();
            }
        }

        return (_dados, new QuemEntrouNaPrevia(sp.GetRequiredService<IUsuarioAtual>()), relogio);
    }

    /// <summary>
    /// Na prévia, quem entra (qualquer login) é a pessoa fictícia da prévia: os dados semeados ligam a Dra. Lívia ao id
    /// fixo da prévia, e a "Minha agenda" acha a agenda dela por esse id. As permissões continuam as de quem entrou
    /// (inclusive o "ver como" da prévia).
    /// </summary>
    private sealed class QuemEntrouNaPrevia(IUsuarioAtual usuario) : IUsuarioAtual
    {
        public Guid? Id => UsuarioDaPrevia.IdFixo;
        public string Nome => usuario.Nome;
        public bool Pode(string permissao) => usuario.Pode(permissao);
    }

    private static DadosEmMemoria Semear(DateOnly hoje, DateTimeOffset agoraReal, ICalendarioDeDiasUteis calendario)
    {
        var d = new DadosEmMemoria();
        var autor = new Autor(null, "Joana Matos");
        DateTimeOffset Em(DateOnly dia, int h, int m) => new(dia.ToDateTime(new TimeOnly(h, m)), Brasilia);
        var agora = Em(hoje, 7, 30);

        // Convênios (só o nome aparece na recepção).
        Guid Convenio(string nome, string ans)
        {
            var c = d.Por(Contraparte.Criar(TipoDeContraparte.Convenio, nome, null, agora));
            return d.Por(ConvenioDeFaturamento.Criar(c.Id, ans, 30, 30, ExigenciaDeAutorizacao.Nunca, null, Guid.NewGuid(), agora)).Id;
        }

        var aurora = Convenio("Convênio Fictício E", "300001");
        var vitalis = Convenio("Convênio Fictício G", "300002");
        var costa = Convenio("Convênio Fictício F", "300003");

        // Profissionais e grades.
        IEnumerable<TurnoDaAgenda> Dias(int h1, int h2, bool almoco, params DayOfWeek[] dias) => dias.Select(dia =>
            new TurnoDaAgenda(dia, new TimeOnly(h1, 0), new TimeOnly(h2, 0), almoco ? new TimeOnly(12, 0) : null, almoco ? new TimeOnly(13, 0) : null));
        DayOfWeek[] util = [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday];

        // O que a clínica atende vem do catálogo inicial (o mesmo da primeira configuração); cada profissional escolhe dele.
        SemearCatalogo(d, autor, agora);
        var livia = d.Por(ProfissionalDaClinica.Criar("Dra. Lívia Moraes", "CRM", "100201", "SP", "225125", "Clínica geral", null, agora));
        var caio = d.Por(ProfissionalDaClinica.Criar("Dr. Caio Bittencourt", "CRM", "100202", "SP", "225250", "Ginecologia", null, agora));
        var teresa = d.Por(ProfissionalDaClinica.Criar("Dra. Teresa Aguiar", "CRM", "100203", "SP", "225155", "Endocrinologia", null, agora));
        var rafael = d.Por(ProfissionalDaClinica.Criar("Psic. Rafael Queiroz", "CRP", "100204", "SP", "251510", "Psicologia", null, agora));

        var gestora = UsuarioDaPrevia.IdFixo;
        d.Por(UsuarioDeMentira("Dra. Lívia Moraes", gestora, agora));
        d.Por(UsuarioDeMentira("Joana Matos", Guid.NewGuid(), agora));
        d.Por(UsuarioDeMentira("Dr. Caio Bittencourt", Guid.NewGuid(), agora));
        d.Por(AgendaDoProfissional.Criar(livia.Id, 30, Dias(8, 17, true, util), "10101012", gestora, autor, agora));
        d.Por(AgendaDoProfissional.Criar(caio.Id, 20, Dias(8, 12, false, [.. util, DayOfWeek.Saturday]), null, null, autor, agora));
        d.Por(AgendaDoProfissional.Criar(teresa.Id, 30, Dias(13, 18, false, DayOfWeek.Monday, DayOfWeek.Wednesday, DayOfWeek.Friday), "10101012", null, autor, agora));

        // Pacientes (nomes, CPF e telefones inventados; o CPF tem só os dígitos verificadores certos).
        var n = 0;
        Guid Paciente(string nome, DateOnly? nascimento, string? social = null, string? responsavel = null, bool ficha = true)
        {
            n++;
            var c = Contraparte.Criar(TipoDeContraparte.Paciente, nome, Cpf($"7{n:D2}314{n:D2}5"[..9]), agora);
            c.DefinirContato(null, $"(00) 9{n:D4}-{1000 + n:D4}", null);
            d.Por(c);
            if (ficha)
            {
                d.Por(CDML.Dominio.Recepcao.Paciente.Criar(c, new FichaInformada(social, nascimento, SexoDoPaciente.NaoInformado, null, responsavel,
                    responsavel is null ? null : "Mãe", null, null, null), hoje, autor, agora));
            }

            return c.Id;
        }

        var helena = Paciente("Helena Prado Nunes", new DateOnly(1985, 3, 14));
        var jose = Paciente("José Roberto Alves", new DateOnly(1958, 7, 2));
        var marta = Paciente("Marta Coelho Dias", new DateOnly(1972, 11, 30));
        var dalva = Paciente("Dalva Pimentel Rocha", new DateOnly(1949, 1, 21));
        var tiago = Paciente("Tiago Leal Pires", new DateOnly(1990, 5, 8));
        var rui = Paciente("Rui Valadares Neto", new DateOnly(1966, 9, 17));
        var otavio = Paciente("Otávio Rezende Lima", new DateOnly(1979, 4, 3));
        var bianca = Paciente("Bianca Furtado Reis", new DateOnly(1995, 12, 12));
        var lucas = Paciente("Lucas Henrique Barros", new DateOnly(1988, 6, 25));
        var irene = Paciente("Irene Castro Lobo", new DateOnly(1961, 2, 9));
        var davi = Paciente("Davi Nogueira Paz", hoje.AddYears(-9).AddDays(-40), responsavel: "Clara Nogueira Paz");
        var lia = Paciente("Paulo Sampaio Torres", new DateOnly(1993, 8, 19), social: "Lia Sampaio Torres");
        Paciente("Sérgio Antunes Braga", null, ficha: false);

        void Carteirinha(Guid paciente, Guid convenio, string numero, DateOnly? validade) =>
            d.Por(CarteirinhaDoPaciente.Criar(paciente, convenio, numero, validade, autor, agora));
        Carteirinha(helena, aurora, "AUR-0042-7781", hoje.AddYears(1));
        Carteirinha(jose, aurora, "AUR-0042-1190", hoje.AddMonths(8));
        Carteirinha(lucas, aurora, "AUR-0042-5523", hoje.AddMonths(3));
        Carteirinha(tiago, vitalis, "VIT-88120-3", hoje.AddYears(2));
        Carteirinha(rui, costa, "CV-551209", hoje.AddDays(-10));

        // A agenda de hoje, em todos os estados.
        Agendamento Marcar(Guid paciente, ProfissionalDaClinica p, DateOnly dia, int h, int m, TipoDeAgendamento tipo, Guid? convenio, int duracao = 30, bool encaixe = false) =>
            d.Por(Agendamento.Marcar(paciente, p.Id, dia, new TimeOnly(h, m), duracao, tipo, convenio, encaixe, null, null, autor, agora));
        var fimDoDia = hoje.ToDateTime(new TimeOnly(23, 59));

        // Salas e a sala padrão de cada profissional; o Dr. Caio também atende por ordem de chegada (sem horário).
        var c1 = d.Por(SalaDeAtendimento.Criar("Consultório 1", autor, agora));
        var c2 = d.Por(SalaDeAtendimento.Criar("Consultório 2", autor, agora));
        var exames = d.Por(SalaDeAtendimento.Criar("Sala de exames", autor, agora));
        d.Por(SalaDeAtendimento.Criar("Consultório 3", autor, agora));
        d.Ler<AgendaDoProfissional>().First(x => x.Id == livia.Id).DefinirAtendimento(false, c1.Id, autor, agora);
        d.Ler<AgendaDoProfissional>().First(x => x.Id == teresa.Id).DefinirAtendimento(false, c2.Id, autor, agora);
        d.Ler<AgendaDoProfissional>().First(x => x.Id == caio.Id).DefinirAtendimento(true, exames.Id, autor, agora);
        void Chamar(Agendamento a, Guid paciente, SalaDeAtendimento sala, DateTimeOffset quando)
        {
            var c = d.Ler<Contraparte>().First(x => x.Id == paciente);
            var social = d.Ler<CDML.Dominio.Recepcao.Paciente>().FirstOrDefault(x => x.Id == paciente)?.NomeSocial;
            // A chamada semeada nunca fica depois de agora: aberta antes das 9h, a prévia não pode ter uma chamada "no futuro".
            var ate = agoraReal.AddMinutes(-5);
            d.Por(ChamadaDoPaciente.Registrar(a, CDML.Dominio.Recepcao.Paciente.NomeParaChamar(c.Nome, social), sala, autor, quando > ate ? ate : quando));
        }

        var a1 = Marcar(otavio, livia, hoje, 8, 0, TipoDeAgendamento.Retorno, null);
        a1.Confirmar(autor, agora); a1.RegistrarChegada(hoje, autor, Em(hoje, 7, 52)); a1.MarcarAtendido(autor, Em(hoje, 8, 31));
        var a2 = Marcar(helena, livia, hoje, 8, 30, TipoDeAgendamento.Retorno, aurora);
        a2.RegistrarChegada(hoje, autor, Em(hoje, 8, 22)); Chamar(a2, helena, c1, Em(hoje, 8, 33)); a2.IniciarAtendimento(Em(hoje, 8, 34)); a2.MarcarAtendido(autor, Em(hoje, 9, 2)); a2.RegistrarGuia(Guid.NewGuid());
        var a3 = Marcar(jose, livia, hoje, 9, 0, TipoDeAgendamento.Consulta, aurora);
        a3.Confirmar(autor, agora); a3.RegistrarChegada(hoje, autor, Em(hoje, 8, 51)); Chamar(a3, jose, c1, Em(hoje, 9, 4)); a3.IniciarAtendimento(Em(hoje, 9, 5));
        var a4 = Marcar(marta, livia, hoje, 9, 30, TipoDeAgendamento.Consulta, null);
        a4.RegistrarChegada(hoje, autor, Em(hoje, 9, 21));
        Marcar(bianca, livia, hoje, 10, 0, TipoDeAgendamento.Consulta, null).Confirmar(autor, agora);
        Marcar(lucas, livia, hoje, 10, 30, TipoDeAgendamento.Consulta, aurora);
        Marcar(dalva, livia, hoje, 11, 0, TipoDeAgendamento.Retorno, null).Cancelar("A paciente pediu para remarcar (viagem)", autor, agora);
        Marcar(lia, livia, hoje, 14, 0, TipoDeAgendamento.Consulta, null);

        Marcar(irene, caio, hoje, 8, 0, TipoDeAgendamento.Exame, vitalis, 20).RegistrarFalta(autor, Em(hoje, 8, 40), fimDoDia);
        var b2 = Marcar(tiago, caio, hoje, 8, 20, TipoDeAgendamento.Exame, vitalis, 20);
        b2.RegistrarChegada(hoje, autor, Em(hoje, 8, 12)); Chamar(b2, tiago, exames, Em(hoje, 8, 24)); b2.MarcarAtendido(autor, Em(hoje, 8, 44));
        b2.MarcarGuiaPendente("Falta o código do procedimento do exame: informe o código em Convênios › Sem guia e crie a guia (ou ponha o código no tipo de atendimento, em Serviços e preços).");
        Marcar(rui, caio, hoje, 8, 40, TipoDeAgendamento.Exame, costa, 20).RegistrarChegada(hoje, autor, Em(hoje, 9, 31));
        Marcar(davi, caio, hoje, 9, 10, TipoDeAgendamento.Exame, null, 20, encaixe: true);

        // Amanhã (o próximo dia útil) e o resto da semana.
        var amanha = calendario.ProximoDiaUtil(hoje.AddDays(1));
        Marcar(helena, livia, amanha, 8, 0, TipoDeAgendamento.Consulta, aurora);
        Marcar(jose, livia, amanha, 8, 30, TipoDeAgendamento.Retorno, aurora);
        Marcar(marta, livia, amanha, 9, 0, TipoDeAgendamento.Retorno, null).Confirmar(autor, agora);
        Marcar(rui, caio, amanha, 8, 0, TipoDeAgendamento.Exame, costa, 20);
        Marcar(irene, caio, amanha, 8, 20, TipoDeAgendamento.Exame, vitalis, 20);
        for (var i = 2; i <= 6; i++)
        {
            var dia = hoje.AddDays(i);
            if (dia.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) continue;
            Marcar(bianca, livia, dia, 10, 0, TipoDeAgendamento.Retorno, null);
            Marcar(otavio, livia, dia, 14, 30, TipoDeAgendamento.Consulta, null);
            if (dia.DayOfWeek is DayOfWeek.Monday or DayOfWeek.Wednesday or DayOfWeek.Friday)
            {
                Marcar(dalva, teresa, dia, 13, 0, TipoDeAgendamento.Consulta, null);
            }
        }

        // Teresa atende hoje se for segunda, quarta ou sexta.
        if (hoje.DayOfWeek is DayOfWeek.Monday or DayOfWeek.Wednesday or DayOfWeek.Friday)
        {
            Marcar(bianca, teresa, hoje, 13, 30, TipoDeAgendamento.Retorno, null);
        }

        // A fila de agora (relativa à hora em que a prévia sobe): quem espera há muito, prioridades legais e os sem horário.
        // "Há N minutos" nunca volta para ontem, e o horário marcado a partir dele nunca passa da meia-noite (a prévia sobe a
        // qualquer hora: de madrugada ou perto da meia-noite, o horário relativo fica preso ao dia de hoje).
        var inicioDeHoje = new DateTimeOffset(hoje.ToDateTime(TimeOnly.MinValue), agoraReal.Offset);
        DateTimeOffset Ha(int minutos) { var t = agoraReal.AddMinutes(-minutos); return t < inicioDeHoje ? inicioDeHoje : t; }
        TimeOnly HoraDe(DateTimeOffset t) { var h = new TimeOnly(t.Hour, t.Minute / 10 * 10); return h > new TimeOnly(22, 0) ? new TimeOnly(22, 0) : h; }
        var bento = Paciente("Bento Arruda Lins", new DateOnly(1941, 6, 4));
        var cecilia = Paciente("Cecília Duarte Moura", new DateOnly(1994, 10, 2));
        var nair = Paciente("Nair Fontes Abreu", new DateOnly(1944, 3, 28));
        var gustavo = Paciente("Gustavo Ramos Teles", new DateOnly(1986, 1, 15));
        // A agenda de 15 em 15, sem grade, como a do profissional importado (dono, 24/11/2026): horários curtos e dois ao mesmo tempo.
        foreach (var (paciente, h, m) in new[] { (tiago, 9, 0), (nair, 9, 15), (cecilia, 9, 15), (gustavo, 9, 30), (lia, 9, 45), (davi, 10, 0) })
        {
            Marcar(paciente, rafael, amanha, h, m, TipoDeAgendamento.Consulta, null, 15, encaixe: true);
        }
        var x1 = Marcar(bento, livia, hoje, HoraDe(Ha(50)).Hour, HoraDe(Ha(50)).Minute, TipoDeAgendamento.Consulta, aurora, encaixe: true);
        x1.RegistrarChegada(hoje, autor, Ha(41));
        var x2 = Marcar(cecilia, livia, hoje, HoraDe(Ha(20)).Hour, HoraDe(Ha(20)).Minute, TipoDeAgendamento.Consulta, null, encaixe: true);
        x2.MarcarPrioridade(CondicaoDePrioridade.Gestante);
        x2.RegistrarChegada(hoje, autor, Ha(14));
        var x3 = d.Por(Agendamento.ChegadaSemHorario(nair, caio.Id, hoje, 20, TipoDeAgendamento.Exame, null, CondicaoDePrioridade.MobilidadeReduzida, null, autor, Ha(33)));
        Chamar(x3, nair, exames, Ha(2));
        d.Por(Agendamento.ChegadaSemHorario(gustavo, caio.Id, hoje, 20, TipoDeAgendamento.Exame, vitalis, CondicaoDePrioridade.Nenhuma, null, autor, Ha(8)));
        var rui1 = d.Ler<Agendamento>().First(x => x.PacienteId == rui && x.Data == hoje);
        Chamar(rui1, rui, exames, Ha(26));

        // Pré-cadastro de quem chegou sem cadastro (ficha incompleta) e um cadastro duplicado da Helena, para a mescla.
        var semCadastro = Contraparte.Criar(TipoDeContraparte.Paciente, "Vera Lúcia Campos", null, agora);
        semCadastro.DefinirContato(null, "(00) 98888-7001", null);
        d.Por(semCadastro);
        d.Por(CDML.Dominio.Recepcao.Paciente.PreCadastrar(semCadastro, new FichaInformada(null, new DateOnly(1970, 5, 5), SexoDoPaciente.NaoInformado, null, null, null, null, null, null), hoje, autor, agora));
        var helena2 = Contraparte.Criar(TipoDeContraparte.Paciente, "Helena Prado Nunes", null, agora);
        helena2.DefinirContato("helena.exemplo@previa.exemplo", "(00) 98888-7002", "Rua Fictícia, 100");
        d.Por(helena2);
        d.Por(CDML.Dominio.Recepcao.Paciente.PreCadastrar(helena2, new FichaInformada(null, new DateOnly(1985, 3, 14), SexoDoPaciente.NaoInformado, null, null, null, null, null, null), hoje, autor, agora));

        // A ficha completa: contatos, declaração emitida, uma falta antiga e guias com e sem senha (sem valor).
        d.Por(ContatoComPaciente.Registrar(helena, MeioDeContato.Telefone, "Confirmou o retorno de hoje; pediu horário de manhã.", autor, agora.AddDays(-1)));
        d.Por(ContatoComPaciente.Registrar(helena, MeioDeContato.WhatsApp, "Avisou que vai trazer a carteirinha nova.", autor, agora.AddDays(-6)));
        d.Por(DeclaracaoEmitida.Registrar(a2, $"{hoje:yyyy}-{a2.Id.ToString("N")[..8].ToUpperInvariant()}", autor, Em(hoje, 9, 3)));
        var antiga = Marcar(helena, livia, hoje.AddDays(-30), 9, 0, TipoDeAgendamento.Consulta, aurora);
        antiga.RegistrarFalta(autor, Em(hoje.AddDays(-30), 9, 40), fimDoDia);
        var profissionalDaGuia = livia.ParaGuia();
        var comSenha = Guia.Criar(900101, new DadosDaGuia(TipoDeGuia.Consulta, aurora, helena, "Helena Prado Nunes", "AUR-0042-7781", hoje.AddYears(1), hoje, profissionalDaGuia,
            "SEN-55120", hoje.AddDays(20), [("10101012", null, 1)], null, TipoDeConsulta.Retorno), autor, agora);
        d.Por(comSenha);
        d.Por(Guia.Criar(900102, new DadosDaGuia(TipoDeGuia.Consulta, aurora, helena, "Helena Prado Nunes", "AUR-0042-7781", hoje.AddYears(1), hoje.AddDays(-30), profissionalDaGuia,
            null, null, [("10101012", null, 1)], null, TipoDeConsulta.Primeira), autor, agora));

        d.Por(BloqueioDaAgenda.Criar(caio.Id, hoje.AddDays(7), hoje.AddDays(11), null, null, "Férias", autor, agora));
        d.Por(BloqueioDaAgenda.Criar(null, hoje.AddDays(2), hoje.AddDays(2), new TimeOnly(16, 0), new TimeOnly(17, 0), "Manutenção do ar-condicionado", autor, agora));
        WhatsAppDaPrevia.Semear(d, hoje, calendario, agora);
        SemearAgendaDeVerdade(d, hoje, calendario, autor, agora);
        SemearAutorizacoes(d, hoje, calendario, autor, agora, agoraReal);
        WhatsAppDaPrevia.SemearPedidos(d, hoje, calendario, agora);
        SemearPendencias(d, hoje, autor, agora);
        SemearMesa(d, hoje, agoraReal, autor, agora);
        SemearRetencao(d, hoje, agora);
        SemearCrm(d, autor, agora);
        SemearPedidosDoPortal(d, hoje, calendario, agora);
        SemearTermoEDocumentos(d, autor, agora);
        SemearAFazer(d, hoje, calendario, autor, agora);   // v115
        return d;
    }

    /// <summary>Usuário fictício para a lista "ligar ao usuário" (só nome; sem senha de verdade).</summary>
    private static Usuario UsuarioDeMentira(string nome, Guid id, DateTimeOffset agora)
    {
        var u = new Usuario(nome, $"{Guid.NewGuid():N}@previa.exemplo", Guid.Empty, "previa", agora, agora);
        typeof(Usuario).GetProperty(nameof(Usuario.Id))!.SetValue(u, id);
        return u;
    }

    /// <summary>Um CPF fictício: nove números quaisquer e os dois dígitos verificadores calculados.</summary>
    internal static string Cpf(string noveDigitos)
    {
        var digitos = noveDigitos.Select(c => c - '0').ToList();
        for (var n = 9; n <= 10; n++)
        {
            var soma = Enumerable.Range(0, n).Sum(i => digitos[i] * (n + 1 - i));
            var resto = soma % 11;
            digitos.Add(resto < 2 ? 0 : 11 - resto);
        }

        return string.Concat(digitos);
    }
}
