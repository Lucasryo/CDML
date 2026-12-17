using CDML.Aplicacao.Analise.Relatorios;
using CDML.Aplicacao.Cadastros.Especialidades;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static CDML.Testes.Recepcao.TrocaDeAtendimentoNoBancoTests;

namespace CDML.Testes.Recepcao.CorrecaoDoAtendimentoNoBanco;

/// <summary>
/// v118 (A1), num PostgreSQL de verdade com dados fictícios: o dinheiro acompanha a correção do médico ou do paciente errado.
/// Aqui o teste faz o papel da Clínica: chama o serviço, muda o agendamento e grava uma vez só.
/// </summary>
public partial class ContaNaCorrecaoNoBancoTests
{
    private static void Gestora(Cenario c) =>
        c.A.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDaRecepcao.AjustarValorDoAtendimento, PermissoesDaRecepcao.DarDesconto,
            PermissoesDoParticular.ConfigurarTabelaDoParticular, PermissoesDasEspecialidades.Configurar, .. DaRecepcao]);

    /// <summary>Outro médico, com preço próprio para a "consulta com preventivo" (a do cenário custa R$ 250).</summary>
    private static async Task<Guid> OutroMedicoAsync(Cenario c, decimal preco)
    {
        Gestora(c);
        var a = c.A;
        var quemRecebe = await a.ContraparteAsync("Dr. Exemplo Certo", TipoDeContraparte.Profissional);
        var prof = (await a.Servico<IServicoDeCadastrosDoFaturamento>().CriarProfissionalAsync(
            new DadosDoProfissional("Dr. Exemplo Certo", "CRM", "654312", "SP", "225125", "Ginecologia", quemRecebe))).Valor;
        var r = await a.Servico<IServicoDaTabelaDoParticular>().IncluirPrecoAsync(new NovoPrecoDoParticular(TipoDeAgendamento.Consulta, null, prof, "Consulta com preventivo", preco,
            new DateOnly(2026, 1, 1), TipoDeAtendimentoId: c.Com));
        r.Sucesso.Should().BeTrue(r.Mensagem);
        a.Usuario.Entrar("Joana Recepção", DaRecepcao, Guid.NewGuid());
        return prof;
    }

    private static CorrecaoDoAtendimento Medico(Cenario c, Guid ag, Guid de, Guid para) =>
        new(ag, de, para, c.Paciente, c.Paciente, "Marcado com o médico errado (fictício)");

    private static CorrecaoDoAtendimento Paciente(Cenario c, Guid ag) =>
        new(ag, c.Profissional, c.Profissional, c.Paciente, c.Outro, "Marcado no paciente errado (fictício)");

    private static Task<EfeitoNaConta> PreverAsync(Cenario c, CorrecaoDoAtendimento pedido) => c.A.Servico<IContaNaCorrecaoDoAtendimento>().PreverAsync(pedido);

    private static async Task<EfeitoNaConta> CorrigirAsync(Cenario c, CorrecaoDoAtendimento pedido)
    {
        // Um escopo só, como na tela: o serviço marca as mudanças e quem chamou grava uma vez.
        using var escopo = c.A.Escopos.CreateScope();
        var efeito = await escopo.ServiceProvider.GetRequiredService<IContaNaCorrecaoDoAtendimento>().AplicarAsync(pedido);
        await escopo.ServiceProvider.GetRequiredService<IDadosDoFinanceiro>().SalvarAsync(CancellationToken.None);
        await c.A.Banco().Set<Agendamento>().Where(x => x.Id == pedido.AgendamentoId).ExecuteUpdateAsync(s => s
            .SetProperty(x => x.ProfissionalId, pedido.ProfissionalPara).SetProperty(x => x.PacienteId, pedido.PacientePara));
        return efeito;
    }

    private static async Task<Guid> PagoAsync(Cenario c)
    {
        (await c.A.Servico<IServicoDoBalcao>().AbrirCaixaAsync(c.Gaveta, 100m)).Sucesso.Should().BeTrue();
        var ag = await MarcarAsync(c, Hoje, 9, 0, c.Com);
        await ChegarEPagarAsync(c, ag, 250m);
        return ag;
    }

    private static Task<int> ContasAsync(Cenario c) => c.A.Banco().Set<Titulo>().AsNoTracking().CountAsync();

    private static Task<List<Movimento>> EntradasAsync(Cenario c, Guid titulo) => c.A.Banco().Set<Movimento>().AsNoTracking().Where(m => m.TituloId == titulo).ToListAsync();

    [FatoComBanco]
    public async Task Medico_errado_o_pago_fica_na_mesma_conta_e_a_diferenca_do_preco_fica_a_receber()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var certo = await OutroMedicoAsync(c, 300m);
        var ag = await PagoAsync(c);
        var (antes, contas) = (await ContaAsync(a, ag), await ContasAsync(c));

        var previa = await PreverAsync(c, Medico(c, ag, c.Profissional, certo));
        (previa.Bloqueio, previa.Pago, previa.ValorDe, previa.ValorPara, previa.AReceber, previa.ADevolver).Should().Be(((string?)null, 250m, 250m, 300m, 50m, 0m));
        previa.AvisoDoRecibo.Should().Contain("Dr. Exemplo Certo");
        (await ContaAsync(a, ag)).ValorTotal.Should().Be(250m, "a prévia não grava");
        (await TrilhaAsync(a, "titulo.correcao-do-atendimento")).Should().BeEmpty();

        await CorrigirAsync(c, Medico(c, ag, c.Profissional, certo));

        var conta = await ContaAsync(a, ag);
        (conta.Id, conta.ValorTotal, conta.Parcelas.Sum(p => p.ValorBaixado)).Should().Be((antes.Id, 300m, 250m));
        (await ContasAsync(c)).Should().Be(contas, "nada de lançamento em dobro");
        (await EntradasAsync(c, conta.Id)).Should().ContainSingle("o pago fica; nada se estorna nem se cobra de novo").Which.Valor.Should().Be(250m);
        (await TrilhaAsync(a, "titulo.correcao-do-atendimento")).Should().ContainSingle().Which.Motivo.Should().Contain("médico errado");
    }

    [FatoComBanco]
    public async Task Preco_menor_depois_de_pago_e_da_gerencia_e_a_devolucao_nao_sai_sozinha()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var certo = await OutroMedicoAsync(c, 200m);
        var ag = await PagoAsync(c);

        (await PreverAsync(c, Medico(c, ag, c.Profissional, certo))).Bloqueio.Should().Contain("gerente");
        var aplicar = () => a.Servico<IContaNaCorrecaoDoAtendimento>().AplicarAsync(Medico(c, ag, c.Profissional, certo));
        await aplicar.Should().ThrowAsync<RegraVioladaException>();
        (await ContaAsync(a, ag)).ValorTotal.Should().Be(250m);

        Gestora(c);
        var efeito = await CorrigirAsync(c, Medico(c, ag, c.Profissional, certo));
        (efeito.ValorPara, efeito.ADevolver, efeito.AReceber).Should().Be((200m, 50m, 0m));
        var conta = await ContaAsync(a, ag);
        (await EntradasAsync(c, conta.Id)).Should().ContainSingle("devolver é um passo de gente, com a saída própria");
    }

    [FatoComBanco]
    public async Task Paciente_errado_conta_e_recebimento_passam_para_o_certo_sem_novo_lancamento()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await PagoAsync(c);
        var contas = await ContasAsync(c);

        var previa = await PreverAsync(c, Paciente(c, ag));
        (previa.Bloqueio, previa.Pago, previa.AReceber, previa.ADevolver).Should().Be(((string?)null, 250m, 0m, 0m));
        (await ContaAsync(a, ag)).ContraparteId.Should().Be(c.Paciente, "a prévia não grava");

        await CorrigirAsync(c, Paciente(c, ag));

        var conta = await ContaAsync(a, ag);
        (conta.ContraparteId, conta.ValorTotal).Should().Be((c.Outro, 250m));
        (await ContasAsync(c)).Should().Be(contas);
        (await EntradasAsync(c, conta.Id)).Should().ContainSingle().Which.ContraparteId.Should().Be(c.Outro);
        (await a.Banco().Set<RecebimentoNoBalcao>().AsNoTracking().SingleAsync(r => r.AgendamentoId == ag)).PacienteId.Should().Be(c.Outro);

        // Prova negativa: a mesma correção de novo, com a tela velha, não grava nada.
        (await PreverAsync(c, Paciente(c, ag))).Bloqueio.Should().Contain("mudou");
    }

    [FatoComBanco]
    public async Task Com_recibo_no_nome_errado_o_paciente_nao_troca_e_o_medico_so_avisa()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var certo = await OutroMedicoAsync(c, 250m);
        var ag = await PagoAsync(c);
        var entrada = (await EntradasAsync(c, (await ContaAsync(a, ag)).Id)).Single();
        Gestora(c);
        var recibo = await a.Servico<IServicoDeRecibos>().EmitirAsync(entrada.Id);
        recibo.Sucesso.Should().BeTrue(recibo.Mensagem);

        (await PreverAsync(c, Paciente(c, ag))).Bloqueio.Should().Contain("recibo").And.Contain("Paciente Exemplo da Troca");
        var medico = await PreverAsync(c, Medico(c, ag, c.Profissional, certo));
        medico.Bloqueio.Should().BeNull();
        medico.AvisoDoRecibo.Should().Contain("fica como foi emitido");
    }

    [FatoComBanco]
    public async Task Sessao_de_pacote_viva_nao_deixa_trocar_o_paciente()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        Gestora(c);
        var pacotes = a.Servico<IServicoDePacotes>();
        var catalogo = await pacotes.IncluirNoCatalogoAsync(new NovoPacoteDoCatalogo("Consultas fictícias · 3 sessões", TipoDeAgendamento.Consulta, null, 3, 600m, 90));
        catalogo.Sucesso.Should().BeTrue(catalogo.Mensagem);
        (await pacotes.VenderAsync(new VendaDePacote(c.Paciente, catalogo.Valor))).Sucesso.Should().BeTrue();
        var ag = await MarcarAsync(c, Hoje, 9, 0, c.Com);
        var sessao = await a.Servico<IConsumoDePacote>().ConsumirPorAtendimentoAsync(ag);
        sessao.Sucesso.Should().BeTrue(sessao.Mensagem);
        sessao.Valor.Should().NotBeNull();

        (await PreverAsync(c, Paciente(c, ag))).Bloqueio.Should().Contain("Não usar o pacote").And.Contain("Paciente Exemplo da Troca");
    }

    [FatoComBanco]
    public async Task A_conta_do_extra_tambem_passa_para_o_paciente_certo()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await PagoAsync(c);
        Gestora(c);
        var extra = Titulo.Criar(NaturezaDoTitulo.Receber, c.Paciente, "Extra do atendimento fictício", null, await a.CategoriaAsync("1.01"), Hoje,
            [new ParcelaPlanejada(60m, Hoje, Hoje)], null, null, OrigemDoTitulo.Atendimento, new Autor(null, "Gestora Exemplo"), a.Relogio.Agora, ServicoDoBalcao.ChaveDoExtra(ag));
        var banco = a.Banco();
        banco.Add(extra);
        await banco.SaveChangesAsync();

        await CorrigirAsync(c, Paciente(c, ag));

        (await a.Banco().Set<Titulo>().AsNoTracking().SingleAsync(t => t.Id == extra.Id)).ContraparteId.Should().Be(c.Outro);
        (await ContaAsync(a, ag)).ContraparteId.Should().Be(c.Outro);
    }

    [FatoComBanco]
    public async Task Mes_fechado_bloqueia_com_o_caminho()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await MarcarAsync(c, Hoje, 9, 0, c.Com);
        a.Relogio.Hoje = new DateOnly(2026, 12, 2);
        Gestora(c);
        var fechou = await a.Servico<IServicoDeFechamentoDeMes>().FecharAsync(2026, 11);
        fechou.Sucesso.Should().BeTrue(fechou.Mensagem);

        (await PreverAsync(c, Paciente(c, ag))).Bloqueio.Should().Contain("11/2026").And.Contain("reabrir");
        (await ContaAsync(a, ag)).ContraparteId.Should().Be(c.Paciente);
    }

    [FatoComBanco]
    public async Task Repasse_fechado_do_medico_errado_sai_no_proximo_uma_vez_so()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var certo = await OutroMedicoAsync(c, 250m);
        Gestora(c);
        var repasses = a.Servico<IServicoDeRepasses>();
        var codigo = (await repasses.OpcoesParaRegraAsync()).Procedimentos.First(o => o.Descricao == "Consulta com preventivo").Codigo;
        foreach (var (prof, valor) in new[] { (c.Profissional, 60m), (certo, 50m) })
        {
            var regra = await repasses.IncluirRegraAsync(new NovaRegraDeRepasse(prof, null, codigo, TipoDeRepasse.ValorFixo, valor, BaseDoRepasse.Recebido,
                new DateOnly(2026, 1, 1), OrigemDaRegra.Particular));
            regra.Sucesso.Should().BeTrue(regra.Mensagem);
        }

        var ag = await PagoAsync(c);
        (await a.Servico<IServicoDoAtendimento>().MarcarAtendidoAsync(ag)).Sucesso.Should().BeTrue();
        a.Relogio.Hoje = new DateOnly(2026, 12, 2);
        Gestora(c);
        var fechou = await repasses.FecharAsync(new PedidoDeFechamentoDeRepasse(c.Profissional, 2026, 11, new DateOnly(2026, 12, 10)));
        fechou.Sucesso.Should().BeTrue(fechou.Mensagem);

        var previa = await PreverAsync(c, Medico(c, ag, c.Profissional, certo));
        previa.AvisoDoRepasse.Should().Contain("Dra. Exemplo da Troca").And.Contain("R$ 60,00");
        (await a.Banco().Set<AjusteDeRepasse>().AsNoTracking().CountAsync()).Should().Be(0, "a prévia não grava");

        await CorrigirAsync(c, Medico(c, ag, c.Profissional, certo));
        (await a.Banco().Set<AjusteDeRepasse>().AsNoTracking().SingleAsync()).Valor.Should().Be(-60m);
        var doCerto = (await repasses.CalcularPreviaAsync(certo, 2026, 11))!;
        doCerto.Producao.Should().NotContain(l => l.AgendamentoId == ag, "enquanto está no repasse do outro, não entra em dois (v120)");
        doCerto.ParticularDeFora.Should().ContainSingle().Which.Frase.Should().Contain("Reabra aquele fechamento");

        // Corrigiu de volta (errou na correção): o desconto volta.
        await CorrigirAsync(c, Medico(c, ag, certo, c.Profissional));
        (await a.Banco().Set<AjusteDeRepasse>().AsNoTracking().SumAsync(x => x.Valor)).Should().Be(0m);

        // De novo para o certo e o recebimento é estornado: o médico errado não é descontado duas vezes.
        await CorrigirAsync(c, Medico(c, ag, c.Profissional, certo));
        var recebimento = await a.Banco().Set<RecebimentoNoBalcao>().AsNoTracking().SingleAsync(r => r.AgendamentoId == ag);
        var estorno = await a.Servico<IServicoDoBalcao>().EstornarAsync(recebimento.Id, "Estorno fictício depois da correção");
        estorno.Sucesso.Should().BeTrue(estorno.Mensagem);
        var dezembro = (await repasses.CalcularPreviaAsync(c.Profissional, 2026, 12))!;
        (dezembro.TotalDoParticular + dezembro.TotalDeAjustes).Should().Be(-60m, "um desconto só, o da correção");
    }
}
