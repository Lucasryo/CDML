using CDML.Aplicacao.Recepcao;
using CDML.Aplicacao.Recepcao.AFazer;
using CDML.Dominio.Cadastros;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using F = CDML.Testes.Recepcao.AFazer.AFazerNoBancoTests;
using Pen = CDML.Aplicacao.Recepcao.PermissoesDasPendencias;
using T = CDML.Testes.Recepcao.TrocaDeAtendimentoNoBancoTests;

namespace CDML.Testes.Recepcao.AFazer;

/// <summary>
/// v115, achados da revisão do PR #24 no "A fazer agora", num PostgreSQL de verdade (dados fictícios; hoje é quinta, 12/11/2026,
/// e a clínica abre de segunda a sábado, o padrão). Prova negativa (feita): com a janela antiga das faltas, sem o filtro de quem
/// saiu da fila ou com o dia útil do financeiro no "Confirmar", o teste correspondente cai.
/// </summary>
public class AFazerDaRevisaoNoBancoTests
{
    [FatoComBanco]
    public async Task A_falta_adiada_para_depois_da_janela_volta_no_dia_marcado()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var ag = await F.FaltouOntemAsync(c, c.Paciente);   // faltou na quarta, 11/11
        var chave = RegrasDoAFazer.ChaveDaFalta(ag);
        (await a.Servico<IServicoDoAFazer>().AdiarAsync(chave, new DateOnly(2026, 11, 17), "Pediu para ligar na terça")).Sucesso.Should().BeTrue();

        a.Relogio.Hoje = new DateOnly(2026, 11, 16);   // segunda: a falta já saiu da janela, a decisão ainda a guarda nas deixadas
        var segunda = await F.LerAsync(a);
        segunda.Itens.Should().NotContain(i => i.Chave == chave);
        segunda.Deixadas.Should().ContainSingle(d => d.Sugestao.Chave == chave && d.Decisao == DecisaoDaSugestao.Adiada, "dá para reabrir antes do dia");

        a.Relogio.Hoje = new DateOnly(2026, 11, 17);   // terça, o dia marcado
        (await F.LerAsync(a)).Itens.Should().ContainSingle(i => i.Chave == chave, "a falta adiada volta no dia");

        a.Relogio.Hoje = new DateOnly(2026, 11, 19);   // depois do tempo de uma falta nova, sai como as outras
        (await F.LerAsync(a)).Itens.Should().NotContain(i => i.Chave == chave);
    }

    [FatoComBanco]
    public async Task Falta_e_retorno_de_paciente_falecido_ou_desativado_saem_da_fila()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        a.Usuario.Entrar("Joana Recepção", [.. T.DaRecepcao, Pen.RetornosDevidos], Guid.NewGuid());
        await F.FaltouOntemAsync(c, c.Paciente);
        (await F.LerAsync(a)).Itens.Should().ContainSingle(i => i.Tipo == TipoDeSugestao.Falta && i.PacienteId == c.Paciente);

        var banco = a.Banco();
        var preferencia = PreferenciaDeRetencao.Nova(c.Paciente);
        preferencia.NaoReceberMais(MotivoDeNaoReceber.Faleceu, "A família avisou (fictício).", new Autor(null, "Joana Recepção"), a.Relogio.Agora);
        banco.Add(preferencia);
        await banco.SaveChangesAsync();
        (await F.LerAsync(a)).Itens.Should().NotContain(i => i.PacienteId == c.Paciente, "ninguém liga para oferecer horário a quem faleceu");

        var pedido = await a.Servico<IServicoDasPendencias>().PedirRetornoAsync(new PedidoDeRetorno(c.Outro, c.Profissional, null, 2, null, null, c.Profissional));
        pedido.Sucesso.Should().BeTrue(pedido.Mensagem);
        a.Relogio.Hoje = new DateOnly(2026, 11, 16);
        (await F.LerAsync(a)).Itens.Should().ContainSingle(i => i.Tipo == TipoDeSugestao.Retorno && i.PacienteId == c.Outro);

        var outro = await banco.Set<Contraparte>().SingleAsync(p => p.Id == c.Outro);
        outro.Desativar();
        await banco.SaveChangesAsync();
        (await F.LerAsync(a)).Itens.Should().NotContain(i => i.PacienteId == c.Outro, "o cadastro desativado saiu da clínica");
    }

    [FatoComBanco]
    public async Task Na_sexta_o_confirmar_e_do_sabado_quando_a_clinica_abre_no_sabado()
    {
        var c = await T.CenarioAsync();
        await using var a = c.A;
        var sabado = new DateOnly(2026, 11, 14);
        await T.MarcarAsync(c, sabado, 9, 0, c.Sem);
        a.Relogio.Hoje = new DateOnly(2026, 11, 13);   // sexta

        var s = (await F.LerAsync(a)).Itens.Should().ContainSingle(i => i.Tipo == TipoDeSugestao.Confirmar).Subject;
        (s.Chave, s.Data, s.Quem).Should().Be(("confirmar:20261114", sabado, "1 paciente"));
        s.PorQue.Should().Be("Horários de amanhã ainda sem confirmação de presença.");
        (await a.Servico<IConsultasDaRecepcao>().AvisosAsync()).Should().Match<AvisosDaRecepcao>(v => v.Amanha == sabado && v.AmanhaSemConfirmar == 1, "o sino conta o mesmo dia");
    }
}
