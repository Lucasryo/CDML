using CDML.Aplicacao.Acesso;
using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Acesso;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Recepcao;

/// <summary>
/// v109 (dono, 03/12/2026: "precisa acrescentar procedimento"), num PostgreSQL de verdade com dados fictícios: o paciente pagou a
/// consulta e, no dia, quer um procedimento a mais. A recepção acrescenta na linha de hoje; vira a conta do extra NA HORA (soma na
/// que ainda não foi paga), recebida à parte. O médico que marca o mesmo depois não cobra de novo; o convênio leva o extra como
/// particular; tirar antes de receber acerta o extra, com motivo. Prova negativa: na main 0dfaf0b3 não havia caminho nenhum (o serviço
/// não existe) e, sem a regra do médico, a finalização lançava o curativo de novo (ver o mutante no prontos.md).
/// </summary>
public class AcrescentarProcedimentoNoBancoTests
{
    internal const string Curativo = "20104219";       // códigos fictícios
    private const string Infiltracao = "20103344";
    internal static readonly DateOnly Hoje = new(2026, 11, 12);

    private static readonly string[] DaRecepcao =
    [
        PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.RegistrarChegada,
        PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDaRecepcao.Chamar, PermissoesDaRecepcao.ReceberNoBalcao, PermissoesDaRecepcao.AbrirFecharCaixaDoBalcao,
    ];

    internal static readonly string[] DoProfissional =
    [
        PermissoesDaRecepcao.VerPropriaAgenda, PermissoesDaRecepcao.Chamar, PermissoesDoConsultorio.Atender, PermissoesDoConsultorio.VerProntuario,
    ];

    internal sealed record Cenario(AmbienteComBanco A, Guid Profissional, Guid Medico, Guid Paciente, Guid Convenio, Guid ReceitaDoParticular);

    internal static void Recepcao(AmbienteComBanco a, params string[] mais) => a.Usuario.Entrar("Joana Recepção", [.. DaRecepcao, .. mais], Guid.NewGuid());

