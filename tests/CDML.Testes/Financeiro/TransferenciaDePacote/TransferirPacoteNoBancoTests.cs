using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using CDML.Testes.Financeiro.Banco;
using CDML.Testes.Recepcao;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Financeiro.TransferenciaDePacote;

/// <summary>v118 (A4): o pacote vendido ao paciente errado passa para o certo, num PostgreSQL de verdade (dados fictícios).</summary>
public class TransferirPacoteNoBancoTests
{
    private static async Task<Guid> OutraAsync(AmbienteComBanco a) =>
        (await a.Servico<IServicoDePacientes>().CadastrarAsync(new DadosDoPaciente("Paciente Exemplo Certa", null, new DateOnly(1990, 1, 2),
            RecepcaoNoBancoTests.Cpf("518237469"), SexoDoPaciente.Feminino, "(11) 90000-0009", null, null, null, false, false, false, null, null, null, null, null, null))).Valor;

    private static async Task<Guid> VenderAsync(AmbienteComBanco a, Guid paciente)
    {
        var pacotes = a.Servico<IServicoDePacotes>();
        var catalogo = await pacotes.IncluirNoCatalogoAsync(new NovoPacoteDoCatalogo("Retornos fictícios · 5 sessões", TipoDeAgendamento.Consulta, null, 5, 480m, 180));
        catalogo.Sucesso.Should().BeTrue(catalogo.Mensagem);
        var venda = await pacotes.VenderAsync(new VendaDePacote(paciente, catalogo.Valor, 3, Recebimento: new RecebimentoNaVenda(FormaNoBalcao.Dinheiro)));
        venda.Sucesso.Should().BeTrue(venda.Mensagem);
        return venda.Valor;
    }

    [FatoComBanco]
    public async Task Pacote_sem_sessao_usada_passa_com_a_conta_e_o_pagamento_para_o_paciente_certo_e_fica_na_trilha()
    {
        var (a, _, errada) = await PacotesNoBancoTests.MontarAsync();
        await using var _a = a;
        var pacotes = a.Servico<IServicoDePacotes>();
        var certa = await OutraAsync(a);
        var pacote = await VenderAsync(a, errada);
        (await pacotes.PedirCancelamentoAsync(pacote, "Nome errado na venda")).Sucesso.Should().BeTrue();

        (await pacotes.TransferirAsync(pacote, certa, "")).Sucesso.Should().BeFalse("transferir pede motivo");
        (await pacotes.TransferirAsync(pacote, errada, "Vendido no nome errado")).Sucesso.Should().BeFalse("para o mesmo paciente não há o que transferir");
        var feito = await pacotes.TransferirAsync(pacote, certa, "Vendido no nome errado");
        feito.Sucesso.Should().BeTrue(feito.Mensagem);

        (await pacotes.DoPacienteAsync(errada)).Should().BeEmpty();
        var lido = (await pacotes.DoPacienteAsync(certa)).Should().ContainSingle().Subject;
        (lido.SaldoAPagar, lido.Situacao, lido.PedidoDeCancelamento).Should().Be((320m, SituacaoDoPacote.Ativo, (string?)null));

        var banco = a.Banco();
        (await banco.Set<Titulo>().SingleAsync(t => t.Id == lido.TituloId)).ContraparteId.Should().Be(certa);
        (await banco.Set<Movimento>().Where(m => m.TituloId == lido.TituloId).Select(m => m.ContraparteId).ToListAsync()).Should().NotBeEmpty().And.OnlyContain(c => c == certa);
        var trilha = await banco.Set<RegistroDeAuditoria>().SingleAsync(r => r.Acao == "pacote.transferido");
        trilha.Resumo.Should().Contain("Paciente Exemplo Pacote").And.Contain("Paciente Exemplo Certa");
        trilha.Motivo.Should().Be("Vendido no nome errado");
    }

    [FatoComBanco]
    public async Task Nao_transfere_com_sessao_usada_cancelado_nem_sem_a_permissao_de_quem_cancela()
    {
        var (a, prof, errada) = await PacotesNoBancoTests.MontarAsync();
        await using var _a = a;
        var pacotes = a.Servico<IServicoDePacotes>();
        var certa = await OutraAsync(a);
        var pacote = await VenderAsync(a, errada);

        a.Usuario.Entrar("Joana Recepção", [PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.ReceberNoBalcao]);
        (await pacotes.TransferirAsync(pacote, certa, "Vendido no nome errado")).Sucesso.Should().BeFalse("a recepção pede o cancelamento, não transfere");
        a.Usuario.Entrar("Renata Gestora", [.. UsuarioFalso.TodasAsPermissoes, PermissoesDoParticular.ConfigurarTabelaDoParticular, PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.Agendar, PermissoesDaRecepcao.ReceberNoBalcao]);

        // Destino desativado ou unificado com outro cadastro: não recebe pacote.
        var banco = a.Banco();
        (await banco.Set<Contraparte>().SingleAsync(c => c.Id == certa)).Desativar();
        await banco.SaveChangesAsync();
        (await pacotes.TransferirAsync(pacote, certa, "Vendido no nome errado")).Campo.Should().Be("paciente");
        (await banco.Set<Contraparte>().SingleAsync(c => c.Id == certa)).Ativar();
        var ficha = await banco.Set<Paciente>().SingleAsync(x => x.Id == certa);
        ficha.MarcarMesclado(errada, new Autor(Guid.NewGuid(), "Renata Gestora"), a.Relogio.Agora);
        await banco.SaveChangesAsync();
        (await pacotes.TransferirAsync(pacote, certa, "Vendido no nome errado")).Campo.Should().Be("paciente");
        banco.Entry(ficha).Property(x => x.MescladoNoId).CurrentValue = null;
        await banco.SaveChangesAsync();

        var hoje = a.Relogio.Hoje;
        a.Relogio.Hoje = hoje.AddDays(-1);
        var marcado = await a.Servico<IServicoDaAgenda>().MarcarAsync(new DadosDoAgendamento(errada, prof, hoje, new TimeOnly(9, 0), TipoDeAgendamento.Consulta, null));
        marcado.Sucesso.Should().BeTrue(marcado.Mensagem);
        a.Relogio.Hoje = hoje;
        var sessao = await a.Servico<IConsumoDePacote>().ConsumirPorAtendimentoAsync(marcado.Valor!.AgendamentoId);
        sessao.Sucesso.Should().BeTrue(sessao.Mensagem);
        var usada = await pacotes.TransferirAsync(pacote, certa, "Vendido no nome errado");
        usada.Sucesso.Should().BeFalse();
        usada.Mensagem.Should().Contain("sessão usada");
        (await pacotes.DoPacienteAsync(errada)).Should().ContainSingle("nada mudou");

        var outro = await VenderAsync(a, errada);
        (await pacotes.CancelarComDevolucaoAsync(new CancelamentoDoPacote(outro, "Paciente desistiu", 160m))).Sucesso.Should().BeTrue();
        (await pacotes.TransferirAsync(outro, certa, "Vendido no nome errado")).Sucesso.Should().BeFalse("cancelado não se transfere");
    }
}
