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
/// Decisão do dono (20/11/2026): o médico nunca é travado por pagamento (cobrar e registrar como pagou é da recepção) e não depende
/// da recepção marcar "Chegou": o Chamar e o Atender do consultório registram a chegada, com a trilha "pelo profissional". Master e
/// Gerente continuam sem atender (GestaoNaoAssina).
/// </summary>
public partial class ConsultorioNoBancoTests
{
    private static async Task<Guid> MarcadoAsync(Cenario c, int hora, Guid? convenio = null)
    {
        Recepcao(c);
        var marcado = await c.A.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(c.Paciente, c.Profissional, Hoje, new TimeOnly(hora, 0), TipoDeAgendamento.Consulta, convenio));
        marcado.Sucesso.Should().BeTrue(marcado.Mensagem);
        return marcado.Valor!.AgendamentoId;
    }

    [FatoComBanco]
    public async Task O_Atender_do_medico_registra_a_chegada_do_particular_que_ainda_nao_pagou_e_nao_trava()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await MarcadoAsync(c, 14);

        Dra(c);
        var iniciado = await Atos(a).IniciarAsync(ag);
        iniciado.Sucesso.Should().BeTrue(iniciado.Mensagem);
        var agendamento = await a.Banco().Set<Agendamento>().AsNoTracking().SingleAsync(x => x.Id == ag);
        (agendamento.Situacao, agendamento.ChegadaPorNome).Should().Be((SituacaoDoAgendamento.EmAtendimento, "Dra. Ana Exemplo"));
        agendamento.ChegouEm.Should().NotBeNull();
        (await a.Banco().Set<RegistroDeAuditoria>().Where(r => r.Acao == "recepcao.chegada" && r.EntidadeId == ag).Select(r => r.Resumo).SingleAsync())
            .Should().StartWith("Chegada registrada pelo profissional");
    }

    [FatoComBanco]
    public async Task O_Chamar_do_medico_registra_a_chegada_do_convenio_e_a_recepcao_chama_sem_trava_de_pagamento()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var convenio = await MarcadoAsync(c, 15, c.Convenio);
        Dra(c);
        var chamada = await Atos(a).ChamarAsync(convenio, null);
        chamada.Sucesso.Should().BeTrue(chamada.Mensagem);
        (await a.Banco().Set<Agendamento>().AsNoTracking().SingleAsync(x => x.Id == convenio)).Situacao.Should().Be(SituacaoDoAgendamento.Chegou);

        // A recepção também chama o particular que chegou sem pagar: a cobrança fica com ela, sem travar o atendimento.
        var particular = await ChegouAsync(c, 16);
        var fila = new ServicoDaFila(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio, a.Servico<CDML.Aplicacao.Portas.ICalendarioDeDiasUteis>());
        (await fila.ChamarAsync(particular, c.Sala)).Sucesso.Should().BeTrue();
    }

    [FatoComBanco]
    public async Task Master_nao_atende_nem_registra_a_chegada()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await MarcadoAsync(c, 14);
        a.Usuario.Entrar("Master Exemplo", [.. DoProfissional, PermissoesDoConsultorio.VerTodos], Guid.NewGuid());
        (await Atos(a).IniciarAsync(ag)).Mensagem.Should().Be(BaseDoConsultorio.FraseSemProfissional);
        (await a.Banco().Set<Agendamento>().AsNoTracking().SingleAsync(x => x.Id == ag)).Situacao.Should().Be(SituacaoDoAgendamento.Agendado, "nada mudou");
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
