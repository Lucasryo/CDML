using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recepcao.Retencao;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Acesso;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Dominio.Recursos;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Recepcao;

/// <summary>
/// v111, "Quem chamar de volta primeiro" num PostgreSQL de verdade, sobre a lista da retenção (regra: sem voltar há 90 dias).
/// Hoje é quinta, 12/11/2026. Ana vinha todo mês (7 atendimentos, o último há 100 dias) e tem um pedido de retorno ANTIGO do médico,
/// em aberto (o pedido saiu do sistema em 07/12/2026: fica no banco, sem tela, e não a esconde mais da lista da regra);
/// Bia veio 1 vez há 95 dias; Caio veio 3 vezes (a última há 200 dias) e faltou 2; Dani veio 1 vez há 150 dias e teve um retorno
/// DISPENSADO. A ordem sai da regra, o porquê diz o que pesou, a mensagem não leva dado clínico, nada é enviado nem gravado, e a
/// permissão e o recurso são conferidos.
/// </summary>
public class QuemChamarNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    private static readonly string[] DaGerente =
    [
        PermissoesDaRetencao.Trabalhar, PermissoesDaRetencao.EnviarEmLote, PermissoesDaRetencao.Configurar, PermissoesDaRecepcao.Ver,
        PermissoesDaRecepcao.CadastrarPaciente, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.ConfigurarAgenda, PermissoesDoAcesso.ConfigurarRecursos, PermissoesDasPendencias.RetornosDevidos,
    ];

    private sealed record Cenario(AmbienteComBanco A, Guid Regra, Guid Ana, Guid Bia, Guid Caio, Guid Dani);

    private static async Task<Cenario> CenarioAsync()
    {
        var a = await AmbienteComBanco.CriarAsync(Hoje);
        await a.PlanoInicialAsync();
        (await a.Servico<IServicoDeConfiguracaoDoFinanceiro>().SalvarAsync(new DadosDaConfiguracaoDoFinanceiro(null, null, null, null, null, null,
            NomeDaClinica: "Clínica Exemplo"))).Sucesso.Should().BeTrue();
        await a.EspecialidadesDoCatalogoAsync();
        var prof = await a.Servico<CDML.Aplicacao.Faturamento.IServicoDeCadastrosDoFaturamento>()
            .CriarProfissionalAsync(new CDML.Aplicacao.Faturamento.DadosDoProfissional("Dra. Exemplo Chama", "CRM", "654398", "SP", "225125", "Clínica geral"));
        prof.Sucesso.Should().BeTrue(prof.Mensagem);
        a.Usuario.Entrar("Gerente Exemplo", DaGerente);

        var pacientes = a.Servico<IServicoDePacientes>();
        async Task<Guid> Novo(string nome, string cpf, string tel)
        {
            var r = await pacientes.CadastrarAsync(new DadosDoPaciente(nome, null, new DateOnly(1970, 3, 14), RecepcaoNoBancoTests.Cpf(cpf), SexoDoPaciente.Feminino, tel, null, null, null,
                true, false, false, "Ficha assinada na recepção", null, null, null, null, null));
            r.Sucesso.Should().BeTrue(r.Mensagem);
            return r.Valor;
        }

        var ana = await Novo("Ana Exemplo Chama", "518237471", "(11) 98765-3001");
        var bia = await Novo("Bia Exemplo Chama", "518237472", "(11) 98765-3002");
        var caio = await Novo("Caio Exemplo Chama", "518237473", "(11) 98765-3003");
        var dani = await Novo("Dani Exemplo Chama", "518237474", "(11) 98765-3004");

        // O passado, gravado direto (a agenda não marca no passado).
        var joana = new Autor(null, "Joana");
        await using (var banco = a.Banco())
        {
            Agendamento Marcado(Guid paciente, int diasAtras, int hora)
            {
                var dia = Hoje.AddDays(-diasAtras);
                var ag = Agendamento.Marcar(paciente, prof.Valor, dia, new TimeOnly(hora, 0), 30, TipoDeAgendamento.Consulta, null, false, null, null, joana,
                    new DateTimeOffset(dia.AddDays(-7).ToDateTime(new TimeOnly(9, 0)), TimeSpan.FromHours(-3)));
                banco.Add(ag);
                return ag;
            }

            void Atendido(Guid paciente, int diasAtras, int hora = 9)
            {
                var ag = Marcado(paciente, diasAtras, hora);
                var dia = Hoje.AddDays(-diasAtras);
                ag.RegistrarChegada(dia, joana, new DateTimeOffset(dia.ToDateTime(new TimeOnly(hora, 0)).AddMinutes(-10), TimeSpan.FromHours(-3)));
                ag.MarcarAtendido(joana, new DateTimeOffset(dia.ToDateTime(new TimeOnly(hora, 30)), TimeSpan.FromHours(-3)));
            }

            void Faltou(Guid paciente, int diasAtras)
            {
                var ag = Marcado(paciente, diasAtras, 11);
                var dia = Hoje.AddDays(-diasAtras);
                var fim = dia.ToDateTime(new TimeOnly(18, 0));
                ag.RegistrarFalta(joana, new DateTimeOffset(fim, TimeSpan.FromHours(-3)), fim);
            }

            foreach (var d in new[] { 286, 255, 224, 193, 162, 131, 100 }) Atendido(ana, d);
            Atendido(bia, 95, 10);
            foreach (var d in new[] { 600, 400, 200 }) Atendido(caio, d, 14);
            Faltou(caio, 500);
            Faltou(caio, 300);
            Atendido(dani, 150, 15);
            // Pedido antigo (de antes de 07/12/2026) do retorno da Ana em 30 dias, há 70 dias, ainda em aberto no banco.
            var pedidoEm = Hoje.AddDays(-70);
            var quando = new DateTimeOffset(pedidoEm.ToDateTime(new TimeOnly(9, 0)), TimeSpan.FromHours(-3));
            banco.Add(RetornoDevido.Pedir(ana, prof.Valor, null, null, 30, null, null, pedidoEm, joana, quando));
            // O da Dani foi dispensado com motivo: não puxa a Dani para cima.
            var dispensado = RetornoDevido.Pedir(dani, prof.Valor, null, null, 30, null, null, pedidoEm, joana, quando);
            dispensado.Dispensar("A paciente fictícia mudou de cidade", joana, new DateTimeOffset(Hoje.AddDays(-20).ToDateTime(new TimeOnly(9, 0)), TimeSpan.FromHours(-3)));
            banco.Add(dispensado);
            await banco.SaveChangesAsync();
        }

        var regra = await a.Servico<IServicoDaRetencao>().SalvarRegraAsync(null, new DadosDaRegraDeRetencao("Sem voltar há 90 dias", TipoDaRegraDeRetencao.SemVoltar, 90, null, null, null, null, null,
            PagamentoNaRetencao.Qualquer, null, ModeloDaRetencao.ConviteDeRetorno, 90, 30, Hoje.AddDays(-1), null));
        regra.Sucesso.Should().BeTrue(regra.Mensagem);
        return new Cenario(a, regra.Valor, ana, bia, caio, dani);
    }

    [FatoComBanco]
    public async Task A_ordem_sugerida_sai_do_historico_com_o_porque_e_a_mensagem_e_nada_e_enviado()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        (await a.Servico<IServicoDaRetencao>().PainelAsync(c.Regra)).Pacientes.Select(p => p.PacienteId).Should().BeEquivalentTo([c.Ana, c.Bia, c.Caio, c.Dani],
            "o pedido de retorno antigo em aberto (recurso que saiu em 07/12/2026) não esconde mais a Ana da lista da regra");

        var sugeridos = (await a.Servico<IQuemChamarDeVolta>().SugeridosAsync(c.Regra)).Itens;

        sugeridos.Select(s => s.PacienteId).Should().Equal([c.Ana, c.Bia, c.Caio, c.Dani], "Ana vinha sempre; Bia parou há pouco; Caio falta muito; Dani, o resto");
        var ana = sugeridos[0];
        (ana.Pontos, ana.Situacao).Should().Be((55, SituacaoDoContato.VinhaSempre), "25 (7 vezes) + 20 (100 dias) + 0 (sem valor) + 10 (sempre veio): o pedido antigo não soma");
        ana.PorQue.Should().Be("Vinha todo mês; última vez há 100 dias");
        ana.Mensagem.Should().NotContain("retorno ainda não foi marcado");
        (sugeridos[1].Pontos, sugeridos[1].PorQue).Should().Be((30, "Veio 1 vez; última vez há 95 dias"));
        (sugeridos[2].Pontos, sugeridos[2].PorQue).Should().Be((27, "Veio 3 vezes; última vez há 200 dias; faltou 2 vezes"));
        (sugeridos[3].Pontos, sugeridos[3].PorQue, sugeridos[3].Situacao).Should().Be((22, "Veio 1 vez; última vez há 150 dias", SituacaoDoContato.Geral),
            "o retorno dispensado não conta");
        sugeridos.Should().OnlyContain(s => !s.Mensagem.Contains('{') && !s.PorQue.Contains('{'));
        sugeridos.Select(s => s.PorQue).Should().NotContain(p => p.Contains("etorno pedido", StringComparison.Ordinal));

        // Só leitura: nenhum convite, nenhuma mensagem, nenhuma trilha.
        a.WhatsApp.Convites.Should().BeEmpty();
        (await a.Banco().Set<ConviteDeRetencao>().CountAsync()).Should().Be(0);
        (await a.Banco().Set<MensagemDeWhatsApp>().CountAsync()).Should().Be(0);
    }

    [FatoComBanco]
    public async Task O_direito_de_retorno_em_aberto_continua_tirando_o_paciente_da_lista_da_regra()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var banco = a.Banco();
        var ultimo = await banco.Set<Agendamento>().AsNoTracking().Where(x => x.PacienteId == c.Bia).SingleAsync();
        banco.Add(RetornoDevido.DoDireito(ultimo, 120, new Autor(null, "Joana"), new DateTimeOffset(ultimo.Data.ToDateTime(new TimeOnly(18, 0)), TimeSpan.FromHours(-3)))!);
        await banco.SaveChangesAsync();

        (await a.Servico<IServicoDaRetencao>().PainelAsync(c.Regra)).Pacientes.Select(p => p.PacienteId).Should().BeEquivalentTo([c.Ana, c.Caio, c.Dani],
            "o direito de retorno do cadastro tem a porta dele (Retornos)");
        (await a.Servico<IQuemChamarDeVolta>().SugeridosAsync(c.Regra)).Itens.Select(s => s.PacienteId).Should().Equal(c.Ana, c.Caio, c.Dani);
    }

    [FatoComBanco]
    public async Task Quem_ja_foi_contatado_sai_dos_sugeridos_e_a_permissao_e_o_recurso_valem()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var servico = a.Servico<IQuemChamarDeVolta>();

        // A Bia foi contatada por telefone: espera a resposta, não é sugerida de novo (continua na lista da regra).
        (await a.Servico<IServicoDaRetencao>().RegistrarContatoAsync(c.Regra, c.Bia, MeioDoConvite.Telefone, RespostaAoConvite.Nenhuma, "Não atendeu")).Sucesso.Should().BeTrue();
        (await servico.SugeridosAsync(c.Regra)).Itens.Select(s => s.PacienteId).Should().Equal(c.Ana, c.Caio, c.Dani);
        (await a.Servico<IServicoDaRetencao>().PainelAsync(c.Regra)).Pacientes.Should().HaveCount(4, "a sugestão não tira ninguém da lista");

        // A Ana pediu para não receber mais: sai também dos sugeridos.
        (await a.Servico<IServicoDaRetencao>().NaoReceberMaisAsync(c.Ana, MotivoDeNaoReceber.PacientePediu, null)).Sucesso.Should().BeTrue();
        (await servico.SugeridosAsync(c.Regra)).Itens.Select(s => s.PacienteId).Should().Equal(c.Caio, c.Dani);

        // Sem a permissão da retenção: recusa.
        a.Usuario.Entrar("Camila Financeiro Fictícia", [PermissoesDoFinanceiro.Ver]);
        await FluentActions.Awaiting(() => servico.SugeridosAsync(c.Regra)).Should().ThrowAsync<UnauthorizedAccessException>();

        // Recurso desligado: lista vazia (a tela não mostra o botão).
        a.Usuario.Entrar("Gerente Exemplo", DaGerente);
        (await a.Servico<IAdministracaoDeRecursos>().MudarAsync(new MudancaPedida(RecursosDaGestaoV111.QuemChamarDeVolta, EscopoDoRecurso.Ambiente, "Production", false, "Teste fictício")))
            .Sucesso.Should().BeTrue();
        (await servico.SugeridosAsync(c.Regra)).Should().Be(ListaDeSugeridos.Vazia);
    }
}
