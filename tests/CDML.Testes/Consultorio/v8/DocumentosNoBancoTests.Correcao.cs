using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Consultorio.Portas;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Consultorio.v8;

/// <summary>
/// v119 "Corrigir" sobre o PostgreSQL (dados fictícios): o fluxo abre com o rascunho do documento sem gravar nada; ao emitir sob a correção,
/// o novo ganha outro número e, NO MESMO salvamento, o antigo fica cancelado com "Corrigido: substituído pelo nº X", os dois apontando um
/// para o outro, com a trilha dos dois lados. Recusa (já cancelado, outro tipo, outro profissional) não grava nem o novo.
/// </summary>
public partial class DocumentosNoBancoTests
{
    private static ConsultasDoClinico CentralDoClinico(AmbienteComBanco a) =>
        new(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio, new CatalogoDeMedicamentosInicial());

    private static async Task<DocumentoNaCentralDeDocumentos> UmLaudoAsync(Cenario c)
    {
        Dra(c);
        var laudo = await Atos(c.A).EmitirSemAtendimentoAsync(c.Paciente, new DocumentoInformado(TipoDeDocumentoClinico.Laudo, Texto: "Fígado de tamanho normal."));
        laudo.Sucesso.Should().BeTrue(laudo.Mensagem);
        return await c.A.Banco().Set<DocumentoNaCentralDeDocumentos>().AsNoTracking().SingleAsync();
    }

    [FatoComBanco]
    public async Task Corrigir_abre_o_rascunho_sem_gravar_e_desistir_nao_muda_nada()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var antigo = await UmLaudoAsync(c);

        var rascunho = (await Pro(a).CorrigirAsync(antigo.Id))!;
        (rascunho.Tipo, rascunho.Texto, rascunho.AssinanteId, rascunho.CorrigeId, rascunho.CorrigeNumero)
            .Should().Be((TipoNaCentral.Laudo, "Fígado de tamanho normal.", (Guid?)c.Profissional, (Guid?)antigo.Id, antigo.Numero));
        (await Pro(a).CorrigirAsync(antigo.OrigemId))!.CorrigeId.Should().Be(antigo.Id, "da lista do atendimento chega o id de origem");

