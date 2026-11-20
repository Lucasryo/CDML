using CDML.Aplicacao.Cadastros;
using CDML.Aplicacao.Cadastros.Especialidades;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;

namespace CDML.Web.Implantacao;

/// <summary>O relógio do semeador: ele anda pelos dias, para cada passo acontecer na hora certa pelas regras de verdade.</summary>
public sealed class RelogioDoSemeador(DateTimeOffset agora) : IRelogio
{
    public static readonly TimeSpan Brasilia = TimeSpan.FromHours(-3);

    public DateTimeOffset Agora { get; private set; } = agora;

    public DateOnly Hoje => DateOnly.FromDateTime(Agora.ToOffset(Brasilia).DateTime);

    public void Em(DateOnly dia, int hora, int minuto = 0) => Agora = new DateTimeOffset(dia.ToDateTime(new TimeOnly(hora, minuto)), Brasilia);

    public void Voltar(DateTimeOffset agora) => Agora = agora;
}

/// <summary>Quem age pelo semeador: pode tudo, como o Master, e assina como "Semeador fictício" em toda a trilha.</summary>
public sealed class UsuarioDoSemeador : IUsuarioAtual
{
    public static readonly Guid IdFixo = Guid.Parse("5e3ead00-f1c7-4e10-9000-000000000001");

    public Guid? Id => IdFixo;

    public string Nome => "Semeador fictício";

    public bool Pode(string permissao) => true;
}

/// <summary>O que o semeador criou (o resumo impresso no fim).</summary>
public sealed class ResumoDoSemeador
{
    public int Profissionais { get; set; }
    public int Convenios { get; set; }
    public int Pacientes { get; set; }
    public int Carteirinhas { get; set; }
    public int Agendamentos { get; set; }
    public int Atendidos { get; set; }
    public int Faltas { get; set; }
    public int Cancelados { get; set; }
    public int Recebimentos { get; set; }
    public int Estornos { get; set; }
    public int CaixasFechados { get; set; }
    public int ContasAPagar { get; set; }
    public int ContasPagas { get; set; }
    public int ContasAReceber { get; set; }
    public int Recados { get; set; }
    public int RecadosInternos { get; set; }
    public int PacotesVendidos { get; set; }
    public int NotasPreparadas { get; set; }
    public List<string> Recusas { get; } = [];

    public override string ToString() =>
        $"Profissionais {Profissionais} · convênios {Convenios} · pacientes {Pacientes} (carteirinhas {Carteirinhas}) · agendamentos {Agendamentos} " +
        $"(atendidos {Atendidos}, faltas {Faltas}, cancelados {Cancelados}) · recebimentos no balcão {Recebimentos} (estornos {Estornos}) · " +
        $"caixas fechados {CaixasFechados} · contas a pagar {ContasAPagar} (pagas {ContasPagas}) · contas a receber {ContasAReceber} · " +
        $"recados {Recados} · recados internos {RecadosInternos} · pacotes vendidos {PacotesVendidos} · notas preparadas {NotasPreparadas} · " +
        $"passos recusados pelas regras {Recusas.Count}";
}

/// <summary>
/// Os dados fictícios para teste de uso (pedido do dono, 19/11/2026): ~50 pacientes, 4 profissionais, agenda dos últimos 30 dias e
/// dos próximos 14, chegadas, recebimentos no balcão (ao marcar ou na chegada), atendimentos, faltas, cancelamentos, caixas do dia,
/// contas a pagar e a receber, recados e pacotes. Tudo pelos SERVIÇOS de verdade (as regras valem: o que a regra recusa fica no
/// resumo como recusa), com o relógio andando dia a dia, para os números baterem por construção. Semente fixa: a mesma base
/// sempre. Nunca envia nada para fora (e-mail, WhatsApp, PIX dinâmico e NFS-e ficam desligados) e nunca muda a configuração
/// da clínica (razão social, CNPJ, chave PIX): só preenche o que estiver vazio na tabela do particular e no plano de contas.
/// Depois do teste, o banco volta pelo backup (docs/implantacao.md, "Dados fictícios para teste").
/// </summary>
public sealed class SemeadorFicticio(IServiceProvider servicos, RelogioDoSemeador relogio, TextWriter log)
{
    public const string PalavraDeConfirmacao = "FICTICIO";
    public const string DominioDosEmails = "exemplo.invalid";
    public const int PacientesACriar = 50;