    internal static async Task<Cenario> CenarioAsync()
    {
        var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        await a.ContaAsync("Gaveta da recepção", TipoDeContaFinanceira.CaixaFisico, 100m);
        var banco = await a.ContaAsync("Banco · conta movimento");
        await a.EspecialidadesDoCatalogoAsync();
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular]);
        var prof = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(new DadosDoProfissional("Dra. Exemplo Fisio", "CRM", "654399", "SP", "225125", "Clínica geral"))).Valor;
        var contraparte = await a.ContraparteAsync("Operadora Exemplo Saúde", TipoDeContraparte.Convenio);
        var convenio = (await a.Servico<IServicoDeConvenios>().CriarAsync(new DadosDoConvenioDeFaturamento(contraparte, "765432", await a.CategoriaAsync("1.03")))).Valor;
        var tabela = a.Servico<IServicoDaTabelaDoParticular>();
        foreach (var (codigo, nome, valor) in new[] { ((string?)null, "Consulta em consultório", 300m), (Curativo, "Curativo simples", 60m), (Infiltracao, "Infiltração articular", 120m) })
        {
            (await tabela.IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, codigo, null, nome, valor, new DateOnly(2026, 1, 1)))).Sucesso.Should().BeTrue();
        }

        var receita = await a.CategoriaAsync("1.01");
        (await tabela.DefinirContasAsync(banco, banco, receita)).Sucesso.Should().BeTrue();
        var perfil = new Perfil("Profissional Fisio", false, PerfilDePartida.Profissional, DoProfissional);
        var medico = new Usuario("Dra. Exemplo Fisio", "fisio@clinica.exemplo", perfil.Id, "hash", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(1));
        var b = a.Banco();
        b.AddRange(perfil, medico);
        await b.SaveChangesAsync();
        Recepcao(a);
        var turnos = Enumerable.Range(1, 5).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0))).ToList();
        await a.Usuario.ComAsync(PermissoesDoAcesso.Gerenciar, async () =>
            (await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof, 30, turnos, "10101012", medico.Id))).Sucesso.Should().BeTrue());
        var paciente = (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Exemplo Acréscimo", null, new DateOnly(1979, 6, 21), null,
            SexoDoPaciente.Feminino, "(11) 90000-0109", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;
        (await a.Servico<IServicoDePacientes>().IncluirCarteirinhaAsync(paciente, convenio, "OPER-0109", new DateOnly(2027, 12, 31))).Sucesso.Should().BeTrue();
        return new Cenario(a, prof, medico.Id, paciente, convenio, receita);
    }

    /// <summary>Marca hoje, registra a chegada (no convênio, com a carteirinha) e devolve o agendamento.</summary>
    private static async Task<Guid> ChegouAsync(Cenario c, int hora, bool convenio = false)
    {
        Recepcao(c.A);
        var m = await c.A.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Hoje, new TimeOnly(hora, 0), TipoDeAgendamento.Consulta,
            convenio ? c.Convenio : null));
        m.Sucesso.Should().BeTrue(m.Mensagem);
        (await c.A.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(m.Valor!.AgendamentoId, new ConferenciaDaChegada("(11) 90000-0109", convenio ? "OPER-0109" : null, null)))
            .Sucesso.Should().BeTrue();
        return m.Valor.AgendamentoId;
    }

    private static async Task ReceberAsync(AmbienteComBanco a, Guid ag, decimal valor)
    {
        var r = await a.Servico<IServicoDoBalcao>().ReceberAsync(BalcaoNoBancoTests.Pagamento(ag, new ParteInformada(FormaNoBalcao.Dinheiro, valor)));
        r.Sucesso.Should().BeTrue(r.Mensagem);
    }

    private static IServicoDosProcedimentosNoBalcao Acrescimos(AmbienteComBanco a) => a.Servico<IServicoDosProcedimentosNoBalcao>();

    private static async Task<decimal> AcrescentarAsync(AmbienteComBanco a, Guid ag, string codigo, int quantidade = 1)
    {
        var preco = (await Acrescimos(a).PrepararAsync(ag))!.Opcoes.Single(o => o.Codigo == codigo).Id;
        var r = await Acrescimos(a).AcrescentarAsync(new AcrescimoInformado(ag, preco, quantidade));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        return r.Valor;
    }

    private static Task<List<Titulo>> ExtrasAsync(AmbienteComBanco a, Guid ag) =>
        a.Banco().Set<Titulo>().Where(t => t.ChaveDeOrigem == ServicoDoBalcao.ChaveDoExtra(ag) && t.CanceladoEm == null).ToListAsync();

    private static async Task<AgendamentoNaTela> LinhaAsync(AmbienteComBanco a, Guid ag) =>
        (await a.Servico<IConsultasDaRecepcao>().FilaAsync(Hoje)).Itens.Single(l => l.AgendamentoId == ag);

    [FatoComBanco]
    public async Task Pago_acrescentar_lanca_o_extra_na_hora_o_segundo_soma_e_o_recibo_sai_separado_da_consulta()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await ChegouAsync(c, 11);
        await ReceberAsync(a, ag, 300m);
        var tela = (await Acrescimos(a).PrepararAsync(ag))!;
        (tela.Bloqueio, tela.Convenio, tela.Tabela, tela.PodeMudarValor).Should().Be(((string?)null, false, "Particular", false));
        tela.Opcoes.Where(o => o.Codigo is not null).Select(o => (o.Codigo, o.Valor)).Should()
            .BeEquivalentTo([((string?)Curativo, 60m), (Infiltracao, 120m)], "os procedimentos com código da tabela do particular");
        tela.Opcoes.Select(o => o.Descricao).Should().BeInAscendingOrder(StringComparer.Create(new System.Globalization.CultureInfo("pt-BR"), true),
            "lista única em ordem alfabética: a recepção procura pelo nome");
        (await LinhaAsync(a, ag)).ExtraAReceber.Should().BeFalse("antes, nada a mais");

        (await AcrescentarAsync(a, ag, Curativo)).Should().Be(60m);
        var extra = (await ExtrasAsync(a, ag)).Should().ContainSingle().Subject;
        (extra.ValorTotal, extra.Descricao, extra.ContraparteId).Should().Be((60m, "Extra do atendimento de 12/11/2026: Curativo simples", c.Paciente));
        (await LinhaAsync(a, ag)).ExtraAReceber.Should().BeTrue("a linha mostra \"Receber extra\"");

        (await AcrescentarAsync(a, ag, Infiltracao, 2)).Should().Be(300m, "o segundo soma no extra ainda sem pagamento: 60 + 2 × 120");
        (await ExtrasAsync(a, ag)).Should().ContainSingle().Which.ValorTotal.Should().Be(300m);
        (await a.Banco().Set<Titulo>().SingleAsync(t => t.ChaveDeOrigem == ServicoDoBalcao.ChaveDoAtendimento(ag))).ValorTotal.Should().Be(300m, "a conta da consulta não muda");
        var trilha = await a.Banco().Set<RegistroDeAuditoria>().Where(r => r.Acao == "recepcao.procedimento" && r.EntidadeId == ag).Select(r => r.Resumo).ToListAsync();
        trilha.Should().BeEquivalentTo(["Procedimento acrescentado na recepção: Curativo simples, R$ 60,00", "Procedimento acrescentado na recepção: Infiltração articular × 2, R$ 240,00"]);

        var cobranca = (await a.Servico<IServicoDoBalcao>().CobrancaAsync(ag))!;
        (cobranca.Impedimento, cobranca.EmAberto).Should().Be(((string?)null, 300m));
        cobranca.Itens.Select(i => (i.Descricao, i.Valor)).Should().Equal(("Curativo simples", 60m), ("Infiltração articular", 240m));
        await ReceberAsync(a, ag, 300m);
        (await a.Banco().Set<RecebimentoNoBalcao>().CountAsync(r => r.AgendamentoId == ag)).Should().Be(2, "o recibo da consulta e o do extra, separados");
        (await LinhaAsync(a, ag)).ExtraAReceber.Should().BeFalse();

        // v114: recebido, ainda se acrescenta (a diferença fica a receber); tirar o já pago segue pelo estorno.
        (await Acrescimos(a).PrepararAsync(ag))!.Bloqueio.Should().BeNull();
        var feito = (await Acrescimos(a).PrepararAsync(ag))!.Feitos[0];
        feito.PodeTirar.Should().BeFalse();
        var tirar = await Acrescimos(a).TirarAsync(ag, feito.Id, "O paciente desistiu");
        (tirar.Sucesso, tirar.Campo).Should().Be((false, "procedimento"));
        tirar.Mensagem.Should().StartWith("O extra já foi recebido: para desfazer, devolva o pagamento pelo recibo");

        (await AcrescentarAsync(a, ag, Curativo)).Should().Be(60m, "o extra pago ganha o procedimento novo e fica só a diferença a receber");
        (await ExtrasAsync(a, ag)).Should().ContainSingle().Which.ValorTotal.Should().Be(360m);
    }

    /// <summary>v114: depois da saída e noutro dia ainda se acrescenta.</summary>
    [FatoComBanco]
    public async Task Noutro_dia_ainda_se_acrescenta_procedimento()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await ChegouAsync(c, 11);
        a.Relogio.Hoje = Hoje.AddDays(2);
        (await Acrescimos(a).PrepararAsync(ag))!.Bloqueio.Should().BeNull();
        (await AcrescentarAsync(a, ag, Curativo)).Should().Be(60m);
    }

    [FatoComBanco]
    public async Task O_medico_que_marca_o_mesmo_depois_nao_cobra_de_novo_e_o_outro_procedimento_dele_soma_no_extra()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await ChegouAsync(c, 11);
        await ReceberAsync(a, ag, 300m);
        await AcrescentarAsync(a, ag, Curativo);

        a.Usuario.Entrar("Dra. Exemplo Fisio", DoProfissional, c.Medico);
        var consultorio = a.Servico<IServicoDoConsultorio>();
        var at = (await consultorio.IniciarAsync(ag)).Valor;
        var v8 = new ServicoDoAtendimentoV8(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio);
        var opcoes = await v8.ProcedimentosDaTabelaAsync();
        var daRecepcao = await a.Banco().Set<ProcedimentoNoAtendimento>().SingleAsync(p => p.AgendamentoId == ag);
        (daRecepcao.AtendimentoId, daRecepcao.AcrescentadoNaRecepcao).Should().Be(((Guid?)null, true), "a recepção não escreve no atendimento do médico");
        (await v8.ContaAsync(at))!.Procedimentos.Should().ContainSingle(p => p.Codigo == Curativo, "o médico vê o que a recepção acrescentou");
        (await v8.MarcarProcedimentoAsync(at, opcoes.Single(o => o.Codigo == Curativo).PrecoId, 1)).Valor.Should().Be(daRecepcao.Id, "o mesmo: não cria outro");
        var tirar = await v8.RemoverProcedimentoAsync(at, daRecepcao.Id);
        (tirar.Sucesso, tirar.Mensagem).Should().Be((false, "Este procedimento foi acrescentado pela recepção (já está na conta do paciente): peça à recepção para tirar."));
        (await v8.MarcarProcedimentoAsync(at, opcoes.Single(o => o.Codigo == Infiltracao).PrecoId, 1)).Sucesso.Should().BeTrue();
        (await consultorio.FinalizarAsync(at, new EvolucaoInformada(null, null, null, "Atendimento realizado (texto fictício).", null))).Sucesso.Should().BeTrue();

        (await a.Banco().Set<ProcedimentoNoAtendimento>().CountAsync(p => p.AgendamentoId == ag && p.Ativo)).Should().Be(2);
        (await ExtrasAsync(a, ag)).Should().ContainSingle().Which.ValorTotal.Should().Be(180m, "o curativo uma vez (60) e a infiltração do médico (120), nunca 240");
    }

    [FatoComBanco]
    public async Task No_convenio_o_procedimento_a_mais_e_particular_e_se_recebe_no_balcao()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await ChegouAsync(c, 14, convenio: true);
        (await a.Servico<IServicoDoBalcao>().CobrancaAsync(ag))!.Impedimento.Should().StartWith("Atendimento de convênio", "a consulta vai para o faturamento");
        (await Acrescimos(a).PrepararAsync(ag))!.Convenio.Should().BeTrue();

        (await AcrescentarAsync(a, ag, Curativo)).Should().Be(60m);
        var extra = (await ExtrasAsync(a, ag)).Should().ContainSingle().Subject;
        (extra.ContraparteId, extra.CategoriaId).Should().Be((c.Paciente, c.ReceitaDoParticular), "do paciente, na receita do particular (não do convênio)");
        (await LinhaAsync(a, ag)).ExtraAReceber.Should().BeTrue();
        var cobranca = (await a.Servico<IServicoDoBalcao>().CobrancaAsync(ag))!;
        (cobranca.Impedimento, cobranca.EmAberto).Should().Be(((string?)null, 60m));
        await ReceberAsync(a, ag, 60m);
        (await a.Servico<IServicoDoBalcao>().CobrancaAsync(ag))!.Impedimento.Should().StartWith("Atendimento de convênio", "pago o extra, volta a regra do convênio");
        (await a.Banco().Set<Agendamento>().SingleAsync(x => x.Id == ag)).ConvenioId.Should().Be(c.Convenio, "o atendimento continua de convênio (a guia segue o caminho dela)");
    }

    [FatoComBanco]
    public async Task Tirar_antes_de_receber_pede_motivo_e_acerta_o_extra_ate_cancelar()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await ChegouAsync(c, 11);
        await ReceberAsync(a, ag, 300m);
        await AcrescentarAsync(a, ag, Curativo);
        await AcrescentarAsync(a, ag, Infiltracao);
        var feitos = (await Acrescimos(a).PrepararAsync(ag))!.Feitos;
        feitos.Should().OnlyContain(f => f.DaRecepcao && f.PodeTirar);

        var semMotivo = await Acrescimos(a).TirarAsync(ag, feitos[0].Id, "  ");
        (semMotivo.Sucesso, semMotivo.Campo).Should().Be((false, "motivo"));
        (await ExtrasAsync(a, ag)).Single().ValorTotal.Should().Be(180m, "nada foi gravado");

        (await Acrescimos(a).TirarAsync(ag, feitos[0].Id, "Acrescentado por engano")).Sucesso.Should().BeTrue();
        (await ExtrasAsync(a, ag)).Single().ValorTotal.Should().Be(120m);
        (await Acrescimos(a).TirarAsync(ag, feitos[1].Id, "O paciente desistiu")).Sucesso.Should().BeTrue();
        (await ExtrasAsync(a, ag)).Should().BeEmpty("sem procedimento, o extra é cancelado");
        (await LinhaAsync(a, ag)).ExtraAReceber.Should().BeFalse();
        var tirado = await a.Banco().Set<ProcedimentoNoAtendimento>().SingleAsync(p => p.Id == feitos[1].Id);
        (tirado.Ativo, tirado.MotivoDaRemocao, tirado.RemovidoPorNome).Should().Be((false, "O paciente desistiu", "Joana Recepção"));

        // Depois de tirar tudo, acrescentar de novo cria um extra novo (a chave do cancelado foi liberada).
        (await AcrescentarAsync(a, ag, Curativo)).Should().Be(60m);
    }

    [FatoComBanco]
    public async Task Valor_fora_da_tabela_so_com_permissao_e_motivo_e_so_para_quem_chegou_hoje()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await ChegouAsync(c, 11);
        var preco = (await Acrescimos(a).PrepararAsync(ag))!.Opcoes.Single(o => o.Codigo == Curativo).Id;

        var semPermissao = await Acrescimos(a).AcrescentarAsync(new AcrescimoInformado(ag, preco, 1, 45m, "Cortesia parcial"));
        semPermissao.Sucesso.Should().BeFalse("mudar o valor da tabela pede a permissão de cobrar fora da tabela");
        Recepcao(a, PermissoesDaRecepcao.CobrarForaDaTabela);
        (await Acrescimos(a).AcrescentarAsync(new AcrescimoInformado(ag, preco, 1, 45m))).Campo.Should().Be("motivo");
        (await Acrescimos(a).AcrescentarAsync(new AcrescimoInformado(ag, preco, 0))).Campo.Should().Be("quantidade");
        (await Acrescimos(a).AcrescentarAsync(new AcrescimoInformado(ag, Guid.NewGuid(), 1))).Campo.Should().Be("procedimento");
        (await ExtrasAsync(a, ag)).Should().BeEmpty("nada foi gravado");
        (await Acrescimos(a).AcrescentarAsync(new AcrescimoInformado(ag, preco, 1, 45m, "Cortesia parcial"))).Valor.Should().Be(45m);
        (await a.Banco().Set<ProcedimentoNoAtendimento>().SingleAsync(p => p.AgendamentoId == ag)).MotivoDoValor.Should().Be("Cortesia parcial");

        // A consulta ainda sem pagamento: o balcão cobra primeiro a consulta, SEM o procedimento (ele está no extra), e depois o extra.
        var consulta = (await a.Servico<IServicoDoBalcao>().CobrancaAsync(ag))!;
        (consulta.ValorDaTabela, consulta.EmAberto).Should().Be(((decimal?)300m, (decimal?)300m), "o procedimento acrescentado não soma na conta da consulta");
        consulta.Itens.Select(i => i.Descricao).Should().Equal("Consulta em consultório");
        await ReceberAsync(a, ag, 300m);
        (await a.Servico<IServicoDoBalcao>().CobrancaAsync(ag))!.EmAberto.Should().Be(45m, "depois, o extra");

        // v114: marcado e ainda não chegou também acrescenta.
        var m = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Hoje, new TimeOnly(15, 0), TipoDeAgendamento.Consulta, null));
        (await Acrescimos(a).PrepararAsync(m.Valor!.AgendamentoId))!.Bloqueio.Should().BeNull();
        var marcado = await Acrescimos(a).AcrescentarAsync(new AcrescimoInformado(m.Valor.AgendamentoId, preco, 1));
        marcado.Sucesso.Should().BeTrue(marcado.Mensagem);
    }
}
