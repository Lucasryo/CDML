using CDML.Aplicacao.Recepcao.Retencao;
using FluentAssertions;

namespace CDML.Testes.Recepcao;

/// <summary>
/// v111, "Quem chamar de volta primeiro": a regra pura, em tabela. A pontuação (cinco partes somadas), o porquê em uma linha, a
/// mensagem pronta por situação (texto fixo, sem dado clínico e sem chave na tela) e a ordem. A pontuação só ordena: quem tem
/// zero ponto continua na lista.
/// </summary>
public class RegraDeQuemChamarTests
{
    private static HistoricoParaVoltar H(int diasSem = 100, int visitas = 1, int faltas = 0, decimal valor = 0m, string? retorno = null, int? intervalo = null) =>
        new(diasSem, visitas, faltas, valor, retorno is null ? null : DateOnly.Parse(retorno, System.Globalization.CultureInfo.InvariantCulture), intervalo);

    [Theory]
    // dias, visitas, faltas, valor, retorno?, mediana → pontos
    [InlineData(74, 7, 0, 900, true, 300, 100)]    // retorno 35 + veio 6+ 25 + até 120 dias 20 + o dobro da mediana 10 + sempre vem 10
    [InlineData(74, 7, 0, 900, false, 300, 65)]    // sem o retorno pedido
    [InlineData(100, 1, 0, 0, false, 300, 30)]     // veio 1 vez há pouco: 20 + presença 10
    [InlineData(200, 3, 2, 300, false, 300, 32)]   // 15 + 12 + na mediana 5 + presença 60% 0
    [InlineData(200, 3, 1, 0, false, 300, 32)]     // 15 + 12 + 0 + presença 75% 5
    [InlineData(300, 2, 0, 0, false, 0, 24)]       // 8 + 6 + sem mediana 0 + 10
    [InlineData(800, 1, 3, 0, false, 300, 0)]      // zero ponto: continua na lista, só vem depois
    public void A_pontuacao_soma_as_cinco_partes(int dias, int visitas, int faltas, decimal valor, bool retorno, decimal mediana, int esperado) =>
        RegraDeQuemChamar.Pontos(H(dias, visitas, faltas, valor, retorno ? "2026-11-10" : null), mediana).Should().Be(esperado);

    [Fact]
    public void O_porque_cabe_em_uma_linha_e_diz_o_que_pesou()
    {
        RegraDeQuemChamar.PorQue(H(74, 7, retorno: "2026-11-10", intervalo: 31)).Should().Be("Vinha todo mês; última vez há 74 dias; retorno pedido para 10/11");
        RegraDeQuemChamar.PorQue(H(200, 4, intervalo: 92)).Should().Be("Vinha a cada 3 meses; última vez há 200 dias");
        RegraDeQuemChamar.PorQue(H(95, 1)).Should().Be("Veio 1 vez; última vez há 95 dias");
        RegraDeQuemChamar.PorQue(H(400, 3, faltas: 2, intervalo: 200)).Should().Be("Veio 3 vezes; última vez há 400 dias; faltou 2 vezes");
        RegraDeQuemChamar.PorQue(H(120, 5, faltas: 1, intervalo: 60)).Should().Be("Vinha a cada 2 meses; última vez há 120 dias", "quem falta pouco não leva a marca");
    }

    [Theory]
    [InlineData("2026-11-10", 31, SituacaoDoContato.RetornoPedido)]
    [InlineData(null, 31, SituacaoDoContato.VinhaSempre)]
    [InlineData(null, 135, SituacaoDoContato.VinhaSempre)]
    [InlineData(null, 136, SituacaoDoContato.Geral)]
    [InlineData(null, null, SituacaoDoContato.Geral)]
    public void A_situacao_escolhe_a_mensagem(string? retorno, int? intervalo, SituacaoDoContato esperada) =>
        RegraDeQuemChamar.Situacao(H(retorno: retorno, intervalo: intervalo, visitas: 4)).Should().Be(esperada);