    private static readonly string[] Nomes =
    [
        "Ana", "Bruno", "Carla", "Diego", "Elisa", "Fábio", "Gabriela", "Heitor", "Isabela", "João", "Karina", "Lucas", "Marina", "Nicolas",
        "Olívia", "Paulo", "Quitéria", "Rafael", "Sabrina", "Tiago", "Úrsula", "Vinícius", "Wanda", "Yasmin", "Zeca", "Benedita", "Cícero",
        "Dalva", "Ernesto", "Filomena", "Gervásio", "Helena", "Irineu", "Jussara", "Leandro", "Mirela",
    ];

    private static readonly string[] Sobrenomes =
    [
        "Albuquerque Teste", "Barreto Fictício", "Campos Exemplo", "Dorneles Teste", "Esteves Fictício", "Fontoura Exemplo", "Guedes Teste",
        "Holanda Fictício", "Ilha Exemplo", "Jardim Teste", "Lacerda Fictício", "Moraes Exemplo", "Nogueira Teste", "Ourique Fictício",
        "Prates Exemplo", "Quintela Teste", "Rangel Fictício", "Sampaio Exemplo", "Tavares Teste", "Uchoa Fictício", "Vilela Exemplo",
    ];

    private static readonly (string Nome, string Especialidade, string Registro)[] ProfissionaisFicticios =
    [
        ("Dra. Alice Fictícia (Clínica geral)", "Clínica geral", "900001"),
        ("Dr. Bento Fictício (Pediatria)", "Pediatria", "900002"),
        ("Dra. Cora Fictícia (Dermatologia)", "Dermatologia", "900003"),
        ("Dra. Diana Fictícia (Ginecologia)", "Ginecologia", "900004"),
    ];

