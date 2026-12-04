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
/// Hoje é quinta, 12/11/2026. Ana vinha todo mês (7 atendimentos, o último há 100 dias) e tem um retorno pedido pelo médico, em
/// aberto e com a data passada (por isso não está na lista da regra: a porta dela é Retornos; nos sugeridos, entra primeiro);
/// Bia veio 1 vez há 95 dias; Caio veio 3 vezes (a última há 200 dias) e faltou 2; Dani veio 1 vez há 150 dias e teve um retorno
/// DISPENSADO (não conta: quem dispensou disse o motivo). A ordem sai da regra, o porquê diz o que pesou, a mensagem não leva
/// dado clínico, nada é enviado nem gravado, e a permissão e o recurso são conferidos.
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
            // O médico pediu o retorno da Ana em 30 dias, há 70 dias (a data passou há 40) e ele segue em aberto.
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
        (await a.Servico<IServicoDaRetencao>().PainelAsync(c.Regra)).Pacientes.Select(p => p.PacienteId).Should().BeEquivalentTo([c.Bia, c.Caio, c.Dani],
            "a Ana tem retorno em aberto: a lista da regra não a traz");

        var sugeridos = (await a.Servico<IQuemChamarDeVolta>().SugeridosAsync(c.Regra)).Itens;

        sugeridos.Select(s => s.PacienteId).Should().Equal([c.Ana, c.Bia, c.Caio, c.Dani], "Ana: retorno em atraso e vinha sempre; Bia parou há pouco; Caio falta muito; Dani, o resto");
        var ana = sugeridos[0];
        (ana.Pontos, ana.Situacao, ana.NaLista).Should().Be((90, SituacaoDoContato.RetornoPedido, false), "35 do retorno + 25 (7 vezes) + 20 (100 dias) + 0 (sem valor) + 10 (sempre veio)");
        ana.PorQue.Should().Be($"Vinha todo mês; última vez há 100 dias; retorno pedido para {Hoje.AddDays(-40):dd/MM}");
        ana.Mensagem.Should().Be("Olá, Ana! Aqui é da Clínica Exemplo. Vimos que o seu retorno ainda não foi marcado. Quer que eu veja um horário para você?");
        (sugeridos[1].Pontos, sugeridos[1].PorQue).Should().Be((30, "Veio 1 vez; última vez há 95 dias"));
        (sugeridos[2].Pontos, sugeridos[2].PorQue).Should().Be((27, "Veio 3 vezes; última vez há 200 dias; faltou 2 vezes"));
        (sugeridos[3].Pontos, sugeridos[3].PorQue, sugeridos[3].Situacao, sugeridos[3].NaLista).Should().Be((22, "Veio 1 vez; última vez há 150 dias", SituacaoDoContato.Geral, true),
            "o retorno dispensado não conta");
        sugeridos.Should().OnlyContain(s => !s.Mensagem.Contains('{') && !s.PorQue.Contains('{'));

        // Só leitura: nenhum convite, nenhuma mensagem, nenhuma trilha.
        a.WhatsApp.Convites.Should().BeEmpty();
        (await a.Banco().Set<ConviteDeRetencao>().CountAsync()).Should().Be(0);
        (await a.Banco().Set<MensagemDeWhatsApp>().CountAsync()).Should().Be(0);
    }

    [FatoComBanco]
    public async Task Quem_trabalha_a_retencao_sem_ver_os_retornos_nao_recebe_retorno_pedido()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var servico = a.Servico<IQuemChamarDeVolta>();
        var comRetornos = await servico.SugeridosAsync(c.Regra);
        comRetornos.Itens.Select(s => s.PacienteId).Should().Equal(c.Ana, c.Bia, c.Caio, c.Dani);
        comRetornos.Total.Should().Be(4);

        // A mesma pessoa sem a permissão dos Retornos: a Ana (retorno pedido em atraso, fora da lista da regra) não vem por este caminho.
        a.Usuario.Entrar("Joana Recepção Fictícia", [.. DaGerente.Where(p => p != PermissoesDasPendencias.RetornosDevidos)]);
        var semRetornos = await servico.SugeridosAsync(c.Regra);
        semRetornos.Itens.Select(s => s.PacienteId).Should().Equal(c.Bia, c.Caio, c.Dani);
        semRetornos.Total.Should().Be(3);
        semRetornos.Itens.Should().OnlyContain(s => s.NaLista && s.Situacao != SituacaoDoContato.RetornoPedido);
        semRetornos.Itens.Select(s => s.PorQue).Should().NotContain(p => p.Contains("etorno pedido", StringComparison.Ordinal));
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
        (await a.Servico<IServicoDaRetencao>().PainelAsync(c.Regra)).Pacientes.Should().HaveCount(3, "a sugestão não tira ninguém da lista");

        // A Ana pediu para não receber mais: sai também dos sugeridos (o retorno em atraso não passa por cima do pedido dela).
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
