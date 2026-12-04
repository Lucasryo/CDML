using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Consultorio.Copiloto;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Consultorio;

/// <summary>
/// v111, Copiloto do consultório, "Antes de entrar" no PostgreSQL: o resumo é montado só das leituras que já existem (o histórico,
/// as alergias, os retornos devidos, os exames trazidos). Paciente novo: "primeira vez" e só o horário. Paciente que volta: a
/// última vinda com o começo da evolução, o que mudou, a alergia, o exame trazido, o retorno, os documentos da última vinda e a
/// falta. Quem não lê o prontuário não recebe nada, e nada entra em "Quem leu". Dados fictícios.
/// </summary>
public partial class ConsultorioNoBancoTests
{
    private static ServicoDoAntesDeEntrar AntesDeEntrar(AmbienteComBanco a) => new(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio, Leituras(a), V8(a),
        LeiturasDoClinico(a), a.Servico<IServicoDasPendencias>(), ExamesTrazidos(a), a.Servico<IServicoDeRecursos>());

    private static Task<int> LeiturasDoProntuarioAsync(AmbienteComBanco a) => a.Banco().Set<LeituraDoProntuario>().CountAsync();

    private static LinhaDoAntesDeEntrar Linha(AntesDeEntrar r, ParteDoAntesDeEntrar parte) => r.Linhas.First(l => l.Parte == parte);

    [FatoComBanco]
    public async Task Antes_de_entrar_na_primeira_vez_traz_so_o_horario_e_quem_nao_le_o_prontuario_nao_recebe_nada()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await ChegouAsync(c, 14);
        Dra(c);
        var id = (await Atos(a).IniciarAsync(ag)).Valor;
        var pedido = new PedidoDoAntesDeEntrar(c.Paciente, id, ag, null);

        var antes = await LeiturasDoProntuarioAsync(a);
        var r = (await AntesDeEntrar(a).LerAsync(pedido))!;
        r.PrimeiraVez.Should().BeTrue("o atendimento de agora não conta como histórico");
        r.Linhas.Should().ContainSingle().Which.Should().Be(new LinhaDoAntesDeEntrar(ParteDoAntesDeEntrar.Horario, "Hoje", "Consulta"));
        r.Mudou.Should().BeNull();
        r.Incompleto.Should().BeFalse();
        (await LeiturasDoProntuarioAsync(a)).Should().BeGreaterThan(antes, "as leituras do resumo entram em Quem leu o prontuário, como as outras");

        // A recepção não lê o prontuário: nada volta e nada é lido.
        Recepcao(c);
        antes = await LeiturasDoProntuarioAsync(a);
        (await AntesDeEntrar(a).LerAsync(pedido)).Should().BeNull();

        // A permissão sem a ligação a um profissional (e sem "ver o consultório de todos") também não basta.
        a.Usuario.Entrar("Pessoa Sem Ligação", DoProfissional, Guid.NewGuid());
        (await AntesDeEntrar(a).LerAsync(pedido)).Should().BeNull();
        (await LeiturasDoProntuarioAsync(a)).Should().Be(antes, "sem permissão, nenhuma leitura do prontuário acontece");

