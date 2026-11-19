using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Consultorio;

/// <summary>
/// A trava do pagamento do particular (rodada v13, decisão do dono: paga ao marcar ou na chegada, nunca depois): Chamar e Iniciar
/// recusam com "Falta receber R$ X na recepção." até pagar, salvo "Liberar sem pagamento" (motivo e trilha). A porta do balcão
/// (quanto falta) é do Financeiro; aqui ela é falsa.
/// </summary>
public partial class ConsultorioNoBancoTests
{
    private sealed class FaltaReceber(decimal? falta) : IPagamentoDoAtendimento
    {
        public Task<decimal?> FaltaReceberParaEntrarAsync(Guid agendamentoId, CancellationToken ct = default) => Task.FromResult(falta);
    }

    private static ServicoDoConsultorio AtosComPagamento(AmbienteComBanco a, IPagamentoDoAtendimento pagamento) =>
        new(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio, a.Arquivos, new CobrancaPelaTabelaDoParticular(), pagamento: pagamento);

    [FatoComBanco]
    public async Task Particular_que_nao_pagou_nao_e_chamado_nem_atendido_ate_pagar_ou_ser_liberado_com_motivo()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await ChegouAsync(c, 14);
        var falta = new FaltaReceber(180m);

        Dra(c);
        var chamar = await AtosComPagamento(a, falta).ChamarAsync(ag, null);
        (chamar.Sucesso, chamar.Campo, chamar.Mensagem).Should().Be((false, "pagamento", "Falta receber R$ 180,00 na recepção."));
        var iniciar = await AtosComPagamento(a, falta).IniciarAsync(ag);
        (iniciar.Sucesso, iniciar.Campo).Should().Be((false, "pagamento"), "a mesma trava em todas as portas");

        // A recepção também não chama nem inicia (as portas da recepção).
        Recepcao(c);
        var fila = new ServicoDaFila(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio, a.Servico<CDML.Aplicacao.Portas.ICalendarioDeDiasUteis>(), falta);
        (await fila.ChamarAsync(ag, null)).Campo.Should().Be("pagamento");
        var atendimento = new ServicoDoAtendimento(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio, a.Servico<CDML.Aplicacao.Portas.ICalendarioDeDiasUteis>(), falta);
        (await atendimento.IniciarAtendimentoAsync(ag)).Campo.Should().Be("pagamento");

        // Liberar sem pagamento: só com a permissão e com motivo; fica na trilha.
        (await atendimento.LiberarSemPagamentoAsync(ag, "Paga na saída")).Sucesso.Should().BeFalse("a recepção de partida não libera");
        a.Usuario.Entrar("Gerente Exemplo", [.. DaRecepcao, PermissoesDaRecepcao.LiberarSemPagamento], Guid.NewGuid());
        (await atendimento.LiberarSemPagamentoAsync(ag, " ")).Campo.Should().Be("motivo");
        (await atendimento.LiberarSemPagamentoAsync(ag, "Paga na saída: combinado com a gerência")).Sucesso.Should().BeTrue();
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(r => r.Acao == "recepcao.liberado-sem-pagamento" && r.EntidadeId == ag)).Should().Be(1);

        Dra(c);
        (await AtosComPagamento(a, falta).IniciarAsync(ag)).Sucesso.Should().BeTrue("liberado, o médico atende");
    }

    [FatoComBanco]
    public async Task Convenio_e_particular_sem_nada_a_receber_entram_sem_trava()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var convenio = await ChegouAsync(c, 15, c.Convenio);
        Dra(c);
        var aberto = await AtosComPagamento(a, new FaltaReceber(180m)).IniciarAsync(convenio);
        aberto.Sucesso.Should().BeTrue("convênio não paga no balcão");
        (await Atos(a).FinalizarAsync(aberto.Valor, Evolucao())).Sucesso.Should().BeTrue("um atendimento por vez (B22)");

        var pago = await ChegouAsync(c, 16);
        Dra(c);
        (await AtosComPagamento(a, new FaltaReceber(null)).IniciarAsync(pago)).Sucesso.Should().BeTrue("já pago (ou pacote, retorno no prazo): nada a receber");
    }

    [FatoComBanco]
    public async Task O_extra_do_medico_ainda_a_receber_aparece_na_fila_do_dia_para_receber_na_saida()
    {
        // Rodada v13: o extra que o finalizar lança (conta com a chave do extra) aparece na linha como "Extra a receber" até ser pago.
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await ChegouAsync(c, 14);
        a.Usuario.EntrarComoGestor();
        var categoria = await a.CategoriaAsync("1.01");
        var extra = Titulo.Criar(NaturezaDoTitulo.Receber, c.Paciente, "Extra do atendimento: Curativo simples", null, categoria, Hoje,
            [new ParcelaPlanejada(60m, Hoje, Hoje)], null, null, OrigemDoTitulo.Atendimento, new Autor(null, "Gestora Exemplo"), a.Relogio.Agora, ServicoDoBalcao.ChaveDoExtra(ag));
        var banco = a.Banco();
        banco.Add(extra);
        await banco.SaveChangesAsync();

        Recepcao(c);
        var linha = (await a.Servico<IConsultasDaRecepcao>().FilaAsync(Hoje)).Itens.Single(x => x.AgendamentoId == ag);
        linha.ExtraAReceber.Should().BeTrue("a conta do extra tem saldo: recebe na saída");
        CDML.Web.Telas.Recepcao.RotulosDaRecepcao.Pagamento(linha)!.Value.Texto.Should().Be("Extra a receber");

        var outro = await ChegouAsync(c, 15);
        (await a.Servico<IConsultasDaRecepcao>().FilaAsync(Hoje)).Itens.Single(x => x.AgendamentoId == outro).ExtraAReceber.Should().BeFalse("sem conta do extra, nada a receber na saída");
    }
}