        // Desistir é só não emitir: nada muda na central.
        var depois = await a.Banco().Set<DocumentoNaCentralDeDocumentos>().AsNoTracking().ToListAsync();
        depois.Should().ContainSingle().Which.Situacao.Should().Be(SituacaoNaCentral.Valido);
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(r => r.Acao.StartsWith("consultorio.documento-corr"))).Should().Be(0);

        Colega(c);
        (await Pro(a).CorrigirAsync(antigo.Id)).Should().BeNull("o colega não corrige o documento que outro assinou");
        Recepcao(c);
        (await Pro(a).CorrigirAsync(antigo.Id)).Should().BeNull("a recepção não emite documento clínico");
    }

    [FatoComBanco]
    public async Task Corrigir_emite_o_novo_e_cancela_o_antigo_no_mesmo_salvamento_com_a_trilha_dos_dois_lados()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var antigo = await UmLaudoAsync(c);

        using (CorrecaoDoDocumento.Abrir(antigo.Id, "  Medida do lobo trocada  "))
        {
            var feito = await Atos(a).EmitirSemAtendimentoAsync(c.Paciente,
                new DocumentoInformado(TipoDeDocumentoClinico.Laudo, Texto: "Fígado de tamanho normal. Vesícula sem cálculos."));
            feito.Sucesso.Should().BeTrue(feito.Mensagem);
        }

        CorrecaoDoDocumento.EmCurso.Should().BeNull("fechar o escopo devolve o fluxo ao normal");
        var docs = await a.Banco().Set<DocumentoNaCentralDeDocumentos>().AsNoTracking().ToListAsync();
        var velho = docs.Single(d => d.Id == antigo.Id);
        var novo = docs.Single(d => d.Id != antigo.Id);
        novo.Numero.Should().NotBe(velho.Numero);
        novo.Conteudo.Should().Contain("Vesícula sem cálculos.");
        (velho.Situacao, velho.SubstituidoPorId, novo.CorrigeId, novo.Situacao)
            .Should().Be((SituacaoNaCentral.Cancelado, (Guid?)novo.Id, (Guid?)velho.Id, SituacaoNaCentral.Valido));
        velho.MotivoDoCancelamento.Should().Be($"Corrigido: substituído pelo nº {novo.Numero}. Medida do lobo trocada");

        var trilha = await a.Banco().Set<RegistroDeAuditoria>().AsNoTracking().Where(r => r.Acao.StartsWith("consultorio.documento-corr")).ToListAsync();
        trilha.Single(r => r.Acao == "consultorio.documento-corrigido").Resumo.Should().Contain($"substituído pelo nº {novo.Numero}");
        trilha.Single(r => r.Acao == "consultorio.documento-correcao").Resumo.Should().Contain($"corrige o nº {velho.Numero}");

        // A central e a conferência dizem os dois lados.
        var central = await CentralDoClinico(a).DocumentosAsync(c.Paciente);
        central.Single(d => d.Id == novo.Id).Should().Match<DocumentoNaCentral>(d => d.CorrigeNumero == velho.Numero && d.Corrige);
        central.Single(d => d.Id == velho.Id).Should().Match<DocumentoNaCentral>(d => d.SubstituidoPorNumero == novo.Numero && !d.Corrige);
        var conferido = (await CentralDoClinico(a).ConferirAsync(velho.Codigo))!;
        (conferido.Situacao, conferido.SubstituidoPorNumero).Should().Be((SituacaoNaCentral.Cancelado, novo.Numero));
    }

    [FatoComBanco]
    public async Task Corrigir_recusado_nao_grava_nem_o_documento_novo()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var antigo = await UmLaudoAsync(c);

        // Outro tipo: o atestado não corrige o laudo.
        using (CorrecaoDoDocumento.Abrir(antigo.Id, null))
        {
            (await Nucleo(a).EmitirAtestadoSemAtendimentoAsync(c.Paciente, new AtestadoInformado(1, null, false, null))).Sucesso.Should().BeFalse();
        }

        // Outro profissional: não corrige o que a Dra. Ana assinou.
        Colega(c);
        using (CorrecaoDoDocumento.Abrir(antigo.Id, null))
        {
            (await Atos(a).EmitirSemAtendimentoAsync(c.Paciente, new DocumentoInformado(TipoDeDocumentoClinico.Laudo, Texto: "Outro texto."))).Sucesso.Should().BeFalse();
        }

        (await a.Banco().Set<DocumentoNaCentralDeDocumentos>().CountAsync()).Should().Be(1, "a recusa desfaz o salvamento inteiro");
        (await a.Banco().Set<DocumentoNaCentralDeDocumentos>().AsNoTracking().SingleAsync()).Situacao.Should().Be(SituacaoNaCentral.Valido);

        // Já cancelado: corrigido uma vez, a segunda correção do mesmo antigo é recusada.
        Dra(c);
        using (CorrecaoDoDocumento.Abrir(antigo.Id, null))
        {
            (await Atos(a).EmitirSemAtendimentoAsync(c.Paciente, new DocumentoInformado(TipoDeDocumentoClinico.Laudo, Texto: "Primeira correção."))).Sucesso.Should().BeTrue();
        }

        using (CorrecaoDoDocumento.Abrir(antigo.Id, null))
        {
            (await Atos(a).EmitirSemAtendimentoAsync(c.Paciente, new DocumentoInformado(TipoDeDocumentoClinico.Laudo, Texto: "Segunda correção."))).Sucesso.Should().BeFalse();
        }

        (await a.Banco().Set<DocumentoNaCentralDeDocumentos>().CountAsync()).Should().Be(2);
        (await Pro(a).CorrigirAsync(antigo.Id)).Should().BeNull("o cancelado não mostra Corrigir");
    }
}
