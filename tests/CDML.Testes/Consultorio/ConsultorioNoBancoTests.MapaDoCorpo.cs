using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Consultorio;

/// <summary>
/// O mapa do corpo (dono, 20/11/2026): "Avaliar esta região" grava o achado por região na evolução do atendimento, um por região,
/// com trilha (sem o dado clínico). Depois de finalizado, só por adendo. Master e Gerente só leem.
/// </summary>
public partial class ConsultorioNoBancoTests
{
    [FatoComBanco]
    public async Task Avaliar_a_regiao_grava_o_achado_corrige_no_mesmo_e_sai_na_ordem_do_corpo()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await ChegouAsync(c, 14);
        Dra(c);
        var id = (await Atos(a).IniciarAsync(ag)).Valor;

        var pulmao = await Atos(a).AvaliarRegiaoAsync(id, new AvaliacaoDaRegiao("pulmoes", "Sibilos.", LadoDoCorpo.Ambos, EstadoDaRegiao.Alterado, "Broncodilatador."));
        pulmao.Sucesso.Should().BeTrue(pulmao.Mensagem);
        (await Atos(a).AvaliarRegiaoAsync(id, new AvaliacaoDaRegiao("cerebro", "Sem déficit neurológico focal.", null, EstadoDaRegiao.SemAlteracao))).Sucesso.Should().BeTrue();
        var corrigido = await Atos(a).AvaliarRegiaoAsync(id, new AvaliacaoDaRegiao("pulmoes", "Sibilos expiratórios.", LadoDoCorpo.Esquerdo, EstadoDaRegiao.Acompanhar));
        corrigido.Valor.Should().Be(pulmao.Valor, "a mesma região se corrige no mesmo achado");

        var tela = (await Leituras(a).AtendimentoAsync(id))!;
        tela.ExamePorRegiao.Select(x => x.Regiao).Should().Equal(["cerebro", "pulmoes"], "na ordem do corpo");
        var p = tela.ExamePorRegiao[1];
        (p.Achado, p.Lado, p.Estado, p.Conduta, p.Nome).Should().Be(("Sibilos expiratórios.", LadoDoCorpo.Esquerdo, EstadoDaRegiao.Acompanhar, (string?)null, "Pulmões"));
        (await a.Banco().Set<AchadoPorRegiao>().CountAsync()).Should().Be(2);
        (await a.Banco().Set<RegistroDeAuditoria>().Where(r => r.Acao.StartsWith("consultorio.regiao")).Select(r => r.Resumo).ToListAsync())
            .Should().HaveCount(3).And.NotContain(r => r.Contains("Sibilos", StringComparison.Ordinal), "a trilha diz a região e o estado, nunca o achado");
    }

    [FatoComBanco]
    public async Task Avaliar_recusa_tudo_de_uma_vez_e_depois_de_finalizado_so_por_adendo()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await ChegouAsync(c, 14);
        Dra(c);
        var id = (await Atos(a).IniciarAsync(ag)).Valor;

        var vazio = await Atos(a).AvaliarRegiaoAsync(id, new AvaliacaoDaRegiao("coracao", " ", LadoDoCorpo.Direito, EstadoDaRegiao.Alterado));
        vazio.Erros.Select(e => e.Campo).Should().BeEquivalentTo(["achado", "lado"], "o coração não tem lado; todos os erros de uma vez");
        (await Atos(a).AvaliarRegiaoAsync(id, new AvaliacaoDaRegiao("joelho", "x", null, EstadoDaRegiao.Alterado))).Campo.Should().Be("regiao");
        var semEstado = await Atos(a).AvaliarRegiaoAsync(id, new AvaliacaoDaRegiao("coracao", "Sopro sistólico.", null, null));
        semEstado.Erros.Should().ContainSingle(e => e.Campo == "estado", "sem estado escolhido não afirma que está normal");
        (await a.Banco().Set<AchadoPorRegiao>().CountAsync()).Should().Be(0, "sem estado não grava");

        (await Atos(a).AvaliarRegiaoAsync(id, new AvaliacaoDaRegiao("coracao", "Sopro sistólico.", null, EstadoDaRegiao.Acompanhar))).Sucesso.Should().BeTrue();
        (await Atos(a).FinalizarAsync(id, Evolucao())).Sucesso.Should().BeTrue();
        var depois = await Atos(a).AvaliarRegiaoAsync(id, new AvaliacaoDaRegiao("coracao", "Sem sopro.", null, EstadoDaRegiao.SemAlteracao));
        (depois.Sucesso, depois.Mensagem).Should().Be((false, "O atendimento já foi finalizado: a correção do exame entra como adendo à evolução."));
        (await Atos(a).AdicionarAdendoAsync(id, "Coração: sopro não confirmado na reavaliação.")).Sucesso.Should().BeTrue("a correção vai pelo adendo");
        (await a.Banco().Set<AchadoPorRegiao>().SingleAsync()).Achado.Should().Be("Sopro sistólico.", "o achado assinado não muda");
    }

    [FatoComBanco]
    public async Task Master_e_outro_profissional_nao_avaliam()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await ChegouAsync(c, 14);
        Dra(c);
        var id = (await Atos(a).IniciarAsync(ag)).Valor;

        a.Usuario.Entrar("Master Exemplo", [.. DoProfissional, PermissoesDoConsultorio.VerTodos], Guid.NewGuid());
        (await Atos(a).AvaliarRegiaoAsync(id, new AvaliacaoDaRegiao("pele", "Pele íntegra, sem lesões.", null, EstadoDaRegiao.SemAlteracao))).Mensagem
            .Should().Be(BaseDoConsultorio.FraseSemProfissional);
        OutroDr(c);
        (await Atos(a).AvaliarRegiaoAsync(id, new AvaliacaoDaRegiao("pele", "Pele íntegra, sem lesões.", null, EstadoDaRegiao.SemAlteracao))).Sucesso.Should().BeFalse();
        (await a.Banco().Set<AchadoPorRegiao>().CountAsync()).Should().Be(0);
    }
}
