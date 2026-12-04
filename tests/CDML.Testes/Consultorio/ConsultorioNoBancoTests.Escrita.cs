using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Consultorio.Escrita;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Consultorio;

/// <summary>
/// A escrita no consultório (v111) no banco de verdade: os atalhos de texto são de cada profissional (únicos por profissional), a
/// busca no prontuário acha sem acento nas evoluções (inclusive a importada), nos adendos e nos documentos, só para quem pode ler
/// (a recepção com "Ver e imprimir evoluções" busca só nas evoluções; sem permissão, nada), e fica em "Quem leu o prontuário"; a
/// conferência antes de assinar fica na trilha sem conteúdo clínico.
/// </summary>
public partial class ConsultorioNoBancoTests
{
    private static IServicoDaEscrita Escrita(AmbienteComBanco a) => a.Servico<IServicoDaEscrita>();

    private static bool DaBusca(LeituraDoProntuario l) => l.Detalhe?.StartsWith("Busca no prontuário", StringComparison.Ordinal) == true;

    [FatoComBanco]
    public async Task Os_atalhos_de_texto_sao_de_cada_profissional_e_unicos_por_profissional()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        Dra(c);
        var criado = await Escrita(a).SalvarAtalhoAsync(null, "normal", "Exame físico sem alterações.");
        criado.Sucesso.Should().BeTrue(criado.Mensagem);
        (await Escrita(a).SalvarAtalhoAsync(null, ";NORMAL", "Outro texto.")).Campo.Should().Be("atalho", "o atalho é único por profissional, sem diferença de caixa");
        (await Escrita(a).SalvarAtalhoAsync(null, "dois nomes", " ")).Erros.Select(e => e.Campo).Should().Equal(["atalho", "texto"], "todos os erros de uma vez");
        (await Escrita(a).SalvarAtalhoAsync(null, ";chave", "Paciente {nome} bem.")).Campo.Should().Be("texto", "texto puro, sem chaves");
        (await Escrita(a).AtalhosAsync()).Select(x => (x.Atalho, x.Texto)).Should().Equal((";normal", "Exame físico sem alterações."));
        (await Escrita(a).AtalhosAsync("FISICO")).Should().ContainSingle("a busca acha no texto, sem acento nem caixa");
        (await Escrita(a).AtalhosAsync("xyz")).Should().BeEmpty();

        OutroDr(c);
        (await Escrita(a).AtalhosAsync()).Should().BeEmpty("o atalho é de quem criou");
        var doBruno = await Escrita(a).SalvarAtalhoAsync(null, ";normal", "Sem alterações ao exame.");
        doBruno.Sucesso.Should().BeTrue("o mesmo nome em outro profissional é outro atalho");
        (await Escrita(a).SalvarAtalhoAsync(criado.Valor, ";normal", "Tomado.")).Sucesso.Should().BeFalse("só quem criou edita");
        (await Escrita(a).ApagarAtalhoAsync(criado.Valor)).Sucesso.Should().BeFalse("só quem criou apaga");

        Recepcao(c);
        (await Escrita(a).AtalhosAsync()).Should().BeEmpty("quem não atende não tem atalho");
        (await Escrita(a).SalvarAtalhoAsync(null, ";recepcao", "Texto.")).Sucesso.Should().BeFalse();
        Gerente(c);
        (await Escrita(a).SalvarAtalhoAsync(null, ";gestao", "Texto.")).Sucesso.Should().BeFalse("o Gerente não é profissional: não tem atalho");

        Dra(c);
        (await Escrita(a).SalvarAtalhoAsync(criado.Valor, ";exame", "Exame físico normal.")).Sucesso.Should().BeTrue();
        (await Escrita(a).AtalhosAsync()).Select(x => x.Atalho).Should().Equal(";exame");
        (await Escrita(a).ApagarAtalhoAsync(criado.Valor)).Sucesso.Should().BeTrue();
        (await Escrita(a).AtalhosAsync()).Should().BeEmpty();
        (await a.Banco().Set<AtalhoDeTexto>().Select(x => x.ProfissionalId).ToListAsync()).Should().Equal([c.OutroProfissional], "sobrou só o do colega");
        var trilha = (await a.Banco().Set<RegistroDeAuditoria>().Select(r => new { r.Acao, r.Resumo }).ToListAsync())
            .Where(r => r.Acao.StartsWith("consultorio.atalho-de-texto", StringComparison.Ordinal)).Select(r => r.Resumo).ToList();
        trilha.Should().HaveCount(4).And.NotContain(r => r.Contains("alterações", StringComparison.Ordinal), "a trilha guarda o nome do atalho, nunca o texto");

