using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recepcao.WhatsApp;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Recepcao;

/// <summary>
/// Teste de uso da Recepção (balcão, 01/12/2026), num PostgreSQL de verdade com dados fictícios. Hoje é quinta, 12/11/2026, 10h.
/// D5: a saída que deixa a forma negativa só entra confirmada, e a saída se desfaz (por quem lançou, nos primeiros minutos) ou se
/// estorna (quem pode devolver), sempre com trilha. D6: sem saída registrada, a declaração não inventa a hora da saída. D7: a
/// confirmação feita na agenda e a chegada contam como confirmadas na rodada do dia.
/// </summary>
public class BalcaoDoTesteDeUsoNoBancoTests
{
    private static readonly Guid JoanaId = Guid.NewGuid();

    private static void Joana(AmbienteComBanco a) => a.Usuario.Entrar("Joana Recepção", BalcaoNoBancoTests.DaRecepcao, JoanaId);

    [FatoComBanco]
    public async Task Saida_que_deixa_a_gaveta_negativa_pede_confirmacao_e_se_desfaz_ou_estorna_com_trilha()
    {
        var c = await BalcaoNoBancoTests.CenarioAsync();
        await using var a = c.A;
        Joana(a);
        (await a.Servico<IServicoDoBalcao>().ReceberAsync(BalcaoNoBancoTests.Pagamento(c.Agendamento, new ParteInformada(FormaNoBalcao.Dinheiro, 350m)))).Sucesso.Should().BeTrue();
        var es = a.Servico<IServicoDasEntradasESaidas>();
        var outras = (await es.CategoriasDeSaidaAsync())[0].Id;
        var banco = a.Banco();
        int Saidas() => banco.Set<Movimento>().Count(m => m.Tipo == TipoDeMovimento.SaidaDoBalcao);

        // Controle: dentro do saldo do dia (350 em dinheiro), entra sem perguntar.
        var troco = await es.LancarSaidaAsync(new SaidaInformada(100m, FormaNoBalcao.Dinheiro, "Troco para o caixa", outras));
        troco.Sucesso.Should().BeTrue(troco.Mensagem);

        // Sobram 250: uma saída de 300 deixaria a gaveta negativa. Sem confirmar, nada grava e o motor diz o porquê.
        var semConfirmar = await es.LancarSaidaAsync(new SaidaInformada(300m, FormaNoBalcao.Dinheiro, "Compra de material", outras));
        (semConfirmar.Sucesso, semConfirmar.Campo).Should().Be((false, "confirmar"));
        semConfirmar.Mensagem.Should().Contain("O dinheiro da gaveta fica negativo (−R$ 50,00): confirme a saída", "o menos do Formato, não o hífen");
        Saidas().Should().Be(1, "a saída não confirmada não grava");
        var confirmada = await es.LancarSaidaAsync(new SaidaInformada(300m, FormaNoBalcao.Dinheiro, "Compra de material", outras, ConfirmouNegativo: true));
        confirmada.Sucesso.Should().BeTrue(confirmada.Mensagem);

        // Desfazer: quem lançou, nos primeiros 10 minutos, estorna a própria saída (com motivo); nada se apaga.
        (await es.EstornarSaidaAsync(confirmada.Valor, " ")).Campo.Should().Be("motivo");
        var desfeita = await es.EstornarSaidaAsync(confirmada.Valor, "Lançada com o valor errado");
        desfeita.Sucesso.Should().BeTrue(desfeita.Mensagem);
        var original = await banco.Set<Movimento>().AsNoTracking().SingleAsync(m => m.Id == confirmada.Valor);
        (original.EstornadoPorId, original.MotivoDoEstorno).Should().Be((desfeita.Valor, "Lançada com o valor errado"));
        (await banco.Set<RegistroDeAuditoria>().CountAsync(r => r.Acao == "balcao.saida.estornada")).Should().Be(1);
        var dia = await es.DiaAsync(new FiltroDoDia(Hoje));
        dia.Saiu.Should().Be(100m, "a saída estornada sai do total do dia");
        dia.Estornado.Should().Be(0m, "v99 (nota da Qualidade): a saída desfeita fica riscada, não vira devolução no Estornado");
        dia.Lancamentos.Single(l => l.Id == confirmada.Valor).Situacao.Should().Be(SituacaoDoLancamento.Estornado);
        dia.Lancamentos.Single(l => l.Id == confirmada.Valor).MotivoDoDesfazer.Should().Be("Lançada com o valor errado", "a tela mostra \"Desfeita: motivo\"");
        dia.Lancamentos.Single(l => l.Id == troco.Valor).LancadoPorId.Should().Be(JoanaId, "a tela compara quem lançou pelo Id, não pelo nome");
        (await es.EstornarSaidaAsync(confirmada.Valor, "De novo")).Sucesso.Should().BeFalse("não se estorna duas vezes");

        // Passado o prazo, a recepção não desfaz mais; outra recepcionista nunca desfaz a saída de quem lançou; o financeiro estorna.
        a.Relogio.Hora = new TimeOnly(10, 11);
        (await es.EstornarSaidaAsync(troco.Valor, "Engano")).Sucesso.Should().BeFalse("passou dos 10 minutos");
        a.Relogio.Hora = new TimeOnly(10, 0);
        a.Usuario.Entrar("Maria Recepção", BalcaoNoBancoTests.DaRecepcao, Guid.NewGuid());
        (await es.EstornarSaidaAsync(troco.Valor, "Engano")).Sucesso.Should().BeFalse("só quem lançou desfaz");
        a.Usuario.Entrar("Renata Gestora", [.. BalcaoNoBancoTests.DaRecepcao, PermissoesDoFinanceiro.Estornar, PermissoesDoFinanceiro.DevolverAoPaciente]);
        a.Relogio.Hora = new TimeOnly(16, 0);
        (await es.EstornarSaidaAsync(troco.Valor, "Troco devolvido à gaveta")).Sucesso.Should().BeTrue("quem pode devolver estorna a qualquer hora do dia");
    }

