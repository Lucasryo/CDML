using CDML.Aplicacao.Analise.Resumo;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Contas;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recursos;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;

namespace CDML.Testes.Analise;

/// <summary>
/// v117 (TOP5 item 3), num PostgreSQL de verdade (hoje é quinta, 12/11/2026): a conta a pagar que vence amanhã entra em "Precisa de você"; a de 10 dias, não; o
/// recurso desligado tira os alertas e quem não vê o financeiro não os recebe. Dados fictícios.
/// </summary>
public class AlertasDoDinheiroNoBancoTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);

    [FatoComBanco]
    public async Task A_conta_a_pagar_dos_proximos_3_dias_entra_no_precisa_de_voce_e_o_recurso_e_a_permissao_valem()
    {
        await using var a = await AmbienteComBanco.CriarAsync(Hoje);
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, CDML.Dominio.Acesso.PermissoesDoAcesso.ConfigurarRecursos]);
        await a.PlanoInicialAsync();
        await a.ContaAsync("Banco fictício");
        var fornecedor = await a.ContraparteAsync("Fornecedor Exemplo", TipoDeContraparte.Fornecedor);
        var contas = a.Servico<IServicoDasContasSimples>();
        (await contas.CriarAsync(new ContaNova(NaturezaDoTitulo.Pagar, fornecedor, 300m, Hoje.AddDays(1), Descricao: "Material fictício"))).Sucesso.Should().BeTrue();
        (await contas.CriarAsync(new ContaNova(NaturezaDoTitulo.Pagar, fornecedor, 500m, Hoje.AddDays(10), Descricao: "Aluguel fictício"))).Sucesso.Should().BeTrue();

        var aba = (await contas.ListarAsync(new FiltroDasContas(NaturezaDoTitulo.Pagar, AbaDasContas.AVencer, De: Hoje, Ate: Hoje.AddDays(3)))).Abas.First(x => x.Aba == AbaDasContas.AVencer);
        (aba.Quantidade, aba.Soma).Should().Be((1, 300m), "a mesma leitura da aba A vencer de Contas a pagar");
        (await a.Servico<IServicoDeRecursos>().EstaLigadoAsync(RecursosDaClinicaV117.AlertasDoDinheiro)).Should().BeTrue("nasce ligado");
        var servico = a.Servico<IPendenciasDaGestao>();
        var vencendo = (await servico.ListarAsync()).Should().ContainSingle(p => p.Tipo == TiposDePendencia.PagarVencendo).Subject;
        (vencendo.Quantidade, vencendo.Valor).Should().Be((1, (decimal?)300m), "só a que vence em até 3 dias");
        (await servico.ListarAsync(comOsAlertasDoDinheiro: false)).Should().NotContain(p => p.Tipo == TiposDePendencia.PagarVencendo,
            "o sino relê a cada tela: os alertas do dinheiro ficam só no Precisa de você do Início (a Recepção do dia no número da main)");

        (await a.Servico<IAdministracaoDeRecursos>().MudarAsync(new MudancaPedida(RecursosDaClinicaV117.AlertasDoDinheiro, EscopoDoRecurso.Ambiente, "Production", false, "Teste fictício")))
            .Sucesso.Should().BeTrue();
        (await servico.ListarAsync()).Should().NotContain(p => p.Tipo == TiposDePendencia.PagarVencendo, "recurso desligado: o alerta some");

        (await a.Servico<IAdministracaoDeRecursos>().MudarAsync(new MudancaPedida(RecursosDaClinicaV117.AlertasDoDinheiro, EscopoDoRecurso.Ambiente, "Production", true, "Teste fictício")))
            .Sucesso.Should().BeTrue();
        a.Usuario.Entrar("Joana Recepção", [CDML.Aplicacao.Recepcao.PermissoesDaRecepcao.Ver]);
        (await servico.ListarAsync()).Should().BeEmpty("quem não vê o financeiro não recebe o alerta do dinheiro");
    }
}
