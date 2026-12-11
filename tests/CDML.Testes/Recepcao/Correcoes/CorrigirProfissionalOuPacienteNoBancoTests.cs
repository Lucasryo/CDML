using CDML.Dominio.Cadastros;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using T = CDML.Testes.Recepcao.TrocaDeAtendimentoNoBancoTests;

namespace CDML.Testes.Recepcao;

/// <summary>
/// v118 (A1, "errei, e agora?"): a recepção corrige no lugar o horário de HOJE lançado com o profissional ou o paciente errado, num
/// PostgreSQL de verdade, com dados fictícios. Hoje é quinta, 12/11/2026. O registro clínico acompanha o horário; o que já saiu em
/// papel é avisado e vai para a trilha. Outro dia, motivo vazio, sem permissão e consultório aberto são recusados, e a recusa não muda nada
/// nem deixa trilha; com conta no caixa, a conta vai junto (parte do Financeiro).
/// </summary>
public class CorrigirProfissionalOuPacienteNoBancoTests
{
    private const string Acao = "recepcao.horario-corrigido";

    private static void Recepcao(T.Cenario c) =>
        c.A.Usuario.Entrar("Joana Recepção", [.. T.DaRecepcao, PermissoesDaRecepcao.CorrigirProfissionalOuPaciente], Guid.NewGuid());

    private static Task<Agendamento> LerAsync(AmbienteComBanco a, Guid ag) => a.Banco().Set<Agendamento>().AsNoTracking().SingleAsync(x => x.Id == ag);

