using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Consultorio.v8;

/// <summary>
/// v118 (dono): a aba Consultório › Documentos › Documentos emitidos sobre o motor e um PostgreSQL de verdade (dados fictícios). Quem
/// vê o quê, a busca sem acento, a folha com o carimbo de quem assina e "Quem leu o prontuário" para abrir e imprimir.
/// </summary>
public partial class DocumentosNoBancoTests
{
    private static ConsultasDosEmitidos Emitidos(AmbienteComBanco a) => new(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio);

    private static FiltroDeEmitidos HojeEOntem(string? paciente = null, TipoNaCentral? tipo = null, Guid? profissional = null) =>
        new(Hoje.AddDays(-1), Hoje, tipo, profissional, paciente);

    /// <summary>A Dra. Ana emite um laudo e uma receita de controle especial; o Dr. Bruno, um encaminhamento, para a mesma paciente.</summary>
    private static async Task<(Guid Laudo, Guid Controlada, Guid Encaminhamento)> TresDocumentosAsync(Cenario c)
    {
        var daDra = await AtendimentoAsync(c, 14);
        var laudo = await Atos(c.A).EmitirAsync(daDra, new DocumentoInformado(TipoDeDocumentoClinico.Laudo, Texto: "Ultrassonografia de abdome total sem alterações."));
        laudo.Sucesso.Should().BeTrue(laudo.Mensagem);
        var rce = await Atos(c.A).EmitirAsync(daDra, new DocumentoInformado(TipoDeDocumentoClinico.ReceitaDeControleEspecial,
            Itens: ["Sertralina 50 mg, 30 (trinta) comprimidos. Tomar 1 pela manhã."]));
        rce.Sucesso.Should().BeTrue(rce.Mensagem);

        Recepcao(c);
        var marcado = await c.A.Servico<CDML.Aplicacao.Recepcao.IServicoDaAgenda>().MarcarAsync(new CDML.Aplicacao.Recepcao.DadosDoAgendamento(c.Paciente, c.Outro, Hoje,
            new TimeOnly(15, 0), CDML.Dominio.Recepcao.TipoDeAgendamento.Consulta, null));
        marcado.Sucesso.Should().BeTrue(marcado.Mensagem);
        (await c.A.Servico<CDML.Aplicacao.Recepcao.IServicoDoAtendimento>().RegistrarChegadaAsync(marcado.Valor!.AgendamentoId,
            new CDML.Aplicacao.Recepcao.ConferenciaDaChegada("(11) 90000-0002", null, null))).Sucesso.Should().BeTrue();
        Colega(c);
        var doColega = await Nucleo(c.A).IniciarAsync(marcado.Valor.AgendamentoId);
        doColega.Sucesso.Should().BeTrue(doColega.Mensagem);
        var enc = await Atos(c.A).EmitirAsync(doColega.Valor, new DocumentoInformado(TipoDeDocumentoClinico.Encaminhamento, Texto: "Avaliação ortopédica do joelho.",
            Especialidade: "Ortopedia"));
        enc.Sucesso.Should().BeTrue(enc.Mensagem);

        var central = c.A.Banco().Set<DocumentoNaCentralDeDocumentos>();
        return ((await central.SingleAsync(d => d.OrigemId == laudo.Valor!.Id)).Id, (await central.SingleAsync(d => d.OrigemId == rce.Valor!.Id)).Id,
            (await central.SingleAsync(d => d.OrigemId == enc.Valor!.Id)).Id);
    }

    [FatoComBanco]
    public async Task V118_a_recepcao_com_a_permissao_ve_todos_abre_e_imprime_e_fica_em_quem_leu_o_prontuario()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var (laudo, controlada, encaminhamento) = await TresDocumentosAsync(c);

        var recepcionista = Guid.NewGuid();
        a.Usuario.Entrar("Joana Recepção", [.. DaRecepcao, PermissoesDoConsultorio.VerEImprimirDocumentos], recepcionista);
        var tela = await Emitidos(a).EmitidosAsync(HojeEOntem());
        tela.VeTodos.Should().BeTrue();
        tela.Pagina.Total.Should().Be(3, "a recepção vê os documentos de todos os profissionais");
        tela.Pagina.Itens.Select(l => l.Id).Should().BeEquivalentTo([laudo, controlada, encaminhamento]);
        tela.Pagina.Itens.Should().BeInDescendingOrder(l => l.EmitidoEm);
        tela.Profissionais.Select(p => p.Rotulo).Should().Contain(["Dra. Ana Exemplo", "Dr. Bruno Exemplo"]);
        tela.Pagina.Itens.Single(l => l.Id == controlada).Imprime.Should().BeFalse("a receita de controle especial só imprime quem lê o prontuário");
        tela.Pagina.Itens.Where(l => l.Id != controlada).Should().OnlyContain(l => l.Imprime && l.Situacao == SituacaoNaCentral.Valido);

        // A busca pelo nome ignora acento e caixa; o filtro de tipo e o de profissional também valem.
        (await Emitidos(a).EmitidosAsync(HojeEOntem("livia prado"))).Pagina.Total.Should().Be(3);
        (await Emitidos(a).EmitidosAsync(HojeEOntem("Outra Pessoa"))).Pagina.Total.Should().Be(0);
        (await Emitidos(a).EmitidosAsync(HojeEOntem(tipo: TipoNaCentral.Laudo))).Pagina.Itens.Should().ContainSingle().Which.Id.Should().Be(laudo);
        (await Emitidos(a).EmitidosAsync(HojeEOntem(profissional: c.Outro))).Pagina.Itens.Should().ContainSingle().Which.Id.Should().Be(encaminhamento);
        (await Emitidos(a).EmitidosAsync(new FiltroDeEmitidos(Hoje.AddDays(-10), Hoje.AddDays(-2)))).Pagina.Total.Should().Be(0, "o período vale pela data da clínica");

