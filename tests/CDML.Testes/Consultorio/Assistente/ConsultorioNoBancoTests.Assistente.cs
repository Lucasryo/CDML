using CDML.Aplicacao.Consultorio.Assistente;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Acesso;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recursos;
using CDML.Integracoes.Assistente;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Consultorio;

/// <summary>
/// v115, o assistente da consulta no PostgreSQL, com o adaptador falso (sem rede): desligado por padrão, nada sai; ligado, o pedido
/// sai sem o nome, o telefone e a data de nascimento do cadastro, e a trilha guarda quem, quando, o caso e o tamanho, nunca o texto
/// clínico. A recepção não pede, mesmo com o recurso ligado. Dados fictícios.
/// </summary>
public partial class ConsultorioNoBancoTests
{
    private static ServicoDoAssistenteDaConsulta Assistente(AmbienteComBanco a, IAssistenteClinico adaptador) =>
        new(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio, Leituras(a), LeiturasDoClinico(a), adaptador, a.Servico<IServicoDeRecursos>());

    private static void DraComAssistente(Cenario c) => c.A.Usuario.Entrar("Dra. Ana Exemplo", [.. DoProfissional, PermissoesDoAssistente.Usar], c.Usuario);

    [FatoComBanco]
    public async Task Assistente_desligado_por_padrao_ligado_sai_sem_identificador_e_a_trilha_nao_guarda_o_texto()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await ChegouAsync(c, 14);
        DraComAssistente(c);
        var id = (await Atos(a).IniciarAsync(ag)).Valor;
        var falso = new AssistenteFalso();
        const string rascunho = "Lívia Exemplo Prado, nascida em 20/05/1990, refere dor de garganta há 2 dias. Fone (11) 90000-0002. PA 120x80 mmHg. Retorno em 7 dias.";

        // Desligado por padrão: indisponível e nada sai.
        (await Assistente(a, falso).DisponivelAsync()).Should().BeFalse("o recurso nasce desligado");
        (await Assistente(a, falso).ProporAsync(new PedidoDoAssistenteNaTela(id, CasoDoAssistente.OrganizarEmSoap, rascunho))).Desfecho
            .Should().Be(DesfechoExterno.NaoConfigurado);
        falso.Pedidos.Should().Be(0);

        await a.Usuario.ComAsync(PermissoesDoAcesso.ConfigurarRecursos, async () =>
            (await a.Servico<IAdministracaoDeRecursos>().MudarAsync(new MudancaPedida(RecursosDoAssistente.AssistenteDaConsulta, EscopoDoRecurso.Ambiente, "Production", true,
                "Teste fictício"))).Sucesso.Should().BeTrue());
        DraComAssistente(c);

        var r = await Assistente(a, falso).ProporAsync(new PedidoDoAssistenteNaTela(id, CasoDoAssistente.OrganizarEmSoap, rascunho));
        r.Ok.Should().BeTrue(r.Mensagem);
        r.Texto.Should().Contain("Lívia Exemplo Prado", "a resposta volta reidratada, só aqui dentro");
        var saiu = falso.UltimoPedido!.Rascunho;
        saiu.Should().NotContain("Lívia").And.NotContain("Prado").And.NotContain("90000-0002").And.NotContain("20/05/1990").And.Contain("PA 120x80 mmHg");
        await Assistente(a, falso).RegistrarDecisaoAsync(new DecisaoSobreAProposta(id, CasoDoAssistente.OrganizarEmSoap, DecisaoDoMedico.Usou, r.Texto!.Length));

        var trilha = await a.Banco().Set<RegistroDeAuditoria>().Where(x => x.Acao.StartsWith("assistente.")).OrderBy(x => x.Id).ToListAsync();
        trilha.Select(x => x.Acao).Should().Equal("assistente.enviado", "assistente.usado");
        trilha.Should().OnlyContain(x => x.UsuarioId == c.Usuario && x.EntidadeId == id);
        trilha.Should().OnlyContain(x => !x.Resumo.Contains("garganta") && !x.Resumo.Contains("Lívia") && !x.Resumo.Contains("90000"), "a trilha não guarda conteúdo clínico");
        trilha[0].Resumo.Should().Contain($"{rascunho.Length} caracteres");

        // A recepção não lê o prontuário: não pede, mesmo com o recurso ligado.
        Recepcao(c);
        (await Assistente(a, falso).DisponivelAsync()).Should().BeFalse();
        falso.Pedidos.Should().Be(1);
    }

    [FatoComBanco]
    public async Task A_carteirinha_do_convenio_do_paciente_sai_mascarada_com_qualquer_pontuacao()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        await a.Usuario.ComAsync(CDML.Aplicacao.Faturamento.PermissoesDoFaturamento.Lancar, async () =>
            (await a.Servico<CDML.Aplicacao.Faturamento.IServicoDeCadastrosDoFaturamento>().IncluirCarteirinhaAsync(
                new CDML.Aplicacao.Faturamento.DadosDaCarteirinha(c.Paciente, c.Convenio, "0776655443322", null))).Sucesso.Should().BeTrue());
        await a.Usuario.ComAsync(PermissoesDoAcesso.ConfigurarRecursos, async () =>
            (await a.Servico<IAdministracaoDeRecursos>().MudarAsync(new MudancaPedida(RecursosDoAssistente.AssistenteDaConsulta, EscopoDoRecurso.Ambiente, "Production", true,
                "Teste fictício"))).Sucesso.Should().BeTrue());
        var ag = await ChegouAsync(c, 14);
        DraComAssistente(c);
        var id = (await Atos(a).IniciarAsync(ag)).Valor;
        var falso = new AssistenteFalso();

        var r = await Assistente(a, falso).ProporAsync(new PedidoDoAssistenteNaTela(id, CasoDoAssistente.OrganizarEmSoap,
            "Carteira do convênio 0776.655.443.322 conferida. Dor lombar há 3 dias."));

        r.Ok.Should().BeTrue(r.Mensagem);
        falso.UltimoPedido!.Rascunho.Should().NotContain("655.443").And.Contain("Dor lombar");
        r.Texto.Should().Contain("0776.655.443.322", "a resposta volta reidratada, só aqui dentro");
    }
}
