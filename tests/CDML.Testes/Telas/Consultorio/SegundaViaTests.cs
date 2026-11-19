using CDML.Aplicacao.Consultorio;
using CDML.Dominio.Consultorio;
using CDML.Web.Telas.Consultorio.Documentos;
using FluentAssertions;

namespace CDML.Testes.Telas.Consultorio;

/// <summary>
/// B1: a 2ª via de cada tipo da central abre a MESMA página limpa da 1ª via (com "/2a-via" no caminho), montada do registro original, e não o
/// resumo congelado. Sem origem conhecida, volta o resumo (nulo aqui).
/// </summary>
public class SegundaViaTests
{
    private static readonly Guid Origem = Guid.NewGuid();
    private static readonly Guid Atendimento = Guid.NewGuid();

    private static DocumentoNaCentral Doc(TipoNaCentral tipo, Guid? origem, Guid? atendimento) =>
        new(Guid.NewGuid(), tipo, "Título", "2026/0004", "ABCD-EFGH", Guid.NewGuid(), "Paciente Fictício", "Dra. Exemplo",
            DateTimeOffset.UnixEpoch, SituacaoNaCentral.Valido, null, null, null, 0, origem, atendimento);

    [Theory]
    [InlineData(TipoNaCentral.Receita, "consultorio/imprimir/{at}/2a-via?doc=receita&id={o}")]
    [InlineData(TipoNaCentral.Atestado, "consultorio/imprimir/{at}/2a-via?doc=atestado&id={o}")]
    [InlineData(TipoNaCentral.PedidoDeExame, "consultorio/imprimir/{at}/2a-via?doc=exames&id={o}")]
    [InlineData(TipoNaCentral.DeclaracaoDeComparecimento, "consultorio/imprimir/{at}/2a-via?doc=declaracao")]
    [InlineData(TipoNaCentral.Laudo, "consultorio/documento/{o}/2a-via")]
    [InlineData(TipoNaCentral.Encaminhamento, "consultorio/documento/{o}/2a-via")]
    [InlineData(TipoNaCentral.TermoDeConsentimento, "consultorio/documento/{o}/2a-via")]
    [InlineData(TipoNaCentral.ReceitaDeControleEspecial, "consultorio/documento/{o}/2a-via")]
    public void Cada_tipo_abre_a_pagina_da_primeira_via(TipoNaCentral tipo, string esperado) =>
        Reimpressao.SegundaVia(Doc(tipo, Origem, Atendimento)).Should()
            .Be(esperado.Replace("{at}", Atendimento.ToString(), StringComparison.Ordinal).Replace("{o}", Origem.ToString(), StringComparison.Ordinal));

    [Fact]
    public void Sem_origem_conhecida_fica_o_conteudo_congelado() =>
        Reimpressao.SegundaVia(Doc(TipoNaCentral.Receita, null, Atendimento)).Should().BeNull();
}