        var folha = await Emitidos(a).FolhaAsync(laudo);
        folha.Should().NotBeNull();
        folha!.Corpo.Should().Contain("Ultrassonografia de abdome total sem alterações.");
        folha.Corpo.Should().NotContain("Paciente:", "o cabeçalho do conteúdo congelado não se repete no corpo da folha");
        (folha.AssinanteId, folha.Profissional, folha.Registro).Should().Be((c.Profissional, "Dra. Ana Exemplo", "CRM 112233/SP"));
        folha.Data.Should().Be(Hoje);
        (await Emitidos(a).RegistrarImpressaoAsync(laudo)).Should().BeTrue();
        (await Emitidos(a).RegistrarImpressaoAsync(controlada)).Should().BeFalse("a 2ª via de controlada não sai pela recepção");

        var leituras = await a.Banco().Set<LeituraDoProntuario>().Where(l => l.UsuarioId == recepcionista).ToListAsync();
        leituras.Should().HaveCount(2, "abrir e imprimir ficam em Quem leu o prontuário, com quem");
        leituras.Should().OnlyContain(l => l.Onde == OndeFoiLido.Documento && l.PacienteId == c.Paciente);
    }

    [FatoComBanco]
    public async Task V118_o_profissional_ve_so_os_que_assina_e_sem_a_permissao_a_recepcao_nao_ve_nada()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var (laudo, controlada, encaminhamento) = await TresDocumentosAsync(c);

        Dra(c);
        var daDra = await Emitidos(a).EmitidosAsync(HojeEOntem());
        daDra.VeTodos.Should().BeFalse();
        daDra.Profissionais.Should().BeEmpty();
        daDra.Pagina.Itens.Select(l => l.Id).Should().BeEquivalentTo([laudo, controlada]);
        daDra.Pagina.Itens.Single(l => l.Id == controlada).Imprime.Should().BeTrue("quem lê o prontuário imprime a controlada (2 vias)");
        (await Emitidos(a).EmitidosAsync(HojeEOntem(profissional: c.Outro))).Pagina.Total.Should().Be(2, "o filtro de profissional não abre os dos outros");
        (await Emitidos(a).FolhaAsync(encaminhamento)).Should().BeNull("o documento do colega não abre para ela");

        // Prova negativa: a recepção sem "ver e imprimir documentos emitidos" não lista, não abre e não registra impressão.
        var semPermissao = Guid.NewGuid();
        a.Usuario.Entrar("Joana Recepção", DaRecepcao, semPermissao);
        (await Emitidos(a).EmitidosAsync(HojeEOntem())).Pagina.Total.Should().Be(0);
        (await Emitidos(a).FolhaAsync(laudo)).Should().BeNull();
        (await Emitidos(a).RegistrarImpressaoAsync(laudo)).Should().BeFalse();
        (await a.Banco().Set<LeituraDoProntuario>().CountAsync(l => l.UsuarioId == semPermissao)).Should().Be(0);
    }

    [FatoComBanco]
    public async Task V118_documento_cancelado_aparece_como_cancelado_e_nao_imprime()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var (laudo, _, _) = await TresDocumentosAsync(c);
        Dra(c);
        (await new ServicoDoClinico(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio).CancelarDocumentoAsync(laudo, "Emitido no paciente errado")).Sucesso.Should().BeTrue();

        a.Usuario.Entrar("Joana Recepção", [.. DaRecepcao, PermissoesDoConsultorio.VerEImprimirDocumentos], Guid.NewGuid());
        var linha = (await Emitidos(a).EmitidosAsync(HojeEOntem())).Pagina.Itens.Single(l => l.Id == laudo);
        (linha.Situacao, linha.Imprime).Should().Be((SituacaoNaCentral.Cancelado, false));
        (await Emitidos(a).FolhaAsync(laudo))!.Imprime.Should().BeFalse();
        (await Emitidos(a).RegistrarImpressaoAsync(laudo)).Should().BeFalse();
    }

    [Fact]
    public void V118_o_corpo_da_folha_sai_do_conteudo_congelado_sem_o_cabecalho_nem_quem_assina()
    {
        var conteudo = CentralDeDocumentos.Conteudo("Laudo", "Lívia Exemplo Prado", Hoje, ["Primeira linha.", "Segunda linha."], "Dra. Ana Exemplo", "Nº LD-1");
        var corpo = CentralDeDocumentos.Corpo(conteudo);
        corpo.Should().Contain("Primeira linha.").And.Contain("Segunda linha.");
        corpo.Should().NotContain("Paciente:").And.NotContain("Dra. Ana Exemplo").And.NotContain("Nº LD-1");
        CentralDeDocumentos.Corpo("Só uma linha").Should().Be("Só uma linha", "conteúdo sem blocos sai inteiro");
    }

    [FatoComBanco]
    public async Task V118_periodo_acima_do_limite_e_recusado_com_a_frase()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        a.Usuario.Entrar("Joana Recepção", [.. DaRecepcao, PermissoesDoConsultorio.VerEImprimirDocumentos], Guid.NewGuid());
        var longo = () => Emitidos(a).EmitidosAsync(new FiltroDeEmitidos(Hoje.AddDays(-(ConsultasDosEmitidos.PeriodoMaximoEmDias + 1)), Hoje));
        await longo.Should().ThrowAsync<RegraVioladaException>();
    }
}
