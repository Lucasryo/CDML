using CDML.Aplicacao.Recepcao.Apoio;
using CDML.Testes.Acesso.Apoio;
using CDML.Testes.Telas.Apoio;
using CDML.Web.Implantacao;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace CDML.Testes.Telas;

/// <summary>
/// v111: o cartão "Agora" abre junto com a Recepção do dia, a tela mais usada da clínica. Aqui o serviço de verdade lê o banco
/// semeado (o semeador fictício, com o registro do Program.cs) e o teste conta os comandos SQL de UMA abertura do cartão, para a
/// leitura não voltar a montar a mesa e a fila inteiras (dezenas de comandos por abertura).
/// </summary>
[Collection(SemParalelo.Nome)]
public sealed class IdasAoBancoDoAgoraTests(ITestOutputHelper saida)
{
    /// <summary>O teto de uma abertura na recepção, já com alguém atrasado e alguém sem pagar (os caminhos que leem mais).</summary>
    public const int TetoDaRecepcao = 12;

    /// <summary>O Início da gestão: os atendidos sem conta e as guias pendentes.</summary>
    public const int TetoDaGestao = 8;

    [FatoComPostgres]
    public async Task O_cartao_Agora_abre_com_poucas_consultas_na_recepcao_e_na_gestao()
    {
        using var t = await TelasSobreOBanco.CriarAsync();
        (await ComandosDoSemeador.SemearAsync(t.ConfiguracaoDoSemeador(), ["--confirmar", SemeadorFicticio.PalavraDeConfirmacao], TextWriter.Null, TextWriter.Null))
            .Should().Be(0);
        var servico = t.Services.GetRequiredService<IServicoDoAgora>();

        t.Contador.Zerar();
        var primeira = await servico.LerAsync(InicioDoAgora.Recepcao);
        var aFrio = t.Contador.Comandos;
        t.Contador.Zerar();
        var segunda = await servico.LerAsync(InicioDoAgora.Recepcao);
        var recepcao = t.Contador.Comandos;
        t.Contador.Zerar();
        var gestao = await servico.LerAsync(InicioDoAgora.Gestao);
        var daGestao = t.Contador.Comandos;

        saida.WriteLine($"Agora na recepção: {aFrio} comandos SQL na primeira abertura, {recepcao} na seguinte ({string.Join(", ", segunda.Itens.Select(i => i.Chave))}); "
            + $"na gestão: {daGestao} ({string.Join(", ", gestao.Itens.Select(i => i.Chave))})");
        primeira.Mostra.Should().BeTrue();
        segunda.Itens.Select(i => i.Chave).Should().Equal(primeira.Itens.Select(i => i.Chave));
        aFrio.Should().BeGreaterThan(0).And.BeLessThanOrEqualTo(TetoDaRecepcao, $"o cartão da recepção lê por consultas próprias e enxutas (medido: {aFrio})");
        recepcao.Should().BeLessThanOrEqualTo(TetoDaRecepcao, $"medido: {recepcao}");
        gestao.Mostra.Should().BeTrue();
        daGestao.Should().BeLessThanOrEqualTo(TetoDaGestao, $"o cartão da gestão conta direto, sem a fila de 7 dias (medido: {daGestao})");
    }
}