    /// <summary>A grade de todos os profissionais fictícios: segunda a sexta, 8h às 17h, almoço das 12h às 13h, consultas de 30 min.</summary>
    public static readonly IReadOnlyList<TurnoInformado> Turnos =
        Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0), new TimeOnly(12, 0), new TimeOnly(13, 0))).ToList();

    public const string ProcedimentoDaConsulta = "10101012";

    public static string NomeDoPrimeiroProfissional => ProfissionaisFicticios[0].Nome;

    private static readonly int[] Minutos = [0, 30];

    private readonly Random _sorte = new(20261119);
    private readonly ResumoDoSemeador _resumo = new();
    private readonly List<(Guid Id, string Nome, Guid? Convenio)> _pacientes = [];
    private readonly List<Guid> _profissionais = [];
    private readonly List<Guid> _convenios = [];
    private readonly List<Guid> _recebimentos = [];
    private Guid _gaveta;
    private Guid _banco;
    private Guid _receitaParticular;
    private List<Guid> _despesas = [];

    private T S<T>()
        where T : notnull => servicos.GetRequiredService<T>();

    /// <summary>Verdadeiro quando a base já recebeu o semeador (há paciente com e-mail do domínio reservado de teste).</summary>
    public static async Task<bool> JaSemeadoAsync(IDadosDoFinanceiro dados, CancellationToken ct = default) =>
        await dados.ExisteAsync(dados.Ler<Contraparte>().Where(c => c.Email != null && c.Email.EndsWith("@" + DominioDosEmails)), ct).ConfigureAwait(false);

    public static async Task<int> PacientesAtivosAsync(IDadosDoFinanceiro dados, CancellationToken ct = default) =>
        await dados.ContarAsync(dados.Ler<Contraparte>().Where(c => c.Tipo == TipoDeContraparte.Paciente && c.Ativa), ct).ConfigureAwait(false);

    public async Task<ResumoDoSemeador> SemearAsync(CancellationToken ct = default)
    {
        var agoraReal = relogio.Agora;
        var hoje = relogio.Hoje;
        var dados = S<IDadosDoFinanceiro>();
        dados.Adicionar(RegistroDeAuditoria.Novo("semeador.ficticio", "Semeador", null,
            "Início do semeador de dados fictícios para teste (o banco volta pelo backup depois)", null, new Autor(UsuarioDoSemeador.IdFixo, "Semeador fictício"), agoraReal));
        await dados.SalvarAsync(ct).ConfigureAwait(false);

        relogio.Em(hoje.AddDays(-45), 8);
        await CadastrosAsync(hoje, ct).ConfigureAwait(false);
        await PacientesAsync(hoje, ct).ConfigureAwait(false);

        for (var dia = hoje.AddDays(-30); dia < hoje; dia = dia.AddDays(1))
        {
            if (dia.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) continue;
            await DiaPassadoAsync(dia, ct).ConfigureAwait(false);
        }

        relogio.Voltar(agoraReal);
        await AgendaFuturaAsync(hoje, ct).ConfigureAwait(false);
        await EstornosAsync(ct).ConfigureAwait(false);
        await FinanceiroAsync(hoje, agoraReal, ct).ConfigureAwait(false);
        await RecadosAsync(hoje, ct).ConfigureAwait(false);
        await PacotesAsync(ct).ConfigureAwait(false);
        await NotasAsync(hoje, ct).ConfigureAwait(false);
        relogio.Voltar(agoraReal);

        dados.Adicionar(RegistroDeAuditoria.Novo("semeador.ficticio", "Semeador", null, "Fim do semeador: " + _resumo, null,
            new Autor(UsuarioDoSemeador.IdFixo, "Semeador fictício"), agoraReal));
        await dados.SalvarAsync(ct).ConfigureAwait(false);
        return _resumo;
    }

    /// <summary>O código da receita do particular no plano de contas inicial ("1.01 Consultas particulares").</summary>
    public const string CodigoDaReceitaDoParticular = "1.01";

    private bool Ok(Resultado r, string passo)
    {
        if (r.Sucesso) return true;
        var frase = $"{passo}: {r.Mensagem}";
        _resumo.Recusas.Add(frase);
        log.WriteLine("  recusado pela regra · " + frase);
        return false;
    }

    private async Task CadastrosAsync(DateOnly hoje, CancellationToken ct)
    {
        var cadastros = S<IServicoDeCadastrosFinanceiros>();
        if ((await cadastros.ListarPlanoDeContasAsync(false, ct).ConfigureAwait(false)).Count == 0)
        {
            Ok(await cadastros.CriarPlanoInicialAsync(ct).ConfigureAwait(false), "plano de contas inicial");
        }

        var plano = await cadastros.ListarPlanoDeContasAsync(false, ct).ConfigureAwait(false);
        // A receita do particular é a "1.01 Consultas particulares" do plano inicial; sem ela, a primeira receita que aceita lançamento.
        _receitaParticular = plano.Where(c => c.Natureza == NaturezaDaCategoria.Receita && c.AceitaLancamento && c.Ativa)
            .OrderBy(c => c.Codigo == CodigoDaReceitaDoParticular ? 0 : 1).ThenBy(c => c.Codigo, StringComparer.Ordinal).Select(c => c.Id).First();
        _despesas = plano.Where(c => c.Natureza == NaturezaDaCategoria.Despesa && c.AceitaLancamento).Select(c => c.Id).Take(6).ToList();

        var gaveta = await cadastros.CriarContaAsync(new DadosDaContaFinanceira("Gaveta fictícia da recepção", TipoDeContaFinanceira.CaixaFisico, null, null, null, 100m, hoje.AddDays(-60), null), ct).ConfigureAwait(false);
        var banco = await cadastros.CriarContaAsync(new DadosDaContaFinanceira("Banco fictício · conta movimento", TipoDeContaFinanceira.Banco, null, null, null, 15000m, hoje.AddDays(-60), null), ct).ConfigureAwait(false);
        Ok(gaveta, "gaveta fictícia");
        Ok(banco, "banco fictício");
        _gaveta = gaveta.Valor;
        _banco = banco.Valor;

        var especialidades = S<IServicoDeEspecialidades>();
        foreach (var e in CatalogoInicialDaClinica.Padrao.Especialidades)
        {
            await especialidades.CriarAsync(new DadosDaEspecialidade(e.Nome, e.Profissional, null), ct).ConfigureAwait(false); // já existente: recusa e segue
        }

        var faturamento = S<IServicoDeCadastrosDoFaturamento>();
        var agenda = S<IServicoDaAgenda>();
        foreach (var (nome, especialidade, registro) in ProfissionaisFicticios)
        {
            var p = await faturamento.CriarProfissionalAsync(new DadosDoProfissional(nome, "CRM", registro, "SP", "225125", especialidade), ct).ConfigureAwait(false);
            if (!Ok(p, $"profissional {nome}")) continue;
            _profissionais.Add(p.Valor);
            _resumo.Profissionais++;
            Ok(await agenda.DefinirGradeAsync(new DadosDaGrade(p.Valor, 30, Turnos, ProcedimentoDaConsulta, null), ct).ConfigureAwait(false), $"grade de {nome}");
        }

        var fila = S<IServicoDaFila>();
        var consultorios = new List<Guid>();
        foreach (var sala in new[] { "Consultório 1 (fictício)", "Consultório 2 (fictício)", "Sala de procedimentos (fictícia)" })
        {
            var criada = await fila.CriarSalaAsync(sala, ct).ConfigureAwait(false);
            if (Ok(criada, $"sala {sala}") && sala.StartsWith("Consultório", StringComparison.Ordinal)) consultorios.Add(criada.Valor);
        }

        // Cada profissional com a sala padrão (B53): sem ela o "Chamar" do consultório não sabe para onde chamar.
        for (var i = 0; i < _profissionais.Count && consultorios.Count > 0; i++)
        {
            Ok(await fila.DefinirAtendimentoAsync(_profissionais[i], false, consultorios[i % consultorios.Count], ct).ConfigureAwait(false), "sala padrão do profissional");
        }

        var tabela = S<IServicoDaTabelaDoParticular>();
        var vigente = hoje.AddDays(-90);
        var precos = new (TipoDeAgendamento Tipo, string? Codigo, string Descricao, decimal Valor)[]
        {
            (TipoDeAgendamento.Consulta, null, "Consulta em consultório (fictícia)", 250m),
            (TipoDeAgendamento.Retorno, null, "Retorno (fictício)", 120m),
            (TipoDeAgendamento.Exame, "40301630", "Eletrocardiograma (fictício)", 90m),
            (TipoDeAgendamento.Exame, "41501012", "Curativo simples (fictício)", 60m),
            (TipoDeAgendamento.Exame, "30101018", "Aplicação de injetável (fictício)", 40m),
            (TipoDeAgendamento.Exame, "31303013", "Retirada de pontos (fictício)", 70m),
            (TipoDeAgendamento.Exame, "30401011", "Cauterização (fictício)", 180m),
        };
        foreach (var (tipo, codigo, descricao, valor) in precos)
        {
            Ok(await tabela.IncluirPrecoAsync(new NovoPrecoDoParticular(tipo, codigo, null, descricao, valor, vigente), ct).ConfigureAwait(false), $"preço {descricao}");
        }

        // Preenche só o que a clínica ainda não escolheu, campo a campo (nunca troca o que já existe). Antes, bastava UM campo
        // preenchido (o PIX, por exemplo) para pular tudo: a categoria da receita ficava nula e o balcão não recebia (produção, 19/11).
        var contas = (await tabela.LerAsync(ct).ConfigureAwait(false)).Contas;
        if (contas.ContaDoPixId is null || contas.ContaDosCartoesId is null || contas.CategoriaDaReceitaId is null)
        {
            Ok(await tabela.DefinirContasAsync(contas.ContaDoPixId ?? _banco, contas.ContaDosCartoesId ?? _banco, contas.CategoriaDaReceitaId ?? _receitaParticular, ct)
                .ConfigureAwait(false), "contas do balcão");
        }

        var contrapartes = S<IServicoDeContrapartes>();
        var convenios = S<IServicoDeConvenios>();
        foreach (var (nome, ans) in new[] { ("Convênio Fictício Alfa", "990001"), ("Convênio Fictício Beta", "990002") })
        {
            var c = await contrapartes.CriarAsync(new DadosDaContraparte(TipoDeContraparte.Convenio, nome, null, null, null, null, null, "Dado fictício para teste", null), ct).ConfigureAwait(false);
            if (!Ok(c, $"contraparte {nome}")) continue;
            var cv = await convenios.CriarAsync(new DadosDoConvenioDeFaturamento(c.Valor, ans, _receitaParticular), ct).ConfigureAwait(false);
            if (!Ok(cv, $"convênio {nome}")) continue;
            _convenios.Add(cv.Valor);
            _resumo.Convenios++;
            // D009: a tabela de preços do convênio (fictícia). Sem ela, toda guia sai com R$ 0,00 ("Sem preço na tabela do convênio").
            foreach (var (codigoTuss, descricao, valor) in new[]
            {
                (ProcedimentoDaConsulta, "Consulta em consultório (fictícia)", 160m), ("40301630", "Eletrocardiograma (fictício)", 70m),
                ("41501012", "Curativo simples (fictício)", 45m), ("30101018", "Aplicação de injetável (fictício)", 30m),
                ("31303013", "Retirada de pontos (fictício)", 55m), ("30401011", "Cauterização (fictício)", 140m),
            })
            {
                Ok(await convenios.IncluirPrecoAsync(new NovoPreco(cv.Valor, codigoTuss, descricao, valor, vigente), ct).ConfigureAwait(false), $"preço do convênio {nome} {codigoTuss}");
            }
        }
    }

    public static string Cpf(Random sorte)
    {
        while (true)
        {
            var d = Enumerable.Range(0, 9).Select(_ => sorte.Next(10)).ToList();
            if (d.Distinct().Count() == 1) continue;
            for (var n = 9; n <= 10; n++)
            {
                var soma = Enumerable.Range(0, n).Sum(i => d[i] * (n + 1 - i));
                var resto = soma % 11;
                d.Add(resto < 2 ? 0 : 11 - resto);
            }

            return string.Concat(d);
        }
    }

    private string Telefone() => $"(11) 9{_sorte.Next(1000, 9999)}-{_sorte.Next(1000, 9999)}";

    private async Task PacientesAsync(DateOnly hoje, CancellationToken ct)
    {
        var pacientes = S<IServicoDePacientes>();
        var usados = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < PacientesACriar; i++)
        {
            string nome;
            do nome = $"{Nomes[_sorte.Next(Nomes.Length)]} {Sobrenomes[_sorte.Next(Sobrenomes.Length)]}";
            while (!usados.Add(nome));
            // Idades variadas: 1 em 6 é criança (com responsável), 1 em 5 tem 60 anos ou mais.
            var faixa = i % 6 == 0 ? _sorte.Next(1, 12) : i % 5 == 0 ? _sorte.Next(60, 88) : _sorte.Next(18, 60);
            var nascimento = hoje.AddYears(-faixa).AddDays(-_sorte.Next(0, 360));
            var crianca = faixa < 18;
            var email = i % 3 == 0 ? $"paciente{i + 1:00}@{DominioDosEmails}" : null;
            var dadosDoPaciente = new DadosDoPaciente(nome, null, nascimento, Cpf(_sorte), i % 2 == 0 ? SexoDoPaciente.Feminino : SexoDoPaciente.Masculino,
                Telefone(), null, email, $"Rua Fictícia, {_sorte.Next(1, 999)} · Bairro de Teste", false, false, email is not null, email is null ? null : "Cadastro fictício",
                crianca ? $"Responsável {Sobrenomes[_sorte.Next(Sobrenomes.Length)]}" : null, crianca ? "Mãe" : null, crianca ? Telefone() : null, null,
                "Paciente fictício para teste de uso", ConfirmarHomonimo: true);
            var r = await pacientes.CadastrarAsync(dadosDoPaciente, ct).ConfigureAwait(false);
            if (!Ok(r, $"paciente {nome}")) continue;
            Guid? convenio = null;
            if (_convenios.Count > 0 && i % 4 == 1)
            {
                convenio = _convenios[i % _convenios.Count];
                if (Ok(await pacientes.IncluirCarteirinhaAsync(r.Valor, convenio.Value, $"FIC-{_sorte.Next(100000, 999999)}", hoje.AddYears(1), ct).ConfigureAwait(false), $"carteirinha de {nome}"))
                {
                    _resumo.Carteirinhas++;
                }
                else
                {
                    convenio = null;
                }
            }

            _pacientes.Add((r.Valor, nome, convenio));
            _resumo.Pacientes++;
        }
    }

    private (Guid Paciente, Guid? Convenio) Sortear()
    {
        var p = _pacientes[_sorte.Next(_pacientes.Count)];
        return (p.Id, p.Convenio is not null && _sorte.Next(3) > 0 ? p.Convenio : null);
    }

    private List<(Guid Profissional, TimeOnly Hora)> Horarios(int quantos, int aPartirDaHora)
    {
        var livres = (from prof in _profissionais
                      from hora in Enumerable.Range(Math.Max(8, aPartirDaHora), 17 - Math.Max(8, aPartirDaHora))
                      where hora != 12
                      from minuto in Minutos
                      select (prof, new TimeOnly(hora, minuto))).ToList();
        return livres.OrderBy(_ => _sorte.Next()).Take(quantos).OrderBy(h => h.Item2).ToList();
    }

    private async Task<Guid?> MarcarAsync(DateOnly dia, Guid profissional, TimeOnly hora, Guid paciente, Guid? convenio, CancellationToken ct)
    {
        var tipo = _sorte.Next(6) == 0 ? TipoDeAgendamento.Retorno : TipoDeAgendamento.Consulta;
        var r = await S<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(paciente, profissional, dia, hora, tipo, convenio, Observacao: "Agendamento fictício"), ct).ConfigureAwait(false);
        if (!r.Sucesso && convenio is not null)
        {
            // O convênio recusou (intervalo entre consultas): a recepção marca como particular, como faria no balcão.
            r = await S<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(paciente, profissional, dia, hora, tipo, null, Observacao: "Agendamento fictício (particular)"), ct).ConfigureAwait(false);
        }

        if (!Ok(r, $"marcar {dia:dd/MM} {hora:HH\\:mm}")) return null;
        _resumo.Agendamentos++;
        return r.Valor!.AgendamentoId;
    }

    private async Task<(decimal Dinheiro, decimal Pix, decimal Debito, decimal Credito)> ReceberAsync(Guid agendamento, CancellationToken ct)
    {
        var balcao = S<IServicoDoBalcao>();
        var cobranca = await balcao.CobrancaAsync(agendamento, ct).ConfigureAwait(false);
        var valor = cobranca?.ValorDaTabela ?? 0m;
        if (valor <= 0) return default;
        var forma = (FormaNoBalcao)(_sorte.Next(4) + 1);
        var parte = forma == FormaNoBalcao.CartaoDeCredito ? new ParteInformada(forma, valor, Parcelas: 1) : new ParteInformada(forma, valor);
        var r = await balcao.ReceberAsync(new PagamentoNoBalcao(agendamento, null, 0m, null, [parte], PixConferido: true, Guid.NewGuid()), ct).ConfigureAwait(false);
        if (!Ok(r, "receber no balcão")) return default;
        _resumo.Recebimentos++;
        _recebimentos.Add(r.Valor!.RecebimentoId);
        return forma switch
        {
            FormaNoBalcao.Dinheiro => (valor, 0, 0, 0),
            FormaNoBalcao.Pix => (0, valor, 0, 0),
            FormaNoBalcao.CartaoDeDebito => (0, 0, valor, 0),
            _ => (0, 0, 0, valor),
        };
    }

    private async Task DiaPassadoAsync(DateOnly dia, CancellationToken ct)
    {
        var balcao = S<IServicoDoBalcao>();
        var atendimento = S<IServicoDoAtendimento>();
        relogio.Em(dia, 7, 30);
        var abriu = Ok(await balcao.AbrirCaixaAsync(_gaveta, 100m, ct).ConfigureAwait(false), $"abrir o caixa de {dia:dd/MM}");
        decimal dinheiro = 0, pix = 0, debito = 0, credito = 0;
        void Somar((decimal D, decimal P, decimal Db, decimal C) v) { dinheiro += v.D; pix += v.P; debito += v.Db; credito += v.C; }

        var marcados = new List<(Guid Id, TimeOnly Hora, Guid? Convenio, bool Pago)>();
        foreach (var (prof, hora) in Horarios(_sorte.Next(5, 9), 8))
        {
            var (paciente, convenio) = Sortear();
            if (await MarcarAsync(dia, prof, hora, paciente, convenio, ct).ConfigureAwait(false) is not { } id) continue;
            var pago = false;
            if (abriu && convenio is null && _sorte.Next(2) == 0)
            {
                var v = await ReceberAsync(id, ct).ConfigureAwait(false); // o particular paga ao marcar
                Somar(v);
                pago = v != default;
            }

            marcados.Add((id, hora, convenio, pago));
        }

        foreach (var (id, hora, convenio, pago) in marcados)
        {
            var sorteio = _sorte.Next(10);
            if (sorteio == 0)
            {
                relogio.Em(dia, Math.Max(7, hora.Hour - 1));
                if (Ok(await S<IServicoDaAgenda>().CancelarAsync(id, "Paciente avisou que não vem (fictício)", ct).ConfigureAwait(false), "cancelar")) _resumo.Cancelados++;
                continue;
            }

            if (sorteio == 1 && !pago)
            {
                relogio.Em(dia, hora.Hour, hora.Minute);
                relogio.Voltar(relogio.Agora.AddMinutes(40));
                if (Ok(await atendimento.RegistrarFaltaAsync(id, ct).ConfigureAwait(false), "registrar falta")) _resumo.Faltas++;
                continue;
            }

            relogio.Em(dia, hora.Hour, hora.Minute);
            relogio.Voltar(relogio.Agora.AddMinutes(-10));
            if (!Ok(await atendimento.RegistrarChegadaAsync(id, new ConferenciaDaChegada(null, null, null), ct).ConfigureAwait(false), "chegada")) continue;
            if (abriu && convenio is null && !pago) Somar(await ReceberAsync(id, ct).ConfigureAwait(false)); // ou paga na chegada
            relogio.Voltar(relogio.Agora.AddMinutes(10));
            if (!Ok(await atendimento.IniciarAtendimentoAsync(id, ct).ConfigureAwait(false), "iniciar o atendimento")) continue;
            relogio.Voltar(relogio.Agora.AddMinutes(25));
            if (Ok(await atendimento.MarcarAtendidoAsync(id, ct).ConfigureAwait(false), "marcar atendido")) _resumo.Atendidos++;
        }

        if (abriu)
        {
            relogio.Em(dia, 18);
            if (Ok(await balcao.FecharCaixaAsync(new ContagemDoCaixa(100m + dinheiro, pix, debito, credito), ct).ConfigureAwait(false), $"fechar o caixa de {dia:dd/MM}"))
            {
                _resumo.CaixasFechados++;
            }
        }
    }

    private async Task AgendaFuturaAsync(DateOnly hoje, CancellationToken ct)
    {
        var agora = relogio.Agora.ToOffset(RelogioDoSemeador.Brasilia);
        for (var dia = hoje; dia <= hoje.AddDays(14); dia = dia.AddDays(1))
        {
            if (dia.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) continue;
            var aPartir = dia == hoje ? agora.Hour + 1 : 8;
            if (aPartir >= 17) continue;
            foreach (var (prof, hora) in Horarios(_sorte.Next(4, 8), aPartir))
            {
                var (paciente, convenio) = Sortear();
                await MarcarAsync(dia, prof, hora, paciente, convenio, ct).ConfigureAwait(false);
            }
        }
    }

    private async Task EstornosAsync(CancellationToken ct)
    {
        var balcao = S<IServicoDoBalcao>();
        foreach (var recebimento in _recebimentos.Take(2))
        {
            if (Ok(await balcao.EstornarAsync(recebimento, "Cobrado em duplicidade (fictício)", ct).ConfigureAwait(false), "estorno no balcão")) _resumo.Estornos++;
        }
    }

    private async Task FinanceiroAsync(DateOnly hoje, DateTimeOffset agoraReal, CancellationToken ct)
    {
        var contrapartes = S<IServicoDeContrapartes>();
        var titulos = S<IServicoDeTitulos>();
        var consultas = S<IConsultasDoFinanceiro>();
        var movimentos = S<IServicoDeMovimentos>();
        var aprovacoes = S<IServicoDeAprovacoes>();
        var fornecedores = new List<Guid>();
        foreach (var nome in new[] { "Energia Fictícia S.A.", "Água e Esgoto Fictício", "Limpeza Exemplo Ltda.", "Material Médico Teste", "Aluguel Fictício Imóveis",
                     "Contabilidade Exemplo", "Internet Fictícia", "Laboratório Parceiro Teste" })
        {
            var c = await contrapartes.CriarAsync(new DadosDaContraparte(TipoDeContraparte.Fornecedor, nome, null, null, null, Telefone(), null, "Fornecedor fictício para teste", null), ct).ConfigureAwait(false);
            if (Ok(c, $"fornecedor {nome}")) fornecedores.Add(c.Valor);
        }

        if (fornecedores.Count == 0 || _despesas.Count == 0) return;
        for (var i = 0; i < 30; i++)
        {
            var fornecedor = fornecedores[i % fornecedores.Count];
            var vencimento = hoje.AddDays(_sorte.Next(-25, 40));
            var valor = Math.Round((decimal)(_sorte.Next(8000, 180000) / 100.0), 2);
            relogio.Em(hoje.AddDays(-30), 9);
            var r = await titulos.LancarAsync(new NovoTitulo(NaturezaDoTitulo.Pagar, fornecedor, $"Despesa fictícia {i + 1:00}", $"NF-FIC-{i + 1:000}",
                _despesas[i % _despesas.Count], new DateOnly(vencimento.Year, vencimento.Month, 1), [new ParcelaInformada(valor, vencimento)],
                Observacao: "Conta fictícia para teste", ChaveDeIdempotencia: Guid.NewGuid()), ct).ConfigureAwait(false);
            if (!Ok(r, $"conta a pagar {i + 1}")) continue;
            _resumo.ContasAPagar++;
            // Uma parte já foi paga (no vencimento, sem passar de hoje); o resto fica a vencer ou vencido.
            if (vencimento <= hoje && _sorte.Next(3) > 0)
            {
                var parcela = (await consultas.ObterTituloAsync(r.Valor, ct).ConfigureAwait(false))!.Parcelas[0].ParcelaId;
                relogio.Em(vencimento, 10);
                await aprovacoes.AprovarAsync(parcela, ct).ConfigureAwait(false); // a conta que pede aprovação: a gestão aprova
                if (Ok(await movimentos.RegistrarBaixaAsync(new BaixaInformada(parcela, _banco, vencimento, valor), ct).ConfigureAwait(false), $"pagar a conta {i + 1}"))
                {
                    _resumo.ContasPagas++;
                }
            }
        }

        relogio.Voltar(agoraReal);
        foreach (var (convenio, i) in _convenios.Select((c, i) => (c, i)))
        {
            for (var k = 0; k < 5; k++)
            {
                var vencimento = hoje.AddDays(_sorte.Next(-10, 45));
                var contraparteDoConvenio = (await S<IDadosDoFinanceiro>().ListarAsync(S<IDadosDoFinanceiro>().Ler<CDML.Dominio.Faturamento.ConvenioDeFaturamento>()
                    .Where(c => c.Id == convenio).Select(c => c.ContraparteId), ct).ConfigureAwait(false)).First();
                var r = await titulos.LancarAsync(new NovoTitulo(NaturezaDoTitulo.Receber, contraparteDoConvenio, $"Repasse fictício do convênio {k + 1}", $"LOTE-FIC-{i}{k}",
                    _receitaParticular, new DateOnly(hoje.Year, hoje.Month, 1), [new ParcelaInformada(Math.Round((decimal)(_sorte.Next(50000, 400000) / 100.0), 2), vencimento)],
                    Observacao: "Conta fictícia para teste", ChaveDeIdempotencia: Guid.NewGuid()), ct).ConfigureAwait(false);
                if (Ok(r, $"conta a receber do convênio {k + 1}")) _resumo.ContasAReceber++;
            }
        }
    }

    private async Task RecadosAsync(DateOnly hoje, CancellationToken ct)
    {
        var pendencias = S<IServicoDasPendencias>();
        var assuntos = new[] { "Quer remarcar a consulta", "Pede o resultado do exame", "Dúvida sobre o pagamento", "Pede atestado de comparecimento", "Quer falar com o médico" };
        for (var i = 0; i < 10 && _pacientes.Count > 0; i++)
        {
            var p = _pacientes[_sorte.Next(_pacientes.Count)];
            var paraProfissional = i % 2 == 0 && _profissionais.Count > 0;
            var r = await pendencias.AnotarRecadoAsync(new DadosDoRecado(p.Id, null, null, assuntos[i % assuntos.Length], "Recado fictício para teste.", false,
                paraProfissional ? DestinoDoRecado.Profissional : DestinoDoRecado.Recepcao, paraProfissional ? _profissionais[i % _profissionais.Count] : null,
                i % 4 == 0 ? UrgenciaDoRecado.Urgente : UrgenciaDoRecado.Normal, relogio.Agora.AddHours(_sorte.Next(2, 48))), ct).ConfigureAwait(false);
            if (Ok(r, "recado")) _resumo.Recados++;
        }

        var internos = S<IServicoDosRecadosInternos>();
        foreach (var (assunto, urgente) in new[] { ("Reunião de equipe na sexta às 18h (fictício)", false), ("Teste de uso do sistema: use à vontade (fictício)", true), ("Novo horário da limpeza (fictício)", false) })
        {
            var r = await internos.EnviarAsync(new DadosDoRecadoInterno(true, null, assunto, "Recado interno fictício para teste.", urgente), ct).ConfigureAwait(false);
            if (Ok(r, "recado interno")) _resumo.RecadosInternos++;
        }
    }

    private async Task PacotesAsync(CancellationToken ct)
    {
        var pacotes = S<IServicoDePacotes>();
        var catalogo = await pacotes.IncluirNoCatalogoAsync(new NovoPacoteDoCatalogo("Pacote fictício de 5 retornos", TipoDeAgendamento.Retorno, null, 5, 480m, 180), ct).ConfigureAwait(false);
        if (!Ok(catalogo, "pacote no catálogo")) return;
        foreach (var p in _pacientes.Where(p => p.Convenio is null).Take(5))
        {
            if (Ok(await pacotes.VenderAsync(new VendaDePacote(p.Id, catalogo.Valor, 2, ChaveDeIdempotencia: Guid.NewGuid()), ct).ConfigureAwait(false), $"vender pacote a {p.Nome}"))
            {
                _resumo.PacotesVendidos++;
            }
        }
    }

    private async Task NotasAsync(DateOnly hoje, CancellationToken ct)
    {
        // Só prepara (situação "a emitir"); nunca transmite. Sem a NFS-e configurada na clínica, a regra recusa e o passo fica no resumo.
        var nfse = S<CDML.Aplicacao.Financeiro.Nfse.IServicoDaNfse>();
        var r = await nfse.PrepararAsync(hoje.AddDays(-30), hoje, ct).ConfigureAwait(false);
        if (Ok(r, "preparar as notas fiscais")) _resumo.NotasPreparadas = r.Valor;
    }
}
