using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recepcao.RiscoDeFalta;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Dominio.Recursos;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Recepcao;

/// <summary>
/// v111, "Confirmar primeiro" sobre o motor e um PostgreSQL de verdade. Hoje é quinta, 12/11/2026; a lista é a de sexta, 13/11.
/// A Faltosa faltou em 03 e 04/11 e veio em 05/11; a Fiel veio nos três dias; a Nova nunca esteve na clínica. Dados fictícios.
/// </summary>
public class RiscoDeFaltaNoBancoTests
{
    private static readonly DateOnly Quinta = new(2026, 11, 12);
    private static readonly DateOnly Sexta = new(2026, 11, 13);

    private static readonly string[] DaRecepcao =
    [
        PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.RegistrarChegada,
        PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDaRecepcao.ListaDeEspera,
    ];

    private sealed record Cenario(AmbienteComBanco A, Guid Profissional, Guid Faltosa, Guid Fiel, Guid Nova, Guid DaFaltosa, Guid DaFiel, Guid DaNova);

    private static DadosDoPaciente Paciente(string nome, string cpf, string telefone) =>
        new(nome, null, new DateOnly(1980, 3, 14), cpf, SexoDoPaciente.Feminino, telefone, null, null, null, false, false, false, null, null, null, null, null, null);