        // O índice único do banco segura o clique duplo que passa pela conferência do serviço.
        var banco = a.Banco();
        banco.Add(AtalhoDeTexto.Criar(c.OutroProfissional, ";normal", "Repetido.", a.Relogio.Agora));
        await FluentActions.Awaiting(() => banco.SaveChangesAsync()).Should().ThrowAsync<Exception>("atalho repetido no mesmo profissional não entra");
    }

    /// <summary>Uma evolução importada (com selo), outra feita aqui com adendo, uma receita e um documento importado, todos com o termo.</summary>
    private static async Task<(Guid Importada, Guid Daqui)> ProntuarioComCefaleiaAsync(Cenario c)
    {
        var importada = await AtendidoAsync(c, 11, "Paciente com cefaléia há 3 dias. Nega febre.");
        var ag = await ChegouAsync(c, 15);
        Dra(c);
        var daqui = (await Atos(c.A).IniciarAsync(ag)).Valor;
        (await Atos(c.A).PrescreverAsync(daqui, ["Dipirona 500 mg — 1 comprimido de 6/6 h se CEFALEIA, por 3 dias"], null)).Sucesso.Should().BeTrue();
        (await Atos(c.A).FinalizarAsync(daqui, Evolucao("Retorno sem queixas novas."))).Sucesso.Should().BeTrue();
        (await Atos(c.A).AdicionarAdendoAsync(daqui, "Em tempo: refere cefaleia leve ao acordar.")).Sucesso.Should().BeTrue();

        var banco = c.A.Banco();
        var at = await banco.Set<AtendimentoClinico>().SingleAsync(x => x.Id == importada);
        banco.Entry(at).Property(nameof(AtendimentoClinico.ImportadoDe)).CurrentValue = "Amplimed";
        banco.Add(DocumentoImportado.Registrar(c.Paciente, null, null, TipoDeDocumentoImportado.Documento, c.A.Relogio.Agora.AddYears(-1), "Laudo antigo",
            "Relata Cefaleia crônica desde 2019.", "Dr. Caio Antigo", "Amplimed", c.A.Relogio.Agora));
        await banco.SaveChangesAsync();
        return (importada, daqui);
    }

    [FatoComBanco]
    public async Task A_busca_no_prontuario_acha_sem_acento_em_evolucoes_importadas_adendos_e_documentos_e_fica_em_quem_leu()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var (importada, daqui) = await ProntuarioComCefaleiaAsync(c);

        Dra(c);
        var busca = await Escrita(a).BuscarNoProntuarioAsync(c.Paciente, "  CEFALEIA ");
        busca.Sucesso.Should().BeTrue(busca.Mensagem);
        var r = busca.Valor!;
        (r.Termo, r.Total, r.TemMais, r.Limitado, r.SoEvolucoes).Should().Be(("CEFALEIA", 4, false, false, false));
        RegrasDaBuscaNoProntuario.Contagem(r).Should().Be("4 registros");
        r.Itens.Select(i => i.Em).Should().BeInDescendingOrder("do mais novo ao mais antigo");

        var daImportada = r.Itens.Single(i => i.Tipo == TipoDoAchado.Evolucao && i.Id == importada);
        (daImportada.Selo, daImportada.Titulo, daImportada.Antes, daImportada.Termo, daImportada.Profissional)
            .Should().Be(("Importado da Amplimed", "Evolução", "Paciente com ", "cefaléia", "Dra. Ana Exemplo"), "a importada entra com o selo e o termo como está escrito");
        var doAdendo = r.Itens.Single(i => i.Tipo == TipoDoAchado.Evolucao && i.Id == daqui);
        (doAdendo.Titulo, doAdendo.Termo, doAdendo.Selo).Should().Be(("Adendo à evolução", "cefaleia", null));
        var receita = r.Itens.Single(i => i.Tipo == TipoDoAchado.Documento);
        (receita.TipoNaCentral, receita.AtendimentoId, receita.Termo, receita.Cancelado).Should().Be((TipoNaCentral.Receita, daqui, "CEFALEIA", false));
        receita.OrigemId.Should().Be((await a.Banco().Set<Prescricao>().SingleAsync()).Id, "o salto leva à receita");
        var deFora = r.Itens.Single(i => i.Tipo == TipoDoAchado.DocumentoImportado);
        (deFora.Titulo, deFora.Selo, deFora.Profissional, deFora.Termo).Should().Be(("Laudo antigo", "Importado da Amplimed", "Dr. Caio Antigo", "Cefaleia"));

        (await Escrita(a).BuscarNoProntuarioAsync(c.Paciente, "ce")).Campo.Should().Be("termo", "termo curto não busca");
        (await Escrita(a).BuscarNoProntuarioAsync(c.Paciente, "palavra-que-nao-existe")).Valor!.Total.Should().Be(0);
        (await Escrita(a).BuscarNoProntuarioAsync(Guid.NewGuid(), "cefaleia")).Sucesso.Should().BeFalse("paciente que não existe");

        OutroDr(c);
        (await Escrita(a).BuscarNoProntuarioAsync(c.Paciente, "cefaleia")).Valor!.Total.Should().Be(4, "outro profissional ligado lê o prontuário, como no histórico");

        var leituras = (await a.Banco().Set<LeituraDoProntuario>().Where(l => l.PacienteId == c.Paciente).ToListAsync()).Where(DaBusca).ToList();
        leituras.Should().HaveCount(3, "cada busca que mostrou o prontuário fica em Quem leu (a do termo curto e a do paciente inexistente, não)");
        leituras.Should().OnlyContain(l => l.Onde == OndeFoiLido.Historico).And.NotContain(l => l.Detalhe!.Contains("cefal", StringComparison.OrdinalIgnoreCase), "o termo pode ser clínico: não vai para o registro");
        leituras.Select(l => l.Detalhe).Should().Contain("Busca no prontuário: 4 registros").And.Contain("Busca no prontuário: nenhum registro");
        leituras.Select(l => l.UsuarioId).Should().Contain([c.Usuario, c.OutroUsuario]);
    }

    [FatoComBanco]
    public async Task Sem_permissao_a_busca_no_prontuario_nao_abre_e_a_recepcao_com_evolucoes_busca_so_nas_evolucoes()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        await ProntuarioComCefaleiaAsync(c);

        Recepcao(c);
        var semPermissao = await Escrita(a).BuscarNoProntuarioAsync(c.Paciente, "cefaleia");
        (semPermissao.Sucesso, semPermissao.Valor).Should().Be((false, null), "a recepção não lê conteúdo clínico");
        Gerente(c);
        (await Escrita(a).BuscarNoProntuarioAsync(c.Paciente, "cefaleia")).Sucesso.Should().BeFalse("o Gerente tem a permissão, mas não é profissional ligado: não lê o prontuário");
        (await a.Banco().Set<LeituraDoProntuario>().ToListAsync()).Where(DaBusca).Should().BeEmpty("quem não leu não entra em Quem leu");

        var recepcionista = Guid.NewGuid();
        a.Usuario.Entrar("Joana Recepção", [.. DaRecepcao, PermissoesDoConsultorio.VerEImprimirEvolucoes], recepcionista);
        var soEvolucoes = await Escrita(a).BuscarNoProntuarioAsync(c.Paciente, "cefaleia");
        soEvolucoes.Sucesso.Should().BeTrue(soEvolucoes.Mensagem);
        (soEvolucoes.Valor!.Total, soEvolucoes.Valor.SoEvolucoes).Should().Be((2, true), "as duas evoluções; a receita e o documento importado ficam de fora");
        soEvolucoes.Valor.Itens.Should().OnlyContain(i => i.Tipo == TipoDoAchado.Evolucao);
        var leitura = await a.Banco().Set<LeituraDoProntuario>().SingleAsync(l => l.UsuarioId == recepcionista);
        (leitura.Onde, leitura.Detalhe).Should().Be((OndeFoiLido.Evolucoes, "Busca no prontuário: 2 registros"));
    }

    [FatoComBanco]
    public async Task A_conferencia_antes_de_assinar_fica_na_trilha_com_o_que_foi_dispensado_e_sem_conteudo_clinico()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        var ag = await ChegouAsync(c, 14);
        Dra(c);
        var id = (await Atos(a).IniciarAsync(ag)).Valor;
        var feita = new ConferenciaFeita(id, c.Paciente, "evolução", [RegraDaConferencia.LadoContraditorio, RegraDaConferencia.MedidaSemUnidade, RegraDaConferencia.ModeloSemPreencher],
            [RegraDaConferencia.LadoContraditorio], [RegraDaConferencia.MedidaSemUnidade, RegraDaConferencia.ModeloSemPreencher]);
        (await Escrita(a).RegistrarConferenciaAsync(feita)).Sucesso.Should().BeTrue();
        (await Escrita(a).RegistrarConferenciaAsync(new ConferenciaFeita(null, c.Paciente, "laudo", [], [], []))).Sucesso.Should().BeTrue();

        var trilha = await a.Banco().Set<RegistroDeAuditoria>().Where(r => r.Acao == "consultorio.conferencia-antes-de-assinar").OrderBy(r => r.Id).ToListAsync();
        trilha.Select(r => (r.Entidade, r.EntidadeId)).Should().Equal((nameof(AtendimentoClinico), (Guid?)id), ("Paciente", (Guid?)c.Paciente));
        trilha[0].Resumo.Should().Be("Conferência antes de assinar (evolução): 3 avisos (lado, medida sem unidade, modelo sem preencher); "
            + "dispensados com \"Está certo\": lado; seguiu com aviso em aberto: medida sem unidade, modelo sem preencher");
        trilha[1].Resumo.Should().Be("Conferência antes de assinar (laudo): rodou, sem avisos");

        OutroDr(c);
        (await Escrita(a).RegistrarConferenciaAsync(feita)).Sucesso.Should().BeFalse("o atendimento é de outro profissional");
        Recepcao(c);
        (await Escrita(a).RegistrarConferenciaAsync(feita)).Sucesso.Should().BeFalse("a recepção não assina nada");
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(r => r.Acao == "consultorio.conferencia-antes-de-assinar")).Should().Be(2);
    }

    [FatoComBanco]
    public async Task A_recepcao_nao_acha_pela_busca_o_que_so_esta_na_anamnese_e_so_o_profissional_ligado_tem_atalhos()
    {
        var c = await CenarioAsync();
        await using var a = c.A;
        await ProntuarioComCefaleiaAsync(c);

        // "febre medida" só está na anamnese das evoluções deste paciente.
        Dra(c);
        var lido = await Escrita(a).BuscarNoProntuarioAsync(c.Paciente, "febre medida");
        lido.Sucesso.Should().BeTrue(lido.Mensagem);
        lido.Valor!.Total.Should().BePositive("quem lê o prontuário acha na anamnese");
        lido.Valor.Itens.Select(i => i.Titulo).Distinct().Should().Equal("Anamnese");
        (await Escrita(a).TemAtalhosAsync()).Should().BeTrue("a profissional ligada tem atalhos");
        Gerente(c);
        (await Escrita(a).TemAtalhosAsync()).Should().BeFalse("o Gerente não é profissional ligado: a aba Atalhos não aparece");

        a.Usuario.Entrar("Joana Recepção", [.. DaRecepcao, PermissoesDoConsultorio.VerEImprimirEvolucoes], Guid.NewGuid());
        (await Escrita(a).TemAtalhosAsync()).Should().BeFalse();
        var r = await Escrita(a).BuscarNoProntuarioAsync(c.Paciente, "febre medida");
        r.Sucesso.Should().BeTrue(r.Mensagem);
        (r.Valor!.Total, r.Valor.Itens.Count).Should().Be((0, 0), "a recepção não vê a anamnese na lista de evoluções: a busca não a mostra");
    }
}
