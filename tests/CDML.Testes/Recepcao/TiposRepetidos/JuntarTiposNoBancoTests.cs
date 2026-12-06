using CDML.Aplicacao.Cadastros.Servicos;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using static CDML.Testes.Recepcao.TrocaDeTabela.AcertoDaFormaNoBancoTests;

namespace CDML.Testes.Recepcao;

/// <summary>v114: juntar dois tipos de atendimento copia só o preço que falta, desativa o que sai e não toca no que já foi marcado.</summary>
public class JuntarTiposNoBancoTests
{
    [FatoComBanco]
    public async Task Juntar_copia_o_preco_que_falta_mantem_o_do_que_fica_e_nao_mexe_no_marcado()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        ComoGestora(a);
        var agora = DateTimeOffset.UtcNow;
        var autor = new CDML.Dominio.Financeiro.Autor(null, "Teste");
        var banco = a.Banco();
        var fica = TipoDeAtendimentoDaAgenda.Criar("Consulta de Cardiologia", TipoDeAgendamento.Consulta, 30, null, null, null, autor, agora);
        var sai = TipoDeAtendimentoDaAgenda.Criar("Cardiologia", TipoDeAgendamento.Consulta, 30, null, null, null, autor, agora);
        var exame = TipoDeAtendimentoDaAgenda.Criar("Eco fictício", TipoDeAgendamento.Exame, 30, null, null, null, autor, agora);
        banco.AddRange(fica, sai, exame);
        await banco.SaveChangesAsync();
        var servico = a.Servico<IJuntarTiposDeAtendimento>();

        (await servico.ParecidosAsync("consulta cardiologia")).Select(p => p.Id).Should().Contain([fica.Id, sai.Id]);
        (await servico.CandidatosAsync(fica.Id)).Select(p => p.Id).Should().Contain(sai.Id).And.NotContain(exame.Id);
        (await servico.PreverAsync(fica.Id, exame.Id)).Sucesso.Should().BeFalse("natureza diferente muda a guia");
        (await servico.JuntarAsync(fica.Id, sai.Id, "  ")).Sucesso.Should().BeFalse("sem motivo não junta");

        var precos = a.Servico<IServicosEPrecos>();
        (await precos.DefinirPrecoAsync(new DefinicaoDePreco(new ChaveDoServico(TipoDeServico.Consulta, sai.Id), null, 200m))).Sucesso.Should().BeTrue();

        var previa = await servico.PreverAsync(fica.Id, sai.Id);
        previa.Sucesso.Should().BeTrue(previa.Mensagem);
        previa.Valor!.Passam.Should().ContainSingle();
        var feito = await servico.JuntarAsync(fica.Id, sai.Id, "Repetido (teste)");
        feito.Sucesso.Should().BeTrue(feito.Mensagem);

        var depois = a.Banco();
        (await depois.Set<TipoDeAtendimentoDaAgenda>().AsNoTracking().SingleAsync(t => t.Id == sai.Id)).Ativo.Should().BeFalse();
        var gravados = await depois.Set<PrecoDoParticular>().AsNoTracking().Where(p => p.TipoDeAtendimentoId == fica.Id || p.TipoDeAtendimentoId == sai.Id).ToListAsync();
        gravados.Should().HaveCount(2, "o do que sai fica onde estava; o que fica ganha a cópia").And.OnlyContain(p => p.Valor == 200m);
        (await servico.JuntarAsync(fica.Id, sai.Id, "De novo")).Sucesso.Should().BeFalse();

        ComoRecepcao(a);
        (await a.Servico<IJuntarTiposDeAtendimento>().PreverAsync(fica.Id, exame.Id)).Sucesso.Should().BeFalse();
    }
}