    private static readonly DateOnly Hoje = new(2026, 11, 12);

    [FatoComBanco]
    public async Task Declaracao_sem_saida_registrada_diz_a_partir_da_chegada_e_com_atendido_diz_a_saida()
    {
        var c = await BalcaoNoBancoTests.CenarioAsync();
        await using var a = c.A;
        Joana(a);
        var atendimento = a.Servico<IServicoDoAtendimento>();

        // A paciente ainda está na recepção: a saída não existe (antes vinha a hora da emissão, "das 10:00 às 10:00").
        var agora = await atendimento.EmitirDeclaracaoAsync(c.Agendamento);
        agora.Sucesso.Should().BeTrue(agora.Mensagem);
        (agora.Valor!.Chegada, agora.Valor.Saida).Should().Be((new TimeOnly(10, 0), (TimeOnly?)null));

        // Controle: com o atendido marcado, a saída é a hora do atendido.
        a.Relogio.Hora = new TimeOnly(10, 40);
        var atendido = await atendimento.MarcarAtendidoAsync(c.Agendamento);
        atendido.Sucesso.Should().BeTrue(atendido.Mensagem);
        (await atendimento.EmitirDeclaracaoAsync(c.Agendamento)).Valor!.Saida.Should().Be(new TimeOnly(10, 40));
    }

    [FatoComBanco]
    public async Task Confirmacao_da_agenda_e_a_chegada_contam_como_confirmadas_na_rodada_do_dia()
    {
        var c = await BalcaoNoBancoTests.CenarioAsync();
        await using var a = c.A;
        Joana(a);
        var marcada = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Hoje, new TimeOnly(15, 0), TipoDeAgendamento.Consulta, null));
        marcada.Sucesso.Should().BeTrue(marcada.Mensagem);
        var id = marcada.Valor!.AgendamentoId;
        (await a.Servico<IServicoDaMarcacao>().RegistrarContatoAsync(id, MeioDoContato.Telefone, ResultadoDoContato.Confirmou, null)).Sucesso.Should().BeTrue();

        var whatsApp = a.Servico<IServicoDoWhatsApp>();
        var dia = await whatsApp.ConfirmacoesAsync(Hoje);
        dia.Itens.Single(i => i.AgendamentoId == id).Estado.Should().Be(EstadoDaConfirmacao.Confirmado, "a confirmação da agenda é a mesma da rodada");

        // A outra consulta do cenário (11h) já chegou: conta como confirmada e aparece "Chegou", nunca "Já passou".
        var chegou = dia.Itens.Single(i => i.AgendamentoId == c.Agendamento);
        chegou.Estado.Should().Be(EstadoDaConfirmacao.Chegou);
        RegrasDaConfirmacao.Rotulo(chegou.Estado).Should().Be("Chegou");
        dia.Quantos(GrupoDaConfirmacao.Confirmado).Should().Be(2);

        (await a.Servico<IServicoDoAtendimento>().RegistrarChegadaAsync(id, new ConferenciaDaChegada("(11) 90000-0001", null, null))).Sucesso.Should().BeTrue();
        (await whatsApp.ConfirmacoesAsync(Hoje)).Quantos(GrupoDaConfirmacao.Confirmado).Should().Be(2, "chegar não tira da conta de confirmadas");
    }

    /// <summary>F2 (teste de uso do Master, 01/12/2026): na Auditoria, o recebimento da conta da paciente saía com Paciente "—".</summary>
    [FatoComBanco]
    public async Task Na_auditoria_o_recebimento_da_conta_e_do_balcao_mostram_a_paciente()
    {
        var c = await BalcaoNoBancoTests.CenarioAsync();
        await using var a = c.A;
        Joana(a);
        // Marcar lança a conta prevista da paciente (Contas a receber); o financeiro dá baixa nela.
        var marcada = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Hoje.AddDays(1), new TimeOnly(9, 0), TipoDeAgendamento.Consulta, null));
        marcada.Sucesso.Should().BeTrue(marcada.Mensagem);
        (await a.Servico<IServicoDoBalcao>().ReceberAsync(BalcaoNoBancoTests.Pagamento(c.Agendamento, new ParteInformada(FormaNoBalcao.Dinheiro, 350m)))).Sucesso.Should().BeTrue();
        a.Usuario.EntrarComoGestor();
        var chave = ServicoDoBalcao.ChaveDoAtendimento(marcada.Valor!.AgendamentoId);
        var parcela = await a.Banco().Set<Titulo>().Where(t => t.ChaveDeOrigem == chave).SelectMany(t => t.Parcelas).Select(p => p.Id).SingleAsync();
        (await a.Servico<IServicoDeMovimentos>().RegistrarBaixaAsync(new BaixaInformada(parcela, c.Banco, Hoje, 350m))).Sucesso.Should().BeTrue();

        a.Usuario.Entrar("Renata Gestora", [CDML.Aplicacao.Gestao.PermissoesDaGestao.VerAuditoria]);
        var linhas = (await a.Servico<CDML.Aplicacao.Gestao.IConsultasDaAuditoria>().ListarAsync(new CDML.Aplicacao.Gestao.FiltroDaAuditoria(Hoje, Hoje, PorPagina: 100))).Itens;
        linhas.Single(l => l.Acao == "movimento.baixa").Paciente.Should().Be("Paciente Exemplo Balcão", "a conta é da paciente");
        linhas.Single(l => l.Acao == "balcao.recebido").Paciente.Should().Be("Paciente Exemplo Balcão");
    }
}