    private static async Task<Guid> MarcarAsync(AmbienteComBanco a, Guid profissional, Guid paciente, DateOnly dia, int hora)
    {
        var r = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(paciente, profissional, dia, new TimeOnly(hora, 0), TipoDeAgendamento.Consulta, null));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        return r.Valor!.AgendamentoId;
    }

    /// <summary>Um dia do passado: marca às 8h, e ao meio-dia a Faltosa faltou (ou veio) e a Fiel veio.</summary>
    private static async Task DiaPassadoAsync(AmbienteComBanco a, Guid profissional, Guid faltosa, Guid fiel, DateOnly dia, bool aFaltosaFaltou)
    {
        a.Relogio.Hoje = dia;
        a.Relogio.Hora = new TimeOnly(8, 0);
        var daFaltosa = await MarcarAsync(a, profissional, faltosa, dia, 9);
        var daFiel = await MarcarAsync(a, profissional, fiel, dia, 10);
        a.Relogio.Hora = new TimeOnly(12, 0);
        // O que aconteceu no dia entra direto pela entidade (as regras do domínio valem): o teste é da leitura, não do balcão.
        var banco = a.Banco();
        var autor = new Autor(null, "Joana Recepção");
        var horarioDaFaltosa = await banco.Set<Agendamento>().AsTracking().SingleAsync(x => x.Id == daFaltosa);
        if (aFaltosaFaltou) horarioDaFaltosa.RegistrarFalta(autor, a.Relogio.Agora, a.Relogio.Agora.DateTime);
        else horarioDaFaltosa.RegistrarChegada(dia, autor, a.Relogio.Agora);
        (await banco.Set<Agendamento>().AsTracking().SingleAsync(x => x.Id == daFiel)).RegistrarChegada(dia, autor, a.Relogio.Agora);
        await banco.SaveChangesAsync();
    }

    private static async Task<Cenario> CenarioAsync()
    {
        var a = await AmbienteComBanco.CriarAsync();
        await a.PlanoInicialAsync();
        (await a.Servico<IServicoDeConfiguracaoDoFinanceiro>().SalvarAsync(new DadosDaConfiguracaoDoFinanceiro(null, null, null, null, null, null,
            NomeDaClinica: "Clínica Exemplo"))).Sucesso.Should().BeTrue();
        await a.EspecialidadesDoCatalogoAsync();
        var prof = await a.Servico<CDML.Aplicacao.Faturamento.IServicoDeCadastrosDoFaturamento>()
            .CriarProfissionalAsync(new CDML.Aplicacao.Faturamento.DadosDoProfissional("Dra. Exemplo Risco", "CRM", "654399", "SP", "225125", "Clínica geral"));
        prof.Sucesso.Should().BeTrue(prof.Mensagem);
        a.Usuario.Entrar("Joana Recepção", DaRecepcao);
        var turnos = Enumerable.Range(1, 6).Select(d => new TurnoInformado((DayOfWeek)d, new TimeOnly(8, 0), new TimeOnly(17, 0), null, null)).ToList();
        var grade = await a.Servico<IServicoDaAgenda>().DefinirGradeAsync(new DadosDaGrade(prof.Valor, 30, turnos, "10101012", null));
        grade.Sucesso.Should().BeTrue(grade.Mensagem);
        var pacientes = a.Servico<IServicoDePacientes>();
        var faltosa = await pacientes.CadastrarAsync(Paciente("Marta Exemplo Faltosa", RecepcaoNoBancoTests.Cpf("418237471"), "(11) 98765-0001"));
        var fiel = await pacientes.CadastrarAsync(Paciente("Fabiana Exemplo Fiel", RecepcaoNoBancoTests.Cpf("418237472"), "(11) 98765-0002"));
        var nova = await pacientes.CadastrarAsync(Paciente("Nair Exemplo Nova", RecepcaoNoBancoTests.Cpf("418237473"), "(11) 98765-0003"));
        faltosa.Sucesso.Should().BeTrue(faltosa.Mensagem);
        fiel.Sucesso.Should().BeTrue(fiel.Mensagem);
        nova.Sucesso.Should().BeTrue(nova.Mensagem);

        await DiaPassadoAsync(a, prof.Valor, faltosa.Valor, fiel.Valor, new DateOnly(2026, 11, 3), aFaltosaFaltou: true);
        await DiaPassadoAsync(a, prof.Valor, faltosa.Valor, fiel.Valor, new DateOnly(2026, 11, 4), aFaltosaFaltou: true);
        await DiaPassadoAsync(a, prof.Valor, faltosa.Valor, fiel.Valor, new DateOnly(2026, 11, 5), aFaltosaFaltou: false);

        a.Relogio.Hoje = Quinta;
        a.Relogio.Hora = new TimeOnly(10, 0);
        // De propósito na ordem contrária à do risco: a hora não pode ser o que ordena.
        var daFiel = await MarcarAsync(a, prof.Valor, fiel.Valor, Sexta, 9);
        var daNova = await MarcarAsync(a, prof.Valor, nova.Valor, Sexta, 10);
        var daFaltosa = await MarcarAsync(a, prof.Valor, faltosa.Valor, Sexta, 11);
        return new Cenario(a, prof.Valor, faltosa.Valor, fiel.Valor, nova.Valor, daFaltosa, daFiel, daNova);
    }

    [FatoComBanco]
    public async Task A_lista_de_amanha_vem_inteira_na_ordem_do_risco_com_o_por_que()
    {
        var c = await CenarioAsync();
        await using var a = c.A;

        var dia = await a.Servico<IServicoDoRiscoDeFalta>().DoDiaAsync();

        (dia.Data, dia.Ligado).Should().Be((Sexta, true), "sem data, é amanhã");
        // LGPD, art. 20: o risco só reordena. Os três horários em aberto estão na lista, nenhum some.
        dia.Itens.Select(i => i.AgendamentoId).Should().Equal(c.DaFaltosa, c.DaNova, c.DaFiel);
        var faltosa = dia.Itens[0];
        (faltosa.Paciente, faltosa.Inicio, faltosa.Profissional).Should().Be(("Marta Exemplo Faltosa", new TimeOnly(11, 0), "Dra. Exemplo Risco"));
        (faltosa.Faixa, faltosa.PorQue).Should().Be((FaixaDoRiscoDeFalta.Alto, "Faltou 2 das últimas 3 · ainda não confirmou"));
        // Paciente sem histórico: primeira consulta, risco baixo, e continua na lista.
        (dia.Itens[1].Faixa, dia.Itens[1].PorQue).Should().Be((FaixaDoRiscoDeFalta.Baixo, "Primeira consulta · ainda não confirmou"));
        (dia.Itens[2].Faixa, dia.Itens[2].PorQue).Should().Be((FaixaDoRiscoDeFalta.Baixo, string.Empty), "quem sempre veio não tem sinal");
    }

    [FatoComBanco]
    public async Task Confirmar_baixa_o_risco_e_ler_o_risco_nao_muda_nenhum_horario()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        (await a.Servico<IServicoDaAgenda>().ConfirmarAsync(c.DaFaltosa)).Sucesso.Should().BeTrue();

        var dia = await a.Servico<IServicoDoRiscoDeFalta>().DoDiaAsync(Sexta);

        dia.Itens.Should().HaveCount(3, "confirmado continua em aberto e continua na lista");
        var faltosa = dia.Itens.Single(i => i.AgendamentoId == c.DaFaltosa);
        (faltosa.Faixa, faltosa.Situacao, faltosa.PorQue).Should().Be((FaixaDoRiscoDeFalta.Medio, SituacaoDoAgendamento.Confirmado, "Faltou 2 das últimas 3 · já confirmou"));
        // Só leitura: os três horários seguem como estavam (data, hora e situação), nada cancelado nem remarcado.
        var agendamentos = a.Banco().Set<Agendamento>().Where(x => x.Data == Sexta).ToList();
        agendamentos.Select(x => (x.Id, x.Inicio, x.Situacao)).Should().BeEquivalentTo(new[]
        {
            (c.DaFiel, new TimeOnly(9, 0), SituacaoDoAgendamento.Agendado),
            (c.DaNova, new TimeOnly(10, 0), SituacaoDoAgendamento.Agendado),
            (c.DaFaltosa, new TimeOnly(11, 0), SituacaoDoAgendamento.Confirmado),
        });
    }

    [FatoComBanco]
    public async Task Sem_a_permissao_da_rodada_do_dia_nao_le()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        a.Usuario.Entrar("Pessoa Sem Acesso", [PermissoesDaRecepcao.VerPropriaAgenda]);

        var ler = () => a.Servico<IServicoDoRiscoDeFalta>().DoDiaAsync(Sexta);

        await ler.Should().ThrowAsync<UnauthorizedAccessException>();
    }

    [FatoComBanco]
    public async Task Com_o_recurso_desligado_a_lista_vem_vazia_e_diz_que_esta_desligado()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var desligado = new ServicoDoRiscoDeFalta(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio, a.Calendario, new Recursos(ligado: false));
        var ligado = new ServicoDoRiscoDeFalta(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio, a.Calendario, new Recursos(ligado: true));

        var dia = await desligado.DoDiaAsync(Sexta);

        (dia.Ligado, dia.Itens.Count).Should().Be((false, 0));
        (await ligado.DoDiaAsync(Sexta)).Itens.Should().HaveCount(3, "controle: ligado, a mesma leitura traz os três");
    }

    private sealed class Recursos(bool ligado) : IServicoDeRecursos
    {
        public Task<bool> EstaLigadoAsync(string chave, CancellationToken ct = default) =>
            Task.FromResult(ligado || chave != RecursosDoRiscoDeFalta.ConfirmarPrimeiro);

        public Task<bool> EstaLigadoParaAsync(string chave, Guid? usuarioId, CancellationToken ct = default) => EstaLigadoAsync(chave, ct);

        public Task<IReadOnlySet<string>> DesligadosAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlySet<string>>(ligado ? new HashSet<string>() : new HashSet<string> { RecursosDoRiscoDeFalta.ConfirmarPrimeiro });
    }
}