    /// <summary>Um tipo sem preço na tabela: o horário nasce sem conta no caixa (a parte do dinheiro é do Financeiro).</summary>
    private static async Task<Guid> TipoSemPrecoAsync(T.Cenario c)
    {
        c.A.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, .. T.DaRecepcao, CDML.Aplicacao.Cadastros.Especialidades.PermissoesDasEspecialidades.Configurar]);
        var r = await c.A.Servico<IServicoDaMarcacao>().CriarTipoAsync(new DadosDoTipoDeAtendimento("Retorno sem preço", TipoDeAgendamento.Consulta, 30, null, null, null));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        Recepcao(c);
        return r.Valor;
    }

    private static async Task<Guid> OutroProfissionalAsync(T.Cenario c)
    {
        c.A.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, .. T.DaRecepcao]);
        var quemRecebe = await c.A.ContraparteAsync("Dr. Exemplo Certo", TipoDeContraparte.Profissional);
        var r = await c.A.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(
            new DadosDoProfissional("Dr. Exemplo Certo", "CRM", "654399", "SP", "225125", "Ginecologia", quemRecebe));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        Recepcao(c);
        return r.Valor;
    }

    /// <summary>Chegou, foi atendido e o consultório tem a evolução finalizada e uma receita emitida.</summary>
    private static async Task<AtendimentoClinico> EvolucaoComReceitaAsync(AmbienteComBanco a, Guid ag)
    {
        var atendimento = a.Servico<IServicoDoAtendimento>();
        var chegou = await atendimento.RegistrarChegadaAsync(ag, new ConferenciaDaChegada("(11) 90000-0071", null, null));
        chegou.Sucesso.Should().BeTrue(chegou.Mensagem);
        var atendido = await atendimento.MarcarAtendidoAsync(ag);
        atendido.Sucesso.Should().BeTrue(atendido.Mensagem);
        var banco = a.Banco();
        var agendamento = await banco.Set<Agendamento>().AsNoTracking().SingleAsync(x => x.Id == ag);
        var at = AtendimentoClinico.Importar(agendamento, "Evolução fictícia de teste.", SinaisInformados.Nenhum, null, a.Relogio.Agora, "Dra. Exemplo da Troca", "teste");
        banco.Add(at);
        banco.Add(Prescricao.Emitir(at, ["Medicamento fictício 1x ao dia"], null, new Autor(null, "Dra. Exemplo da Troca"), a.Relogio.Agora));
        await banco.SaveChangesAsync();
        return at;
    }

    [FatoComBanco]
    public async Task O_paciente_errado_de_hoje_se_corrige_e_a_evolucao_e_a_receita_vao_junto_com_o_aviso_do_papel_e_a_trilha()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var ag = await T.MarcarAsync(c, T.Hoje, 11, 0, await TipoSemPrecoAsync(c));
        var at = await EvolucaoComReceitaAsync(a, ag);
        var servico = a.Servico<IServicoDaCorrecaoDoHorario>();

        var tela = await servico.PrepararAsync(ag);
        (tela!.Bloqueio, tela.PacienteId).Should().Be(((string?)null, c.Paciente));
        var previa = await servico.PreverAsync(ag, null, c.Outro);
        previa.Sucesso.Should().BeTrue(previa.Mensagem);
        previa.Valor!.Acompanham.Should().Contain(["a evolução", "1 documento"]);
        previa.Valor.JaEmitidos.Should().HaveCount(2).And.Contain(x => x.StartsWith("Receita de 12/11/2026", StringComparison.Ordinal));
        (await LerAsync(a, ag)).PacienteId.Should().Be(c.Paciente, "a prévia não grava");

        var r = await servico.CorrigirAsync(ag, null, c.Outro, "Abri o horário na ficha da paciente errada");
        r.Sucesso.Should().BeTrue(r.Mensagem);
        (await LerAsync(a, ag)).PacienteId.Should().Be(c.Outro);
        var banco = a.Banco();
        (await banco.Set<AtendimentoClinico>().AsNoTracking().SingleAsync(x => x.Id == at.Id)).PacienteId.Should().Be(c.Outro, "a evolução acompanha o horário");
        (await banco.Set<Prescricao>().AsNoTracking().SingleAsync(x => x.AtendimentoId == at.Id)).PacienteId.Should().Be(c.Outro);
        var trilha = (await T.TrilhaAsync(a, Acao)).Should().ContainSingle().Which;
        (trilha.Motivo, trilha.UsuarioNome).Should().Be(("Abri o horário na ficha da paciente errada", "Joana Recepção"));
        trilha.Resumo.Should().Contain("Outra Paciente Exemplo").And.Contain("já emitidos com o nome de antes").And.NotContain("Medicamento fictício", "a trilha não leva texto clínico");
    }

    [FatoComBanco]
    public async Task O_profissional_errado_se_corrige_antes_do_consultorio_e_depois_dele_e_recusado()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var tipo = await TipoSemPrecoAsync(c);
        var certo = await OutroProfissionalAsync(c);
        var antes = await T.MarcarAsync(c, T.Hoje, 11, 0, tipo);
        var depois = await T.MarcarAsync(c, T.Hoje, 14, 0, tipo);
        await EvolucaoComReceitaAsync(a, depois);
        var servico = a.Servico<IServicoDaCorrecaoDoHorario>();

        var r = await servico.CorrigirAsync(antes, certo, null, "Marquei com a médica errada");
        r.Sucesso.Should().BeTrue(r.Mensagem);
        r.Valor!.ProfissionalPara.Should().Be("Dr. Exemplo Certo");
        (await LerAsync(a, antes)).ProfissionalId.Should().Be(certo);

        var recusa = await servico.CorrigirAsync(depois, certo, null, "Marquei com a médica errada");
        (recusa.Sucesso, recusa.Campo, recusa.Mensagem).Should().Be((false, "profissional", ServicoDaCorrecaoDoHorario.FraseDoConsultorio("Dra. Exemplo da Troca")));
        (await LerAsync(a, depois)).ProfissionalId.Should().Be(c.Profissional, "quem abriu no consultório é quem atendeu");
        (await T.TrilhaAsync(a, Acao)).Should().ContainSingle("só a correção que gravou");
    }

    [FatoComBanco]
    public async Task O_profissional_certo_com_paciente_na_mesma_hora_e_recusado()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var tipo = await TipoSemPrecoAsync(c);
        var certo = await OutroProfissionalAsync(c);
        var ag = await T.MarcarAsync(c, T.Hoje, 11, 0, tipo);
        var banco = a.Banco();
        banco.Add(Agendamento.Marcar(c.Outro, certo, T.Hoje, new TimeOnly(11, 0), 30, TipoDeAgendamento.Consulta, null, false, null, null, new Autor(null, "teste"), a.Relogio.Agora));
        await banco.SaveChangesAsync();

        var r = await a.Servico<IServicoDaCorrecaoDoHorario>().CorrigirAsync(ag, certo, null, "Marquei com a médica errada");
        (r.Sucesso, r.Mensagem).Should().Be((false, ServicoDaCorrecaoDoHorario.FraseDoHorarioOcupado(new TimeOnly(11, 0))));
        (await LerAsync(a, ag)).ProfissionalId.Should().Be(c.Profissional);
    }

    [FatoComBanco]
    public async Task Outro_dia_motivo_vazio_e_sem_permissao_sao_recusados_sem_mudar_nada()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var semPreco = await T.MarcarAsync(c, T.Hoje, 11, 0, await TipoSemPrecoAsync(c));
        var servico = a.Servico<IServicoDaCorrecaoDoHorario>();

        var vazio = await servico.CorrigirAsync(semPreco, null, c.Outro, "  ");
        (vazio.Sucesso, vazio.Campo).Should().Be((false, "motivo"));

        (await servico.PrepararAsync(semPreco))!.BloqueioDaConta.Should().BeNull("sem conta, nada trava ao abrir");

        a.Relogio.Hoje = T.Hoje.AddDays(1);
        var outroDia = await servico.CorrigirAsync(semPreco, null, c.Outro, "Paciente errada");
        (outroDia.Sucesso, outroDia.Mensagem).Should().Be((false, ServicoDaCorrecaoDoHorario.FraseDeOutroDia));
        a.Relogio.Hoje = T.Hoje;

        a.Usuario.Entrar("Leitora Exemplo", [PermissoesDaRecepcao.Ver], Guid.NewGuid());
        var semPermissao = await servico.CorrigirAsync(semPreco, null, c.Outro, "Paciente errada");
        (semPermissao.Sucesso, semPermissao.Motivo).Should().Be((false, MotivoDaFalha.SemPermissao));

        (await LerAsync(a, semPreco)).PacienteId.Should().Be(c.Paciente);
        (await T.TrilhaAsync(a, Acao)).Should().BeEmpty();
    }

    [FatoComBanco]
    public async Task Particular_com_preco_e_conta_no_caixa_corrige_e_a_conta_passa_ao_paciente_certo_sem_tocar_a_de_outro_horario()
    {
        // v118 (junção com o Financeiro): a ContaNaCorrecaoDoAtendimento substitui a provisória, que recusava todo horário com conta.
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var comConta = await T.MarcarAsync(c, T.Hoje, 15, 0, c.Com);
        var outroHorario = await T.MarcarAsync(c, T.Hoje, 16, 0, c.Com);
        Recepcao(c);
        var servico = a.Servico<IServicoDaCorrecaoDoHorario>();
        Task<Titulo> ContaAsync(Guid ag) => a.Banco().Set<Titulo>().AsNoTracking().SingleAsync(t => t.ChaveDeOrigem == ServicoDoBalcao.ChaveDoAtendimento(ag));
        (await ContaAsync(comConta)).ContraparteId.Should().Be(c.Paciente, "o particular com preço nasce com a conta no caixa");

        (await servico.PrepararAsync(comConta))!.BloqueioDaConta.Should().BeNull("com a parte do Financeiro, a conta não trava ao abrir");
        var previa = (await servico.PreverAsync(comConta, null, c.Outro)).Valor!;
        previa.Conta.Bloqueio.Should().BeNull();
        previa.Conta.AReceber.Should().BeGreaterThan(0m, "a prévia diz o que fica a receber, agora do paciente certo");

        var r = await servico.CorrigirAsync(comConta, null, c.Outro, "Paciente errada");
        r.Sucesso.Should().BeTrue(r.Mensagem);
        (await LerAsync(a, comConta)).PacienteId.Should().Be(c.Outro);
        (await ContaAsync(comConta)).ContraparteId.Should().Be(c.Outro, "a conta acompanha o horário corrigido");
        (await ContaAsync(outroHorario)).ContraparteId.Should().Be(c.Paciente, "prova negativa: a conta de outro horário do mesmo paciente não se mexe");
        (await LerAsync(a, outroHorario)).PacienteId.Should().Be(c.Paciente);
        (await T.TrilhaAsync(a, Acao)).Should().ContainSingle();
    }

    [FatoComBanco]
    public async Task Sessao_de_pacote_baixada_recusa_trocar_o_paciente_ate_ser_devolvida_e_a_conta_do_extra_passa_ao_paciente_certo()
    {
        // Revisão da Qualidade (v118): a sessão do pacote e a conta do extra são do paciente de antes; nenhuma das duas fica para trás.
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var tipo = await TipoSemPrecoAsync(c);
        var comPacote = await T.MarcarAsync(c, T.Hoje, 11, 0, tipo);
        var comExtra = await T.MarcarAsync(c, T.Hoje, 14, 0, tipo);
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, .. T.DaRecepcao, PermissoesDoParticular.ConfigurarTabelaDoParticular]);
        var pacotes = a.Servico<IServicoDePacotes>();
        var catalogo = await pacotes.IncluirNoCatalogoAsync(new NovoPacoteDoCatalogo("Consultas · 3 sessões", TipoDeAgendamento.Consulta, null, 3, 900m, 90));
        catalogo.Sucesso.Should().BeTrue(catalogo.Mensagem);
        (await pacotes.VenderAsync(new VendaDePacote(c.Paciente, catalogo.Valor))).Sucesso.Should().BeTrue();
        var sessao = await a.Servico<IConsumoDePacote>().ConsumirPorAtendimentoAsync(comPacote);
        sessao.Valor.Should().NotBeNull(sessao.Mensagem);
        var categoria = await a.CategoriaAsync("1.01");
        var banco = a.Banco();
        banco.Add(Titulo.Criar(NaturezaDoTitulo.Receber, c.Paciente, "Extra do atendimento de 12/11/2026: curativo", null, categoria, T.Hoje,
            [new ParcelaPlanejada(60m, T.Hoje, T.Hoje)], null, null, OrigemDoTitulo.Atendimento, new Autor(null, "Gestora Exemplo"), a.Relogio.Agora,
            ServicoDoBalcao.ChaveDoExtra(comExtra)));
        await banco.SaveChangesAsync();
        Recepcao(c);
        var servico = a.Servico<IServicoDaCorrecaoDoHorario>();

        var pacote = await servico.CorrigirAsync(comPacote, null, c.Outro, "Paciente errada");
        pacote.Sucesso.Should().BeFalse();
        pacote.Mensagem.Should().Contain("Não usar o pacote", "uma frase só, a da parte do Financeiro");
        (await servico.PreverAsync(comPacote, null, c.Outro)).Valor!.Conta.Bloqueio.Should().Contain("Não usar o pacote", "a prévia já avisa");
        (await servico.PrepararAsync(comPacote))!.BloqueioDaConta.Should().BeNull("a sessão só pesa quando muda o paciente");
        (await LerAsync(a, comPacote)).PacienteId.Should().Be(c.Paciente);
        (await T.TrilhaAsync(a, Acao)).Should().BeEmpty();

        (await servico.PrepararAsync(comExtra))!.BloqueioDaConta.Should().BeNull();
        var extra = await servico.CorrigirAsync(comExtra, null, c.Outro, "Paciente errada");
        extra.Sucesso.Should().BeTrue(extra.Mensagem);
        (await a.Banco().Set<Titulo>().AsNoTracking().SingleAsync(t => t.ChaveDeOrigem == ServicoDoBalcao.ChaveDoExtra(comExtra))).ContraparteId
            .Should().Be(c.Outro, "a conta do extra é do horário: passa ao paciente certo, não fica no de antes");

        // Prova negativa: devolvida a sessão (Financeiro › Pacotes), a correção passa.
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, .. T.DaRecepcao, PermissoesDoParticular.ConfigurarTabelaDoParticular]);
        (await pacotes.DevolverSessaoAsync(sessao.Valor!.ConsumoId, "Lançada no paciente errado")).Sucesso.Should().BeTrue();
        Recepcao(c);
        var depois = await servico.CorrigirAsync(comPacote, null, c.Outro, "Paciente errada");
        depois.Sucesso.Should().BeTrue(depois.Mensagem);
        (await LerAsync(a, comPacote)).PacienteId.Should().Be(c.Outro);
    }

    [Fact]
    public void Toda_entidade_presa_ao_horario_ou_ao_atendimento_esta_nas_listas_do_que_acompanha_do_que_fica_ou_do_que_segue_o_horario()
    {
        // Revisão da Qualidade (v118): também as SEM PacienteId (ConsumoDePacote, o procedimento do extra): elas seguem o horário sem
        // cópia, e é aí que o dinheiro ou a sessão do paciente de antes podia ficar para trás.
        var com = typeof(Agendamento).Assembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && t.GetProperty("Id") is not null
                && (t.GetProperty("AtendimentoId") is not null || t.GetProperty("AgendamentoId") is not null || t.GetProperty("AgendamentoDeOrigemId") is not null))
            .Where(t => t != typeof(Agendamento))
            .Select(t => t.Name).ToList();
        com.Should().Contain(["ConsumoDePacote", "ProcedimentoNoAtendimento", "AtendimentoClinico"], "prova negativa: o filtro enxerga os tipos sem PacienteId");
        IReadOnlyList<string>[] listas = [ServicoDaCorrecaoDoHorario.Acompanham, [.. ServicoDaCorrecaoDoHorario.NaoAcompanham.Keys], [.. ServicoDaCorrecaoDoHorario.SeguemOHorario.Keys]];
        var listadas = listas.SelectMany(x => x).ToHashSet(StringComparer.Ordinal);
        com.Where(n => !listadas.Contains(n)).Should().BeEmpty(
            "entidade nova presa ao horário ou ao atendimento entra em ServicoDaCorrecaoDoHorario.Acompanham (passa ao paciente certo), em NaoAcompanham "
            + "ou em SeguemOHorario, com o porquê");
        listas.SelectMany(x => x).Should().OnlyHaveUniqueItems("cada entidade está numa lista só");
    }
}
