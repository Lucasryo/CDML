using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Faturamento;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using CDML.Web.Previa;
using FluentAssertions;

namespace CDML.Testes.Recepcao;

/// <summary>
/// O exame em parceria sem banco (decisão do dono, 16/11/2026: feito via convênio, gera guia): a regra do pedido (o que recusa e
/// diz o que fazer), a senha que a recepção já tem e o serviço sobre dados em memória — o pedido e o rascunho da guia nascem
/// juntos, ou nada. Nomes inventados.
/// </summary>
public class RegrasDaParceriaTests
{
    private static readonly Autor Joana = new(Guid.NewGuid(), "Joana Exemplo");
    private static readonly DateTimeOffset Agora = new(2026, 11, 16, 10, 0, 0, TimeSpan.FromHours(-3));
    private static readonly DateOnly Hoje = new(2026, 11, 16);

    private static TipoDeAtendimentoDaAgenda Exame(string? codigo = "40808041", params Guid[] convenios) =>
        TipoDeAtendimentoDaAgenda.Criar("Mamografia", TipoDeAgendamento.Exame, 30, null, codigo, null, Joana, Agora, LocalDoAtendimento.EmParceria, convenios);

    [Fact]
    public void Pedido_recusa_com_a_frase_e_o_campo_e_diz_quem_resolve()
    {
        var aurora = Guid.NewGuid();
        string? Campo(Action a) => FluentActions.Invoking(a).Should().Throw<RegraVioladaException>().Which.Campo;

        Campo(() => RegrasDaParceria.ConferirPedido(null, aurora, Hoje, Hoje)).Should().Be("exame");
        var naClinica = TipoDeAtendimentoDaAgenda.Criar("Ultrassonografia", TipoDeAgendamento.Exame, 30, null, null, null, Joana, Agora);
        FluentActions.Invoking(() => RegrasDaParceria.ConferirPedido(naClinica, aurora, Hoje, Hoje)).Should().Throw<RegraVioladaException>()
            .WithMessage("Ultrassonografia é feito na clínica: marque na agenda.");
        FluentActions.Invoking(() => RegrasDaParceria.ConferirPedido(Exame(), aurora, Hoje, Hoje)).Should().Throw<RegraVioladaException>()
            .WithMessage("Mamografia ainda não tem convênio parceiro: a gerência liga em Cadastros › Especialidades e exames.");
        Campo(() => RegrasDaParceria.ConferirPedido(Exame("40808041", aurora), null, Hoje, Hoje)).Should().Be("convenio");
        Campo(() => RegrasDaParceria.ConferirPedido(Exame("40808041", aurora), Guid.NewGuid(), Hoje, Hoje)).Should().Be("convenio");
        Campo(() => RegrasDaParceria.ConferirPedido(Exame(null, aurora), aurora, Hoje, Hoje)).Should().Be("exame");
        Campo(() => RegrasDaParceria.ConferirPedido(Exame("40808041", aurora), aurora, null, Hoje)).Should().Be("data");
        Campo(() => RegrasDaParceria.ConferirPedido(Exame("40808041", aurora), aurora, Hoje.AddDays(-RegrasDaParceria.DiasParaTras - 1), Hoje)).Should().Be("data");
        Campo(() => RegrasDaParceria.ConferirPedido(Exame("40808041", aurora), aurora, Hoje.AddDays(RegrasDaParceria.DiasAFrente + 1), Hoje)).Should().Be("data");

        var desativado = Exame("40808041", aurora);
        desativado.Desativar(Joana, Agora);
        Campo(() => RegrasDaParceria.ConferirPedido(desativado, aurora, Hoje, Hoje)).Should().Be("exame");

        FluentActions.Invoking(() => RegrasDaParceria.ConferirPedido(Exame("40808041", aurora), aurora, Hoje.AddDays(-RegrasDaParceria.DiasParaTras), Hoje))
            .Should().NotThrow("o exame já feito, registrado depois, ainda cabe");
    }

    [Fact]
    public void A_senha_que_o_paciente_trouxe_vai_na_guia_e_vencida_antes_do_exame_recusa()
    {
        FluentActions.Invoking(() => RegrasDaParceria.ConferirSenha(null, null, Hoje)).Should().NotThrow("sem senha, a guia vai para a fila de Autorizações");
        FluentActions.Invoking(() => RegrasDaParceria.ConferirSenha(" 123 ", Hoje, Hoje)).Should().NotThrow();
        FluentActions.Invoking(() => RegrasDaParceria.ConferirSenha("123", Hoje.AddDays(-1), Hoje)).Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("validadeDaSenha");
        FluentActions.Invoking(() => RegrasDaParceria.ConferirSenha(null, Hoje, Hoje)).Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("senha");
        FluentActions.Invoking(() => RegrasDaParceria.ConferirSenha(new string('9', 21), null, Hoje)).Should().Throw<RegraVioladaException>().Which.Campo.Should().Be("senha");
    }

    [Fact]
    public async Task Sobre_dados_em_memoria_o_pedido_e_a_guia_nascem_juntos_ou_nada()
    {
        var dados = new DadosEmMemoria();
        var c = dados.Por(Contraparte.Criar(TipoDeContraparte.Convenio, "Convênio Exemplo Memória", null, Agora));
        var convenio = dados.Por(ConvenioDeFaturamento.Criar(c.Id, "300201", 30, 30, ExigenciaDeAutorizacao.Nunca, null, Guid.NewGuid(), Agora));
        var paciente = dados.Por(Contraparte.Criar(TipoDeContraparte.Paciente, "Paciente Exemplo Memória", null, Agora));
        var exame = dados.Por(Exame("40808041", convenio.Id));
        var usuario = new UsuarioFalso("Joana Exemplo", [PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.PedirExameEmParceria]);
        var servico = new ServicoDosExamesEmParceria(dados, usuario, new RelogioFalso(Hoje), new CDML.Integracoes.Calendario.CalendarioBancario(new CDML.Integracoes.Calendario.SemFeriadosLocais()));

        var recusado = await servico.PedirAsync(new DadosDoPedidoEmParceria(paciente.Id, exame.Id, Guid.NewGuid(), Hoje, "MEM-1", null));
        recusado.Campo.Should().Be("convenio");
        (dados.Ler<Guia>().Count(), dados.Ler<PedidoDeExameEmParceria>().Count(), dados.Ler<CarteirinhaDoPaciente>().Count()).Should().Be((0, 0, 0));

        var r = await servico.PedirAsync(new DadosDoPedidoEmParceria(paciente.Id, exame.Id, convenio.Id, Hoje, "MEM-1", null));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        var guia = dados.Ler<Guia>().Single();
        var pedido = dados.Ler<PedidoDeExameEmParceria>().Single();
        (pedido.GuiaId, guia.ConvenioId, guia.Tipo, guia.Carteirinha).Should().Be((guia.Id, convenio.Id, TipoDeGuia.SpSadt, "MEM-1"));
        dados.Ler<CarteirinhaDoPaciente>().Single().Numero.Should().Be("MEM-1", "a carteirinha nova entra no cadastro do paciente");
        dados.Ler<RegistroDeAuditoria>().Select(x => x.Acao).Should().Contain(["guia.criada", "recepcao.exame-em-parceria", "carteirinha.incluida"]);
    }
}