    [Theory]
    [InlineData(SituacaoDoContato.RetornoPedido, "Olá, Maria! Aqui é da Clínica Exemplo. Vimos que o seu retorno ainda não foi marcado. Quer que eu veja um horário para você?")]
    [InlineData(SituacaoDoContato.VinhaSempre, "Olá, Maria! Aqui é da Clínica Exemplo. Faz um tempo que você não vem. Quer que eu veja um horário para você?")]
    [InlineData(SituacaoDoContato.Geral, "Olá, Maria! Aqui é da Clínica Exemplo. Estamos com a agenda aberta e lembramos de você. Quer marcar um horário?")]
    public void A_mensagem_e_texto_fixo_com_o_nome_posto_pelo_codigo(SituacaoDoContato situacao, string esperada)
    {
        var mensagem = RegraDeQuemChamar.Mensagem(situacao, "Maria", "Clínica Exemplo");
        mensagem.Should().Be(esperada);
        mensagem.Should().NotContain("{").And.NotContain("}");
    }

    [Theory]
    [InlineData("Centro Médico Exemplo", "Aqui é do Centro Médico Exemplo.")]
    [InlineData("Instituto Exemplo", "Aqui é do Instituto Exemplo.")]
    [InlineData("Clínica Exemplo", "Aqui é da Clínica Exemplo.")]
    [InlineData("Exemplo Saúde", "Aqui é a equipe de Exemplo Saúde.")]
    public void A_mensagem_concorda_com_o_nome_da_clinica(string clinica, string esperado) =>
        RegraDeQuemChamar.Mensagem(SituacaoDoContato.Geral, "Maria", clinica).Should().Contain(esperado);

    [Fact]
    public void Sem_nome_ou_sem_clinica_a_mensagem_segue_inteira_e_sem_chave()
    {
        RegraDeQuemChamar.Mensagem(SituacaoDoContato.Geral, " ", "").Should().Be("Olá! Aqui é da clínica. Estamos com a agenda aberta e lembramos de você. Quer marcar um horário?");
    }

    [Fact]
    public void A_mediana_ignora_quem_nunca_pagou()
    {
        RegraDeQuemChamar.Mediana([0m, 100m, 300m, 0m, 500m]).Should().Be(300m);
        RegraDeQuemChamar.Mediana([100m, 300m]).Should().Be(200m);
        RegraDeQuemChamar.Mediana([0m, 0m]).Should().Be(0m);
    }

    [Fact]
    public void A_ordem_e_por_pontos_depois_quem_parou_ha_menos_tempo_e_ninguem_sai_da_lista()
    {
        SugeridoParaVoltar S(string nome, int pontos, int dias) => new(Guid.NewGuid(), nome, null, dias, pontos, "porquê", SituacaoDoContato.Geral, "mensagem");
        var ordem = RegraDeQuemChamar.Ordenar([S("Zélia Fictícia", 0, 800), S("Bruna Fictícia", 30, 200), S("Ana Fictícia", 65, 74), S("Carla Fictícia", 30, 95), S("Álvaro Fictício", 30, 95)]);
        ordem.Select(s => s.Paciente).Should().Equal("Ana Fictícia", "Álvaro Fictício", "Carla Fictícia", "Bruna Fictícia", "Zélia Fictícia");
        ordem.Should().HaveCount(5, "a pontuação só ordena a oferta de contato: quem tem zero continua na lista");
    }

    [Theory]
    [InlineData(5, 3, 3, 5)]
    [InlineData(5, 5, 5, 5)]
    [InlineData(2, 30, 2, 2)]
    [InlineData(0, 30, 0, 0)]
    public void O_corte_fica_com_os_primeiros_e_guarda_o_total(int quantos, int maximo, int naLista, int total)
    {
        var ordem = Enumerable.Range(0, quantos).Select(i => new SugeridoParaVoltar(Guid.NewGuid(), $"Paciente {i}", null, 100 + i, 50 - i, "porquê", SituacaoDoContato.Geral, "mensagem")).ToList();
        var lista = RegraDeQuemChamar.Cortar(ordem, maximo);
        lista.Itens.Should().Equal(ordem.Take(naLista));
        lista.Total.Should().Be(total);
    }
}
