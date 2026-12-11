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

    /// <summary>Um laudo emitido DENTRO do atendimento das 14h (o caminho do atendimento, EmitirAsync(atendimento)).</summary>
    private static async Task<(Guid Atendimento, DocumentoNaCentralDeDocumentos Laudo)> LaudoDoAtendimentoAsync(Cenario c)
    {
        var atendimento = await AtendimentoAsync(c, 14);
        var laudo = await Atos(c.A).EmitirAsync(atendimento, new DocumentoInformado(TipoDeDocumentoClinico.Laudo, Texto: "Rim direito sem alterações."));
        laudo.Sucesso.Should().BeTrue(laudo.Mensagem);
        return (atendimento, await c.A.Banco().Set<DocumentoNaCentralDeDocumentos>().AsNoTracking().SingleAsync(d => d.OrigemId == laudo.Valor!.Id));
    }

    [FatoComBanco]
    public async Task Corrigir_na_lista_do_atendimento_so_o_valido_corrige_e_o_antigo_aparece_cancelado_com_o_numero_do_novo()
    {
        // Revisão da Qualidade (v119): a lista do atendimento mostrava "Corrigir" nos dois (o antigo, já cancelado, dava erro ao clicar).
        var c = await CenarioAsync();
        await using var a = c.A;
        var (atendimento, antigo) = await LaudoDoAtendimentoAsync(c);

        using (CorrecaoDoDocumento.Abrir(antigo.Id, null))
        {
            var feito = await Atos(a).EmitirAsync(atendimento, new DocumentoInformado(TipoDeDocumentoClinico.Laudo, Texto: "Rim direito sem alterações. Bexiga normal."));
            feito.Sucesso.Should().BeTrue(feito.Mensagem);
        }

        var novo = await a.Banco().Set<DocumentoNaCentralDeDocumentos>().AsNoTracking().SingleAsync(d => d.Id != antigo.Id);
        var lista = (await Leituras(a).ExtrasAsync(atendimento))!.Documentos;
        lista.Should().HaveCount(2, "o cancelado continua na lista do atendimento, marcado");
        lista.Where(d => d.Corrige).Should().ContainSingle("só o documento válido corrige").Which.Id.Should().Be(novo.OrigemId);
        lista.Single(d => d.Id == antigo.OrigemId).Should().Match<DocumentoClinicoNaTela>(d => d.Cancelado && !d.Corrige && d.SubstituidoPorNumero == novo.Numero);
        lista.Single(d => d.Id == novo.OrigemId).Cancelado.Should().BeFalse();

        Colega(c);
        (await Leituras(a).ExtrasAsync(atendimento))!.Documentos.Should().NotContain(d => d.Corrige, "o colega não corrige o que a Dra. Ana assinou");
    }

    [FatoComBanco]
    public async Task Corrigir_um_laudo_do_atendimento_herda_o_atendimento_e_segue_nele()
    {
        // Revisão da Qualidade (v119): pela Central ou por Documentos emitidos, o novo saía sem atendimento e sumia do atendimento.
        var c = await CenarioAsync();
        await using var a = c.A;
        var (atendimento, antigo) = await LaudoDoAtendimentoAsync(c);

        var rascunho = (await Pro(a).CorrigirAsync(antigo.Id))!;
        rascunho.AtendimentoId.Should().Be(atendimento, "o novo sai pelo mesmo caminho do original: o atendimento");

        // O que a tela faz com o rascunho: emite no atendimento sob a correção; o novo fica no atendimento e o antigo, cancelado.
        using (CorrecaoDoDocumento.Abrir(rascunho.CorrigeId!.Value, null))
        {
            (await Atos(a).EmitirAsync(rascunho.AtendimentoId!.Value, new DocumentoInformado(TipoDeDocumentoClinico.Laudo, Texto: "Corrigido."))).Sucesso.Should().BeTrue();
        }

        var novo = await a.Banco().Set<DocumentoNaCentralDeDocumentos>().AsNoTracking().SingleAsync(d => d.Id != antigo.Id);
        (novo.AtendimentoId, novo.CorrigeId).Should().Be(((Guid?)atendimento, (Guid?)antigo.Id));
        (await Leituras(a).ExtrasAsync(atendimento))!.Documentos.Should().Contain(d => d.Id == novo.OrigemId);

        // Em nome não vale no atendimento: só quem atendeu escreve nele, então o Master não abre a correção.
        Master(c);
        (await Pro(a).CorrigirAsync(novo.Id)).Should().BeNull("o documento do atendimento sai de novo pelo atendimento, que é da Dra. Ana");
    }
}