        // Outro profissional de saúde ligado lê o prontuário (a regra de sempre) e recebe o resumo.
        OutroDr(c);
        (await AntesDeEntrar(a).LerAsync(pedido)).Should().NotBeNull();
    }

    [FatoComBanco]
    public async Task Antes_de_entrar_de_quem_volta_traz_a_ultima_vinda_o_que_mudou_alergia_exame_retorno_documentos_e_falta()
    {
        var c = await CenarioAsync();
        await using var a = c.A;

        // A primeira vinda: atestado, pedido de exame, retorno em 30 dias e a evolução finalizada.
        var ag1 = await ChegouAsync(c, 14);
        Dra(c);
        var id1 = (await Atos(a).IniciarAsync(ag1)).Valor;
        (await Atos(a).EmitirAtestadoAsync(id1, new AtestadoInformado(2, null, false, null))).Sucesso.Should().BeTrue();
        (await Atos(a).PedirExameAsync(id1, new PedidoDeExameInformado(null, "Hemograma completo", null))).Sucesso.Should().BeTrue();
        (await V8(a).PedirRetornoAsync(id1, new RetornoInformado(30, "Trazer o hemograma"))).Sucesso.Should().BeTrue();
        (await Atos(a).FinalizarAsync(id1, Evolucao())).Sucesso.Should().BeTrue();

        // Uma semana depois: falta a um horário; no dia seguinte, a médica registra uma alergia grave.
        Recepcao(c);
        var falta = (await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Hoje.AddDays(7), new TimeOnly(10, 0), TipoDeAgendamento.Consulta, null))).Valor!.AgendamentoId;
        a.Relogio.Hoje = Hoje.AddDays(8);
        (await a.Servico<IServicoDoAtendimento>().RegistrarFaltaAsync(falta)).Sucesso.Should().BeTrue();
        Dra(c);
        (await a.Servico<IServicoDoClinico>().AdicionarProblemaAsync(c.Paciente, new AlergiaOuProblemaInformado(TipoDeProblema.Alergia, "Dipirona", GravidadeDaAlergia.Grave))).Sucesso.Should().BeTrue();

        // 35 dias depois da primeira vinda (quinta, 17/12/2026): volta, com o hemograma anexado ao horário pela recepção.
        var volta = Hoje.AddDays(35);
        a.Relogio.Hoje = volta;
        Recepcao(c);
        var marcado = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, volta, new TimeOnly(14, 0), TipoDeAgendamento.Consulta, null));
        marcado.Sucesso.Should().BeTrue(marcado.Mensagem);
        var ag2 = marcado.Valor!.AgendamentoId;
        (await Atos(a).AnexarAsync(Trazido(c, ag2, "hemograma-ficticio.pdf"), new MemoryStream(PdfFicticio))).Sucesso.Should().BeTrue();
        (await a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(ag2, new ConferenciaDaChegada("(11) 90000-0002", null, null))).Sucesso.Should().BeTrue();
        Dra(c);
        var id2 = (await Atos(a).IniciarAsync(ag2)).Valor;

        var antes = await LeiturasDoProntuarioAsync(a);
        var r = (await AntesDeEntrar(a).LerAsync(new PedidoDoAntesDeEntrar(c.Paciente, id2, ag2, null)))!;
        var registradas = await LeiturasDoProntuarioAsync(a) - antes;
        registradas.Should().BePositive();

        r.PrimeiraVez.Should().BeFalse();
        r.Incompleto.Should().BeFalse();
        Linha(r, ParteDoAntesDeEntrar.Horario).Texto.Should().Be("Consulta");
        Linha(r, ParteDoAntesDeEntrar.UltimaVinda).Should().Match<LinhaDoAntesDeEntrar>(l =>
            l.Texto == "12/11/2026 · Dra. Ana Exemplo · há 35 dias" && l.Apoio!.StartsWith("Paciente com dor de garganta há 2 dias."));
        Linha(r, ParteDoAntesDeEntrar.OQueMudou).Texto.Should().Contain("1 alergia nova").And.Contain("1 exame ou arquivo");
        Linha(r, ParteDoAntesDeEntrar.Alergias).Should().Be(new LinhaDoAntesDeEntrar(ParteDoAntesDeEntrar.Alergias, "Alergia", "Dipirona (grave)", Tom: TomDaLinha.Erro));
        Linha(r, ParteDoAntesDeEntrar.Exames).Texto.Should().Be("hemograma-ficticio");
        r.Linhas.Where(l => l.Parte == ParteDoAntesDeEntrar.Retorno).Should().Contain(l =>
            l.Texto.StartsWith("Pedido em 12/11/2026 por Dra. Ana Exemplo") && l.Texto.Contains("marcado para 17/12/2026"));
        Linha(r, ParteDoAntesDeEntrar.Documentos).Texto.Should().Contain("Atestado de 2 dias").And.Contain("Exame: Hemograma completo");
        Linha(r, ParteDoAntesDeEntrar.Faltas).Should().Match<LinhaDoAntesDeEntrar>(l => l.Rotulo == "Falta recente" && l.Texto.StartsWith("1 em 6 meses") && l.Tom == TomDaLinha.Atencao);
        r.Mudou!.AlergiasNovas.Should().Equal("Dipirona");

        // A tela que já leu o histórico passa o que leu: o resumo é o mesmo e a leitura não é registrada de novo.
        var historico = (await Leituras(a).HistoricoAsync(c.Paciente))!;
        antes = await LeiturasDoProntuarioAsync(a);
        var comOLido = (await AntesDeEntrar(a).LerAsync(new PedidoDoAntesDeEntrar(c.Paciente, id2, ag2, null, historico)))!;
        comOLido.Linhas.Should().Equal(r.Linhas);
        (await LeiturasDoProntuarioAsync(a) - antes).Should().Be(registradas - 1, "a leitura do histórico, que a tela já fez, não se repete");
    }
}
