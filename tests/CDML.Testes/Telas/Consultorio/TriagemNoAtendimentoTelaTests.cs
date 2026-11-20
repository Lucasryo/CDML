using Bunit;
using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;
using CDML.Web.Contratos;
using CDML.Web.Telas.Consultorio;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace CDML.Testes.Telas.Consultorio;

/// <summary>
/// A triagem chega ao atendimento: o cartão com o risco, os sinais e quem assinou, e a evolução ainda vazia vem com a queixa e os
/// sinais da triagem para o médico conferir. Falha de leitura vira aviso, nunca "sem triagem". A triagem aqui é falsa (a da prévia
/// não conhece os atendimentos do consultório da prévia); o atendimento é o da prévia.
/// </summary>
public class TriagemNoAtendimentoTelaTests : ContextoDasTelas
{
    private sealed class TriagemFalsa(bool falha) : ITriagemNaTela
    {
        public Task<FilaDaTriagem> FilaAsync(CancellationToken ct = default) => Task.FromResult(new FilaDaTriagem(new DateOnly(2026, 11, 12), []));

        public Task<TriagemNaTela?> TriagemAsync(Guid agendamentoId, CancellationToken ct = default) => falha
            ? throw new InvalidOperationException("banco fora")
            : Task.FromResult<TriagemNaTela?>(new TriagemNaTela(Guid.NewGuid(), agendamentoId, "Dor de cabeça há dois dias", 150, 95, 88, 18, 37.2m, 97, 70.5m, 168, null, 6,
                ClassificacaoDeRisco.Urgente, ClassificacaoDeRisco.Urgente, null, null, "Enf. Paula Exemplo", "COREN-SP 000000",
                new DateTimeOffset(2026, 11, 12, 9, 40, 0, TimeSpan.FromHours(-3)), 1, false));

        public Task<TriagemGravada> TriarAsync(Guid agendamentoId, TriagemInformada triagem, CancellationToken ct = default) => throw new NotSupportedException();

        public ClassificacaoDeRisco Sugerir(TriagemInformada triagem) => ClassificacaoDeRisco.NaoUrgente;
    }

    private IRenderedComponent<Atendimento> AbrirComTriagem(bool falha)
    {
        Services.AddScoped<ITriagemNaTela>(_ => new TriagemFalsa(falha));
        VerComoProfissional(); // quem atende na prévia é a médica fictícia; o Master só vê (D042)
        var servico = Services.GetRequiredService<IConsultorioNaTela>();
        var fila = servico.FilaAsync().GetAwaiter().GetResult();
        var linha = fila.Linhas.First(l => l.Situacao == SituacaoDoAtendimentoClinico.Aguardando);
        var id = servico.IniciarAsync(linha.AgendamentoId).GetAwaiter().GetResult().Id!.Value;
        var t = RenderComponent<Atendimento>(p => p.Add(a => a.Id, id));
        Esperar(t, () => t.FindAll("[data-faixa]").Count > 0);
        return t;
    }

    [Fact]
    public void O_cartao_da_triagem_mostra_o_risco_os_sinais_e_quem_assinou_e_a_evolucao_vazia_vem_preenchida()
    {
        var t = AbrirComTriagem(falha: false);
        Esperar(t, () => t.FindAll("[data-triagem]").Count == 1);
        t.Find("[data-triagem] [data-risco]").GetAttribute("data-risco").Should().Be(nameof(ClassificacaoDeRisco.Urgente));
        t.Find("[data-sinais-da-triagem]").TextContent.Should().Be("PA 150/95 mmHg · FC 88 bpm · FR 18 irpm · T 37,2 °C · Sat 97% · 70,5 kg · 168 cm · Dor 6/10");
        t.Find("[data-assinou]").TextContent.Should().Contain("Enf. Paula Exemplo").And.Contain("COREN-SP 000000").And.Contain("09:40");

        t.Find("#at-queixa").GetAttribute("value").Should().Be("Dor de cabeça há dois dias", "o sistema preenche o que sabe; o médico confere");
        t.Find("#at-pas").GetAttribute("value").Should().Be("150");
        t.Markup.Should().Contain("Veio da triagem; confira.", "o campo preenchido pela triagem avisa que é para conferir");
        t.Find("[data-triagem] .so-leitor").TextContent.Should().Be("Risco: ", "o leitor de tela ouve o que o selo é");
        t.FindAll("[data-falha-triagem]").Should().BeEmpty();
    }

    [Fact]
    public void Triagem_que_nao_foi_lida_vira_aviso_e_nao_preenche_nada()
    {
        var t = AbrirComTriagem(falha: true);
        Esperar(t, () => t.FindAll("[data-falha-triagem]").Count == 1);
        t.FindAll("[data-triagem]").Should().BeEmpty();
        t.FindAll("[data-falha-triagem] [data-acao=tentar-triagem]").Should().ContainSingle("a falha tem a saída: tentar de novo");
        (t.Find("#at-pas").GetAttribute("value") ?? string.Empty).Should().BeEmpty("sem a triagem lida, nada é palpite");
    }

    [Fact]
    public void O_painel_do_paciente_mostra_os_sinais_de_hoje_da_triagem_e_realca_o_que_sai_da_faixa()
    {
        // Painel do paciente (fase 2 da nova evolução): PA 150/95 sai da faixa de adulto (cor de erro); pulso 88 fica neutro;
        // peso com o IMC calculado da altura da triagem (70,5 kg, 168 cm → 25,0).
        var t = AbrirComTriagem(falha: false);
        Esperar(t, () => t.FindAll("[data-painel-do-paciente] [data-sinais-de-hoje] [data-sinal]").Count >= 3);
        var pa = t.Find("[data-sinal=pa]");
        pa.GetAttribute("data-fora").Should().Be("sim");
        pa.TextContent.Should().Contain("150/95").And.Contain("fora da faixa", "o leitor de tela ouve o realce");
        t.Find("[data-sinal=pulso]").GetAttribute("data-fora").Should().Be("nao");
        t.Find("[data-sinal=peso]").TextContent.Should().Contain("IMC 25,0").And.Contain("70,5");
        t.Find("[data-sinais-origem]").TextContent.Should().Contain("09:40", "a hora da triagem diz de onde vêm os números");
        t.FindAll("[data-painel-do-paciente] [data-alertas]").Should().ContainSingle("os remédios em uso ficam no painel");
    }
}
