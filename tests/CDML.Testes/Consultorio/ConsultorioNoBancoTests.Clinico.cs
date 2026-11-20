using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Consultorio.Portas;
using CDML.Aplicacao.Financeiro.Dados;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Testes.Financeiro.Apoio;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace CDML.Testes.Consultorio;

/// <summary>
/// O núcleo clínico no PostgreSQL (dados fictícios): alergias e problemas com o alerta na receita, a central de documentos
/// (número por ano, código, 2ª via congelada, cancelamento e conferência) e o registro de quem leu o prontuário.
/// </summary>
public partial class ConsultorioNoBancoTests
{
    private static ServicoDoClinico Clinico(AmbienteComBanco a) => new(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio);

    private static ConsultasDoClinico LeiturasDoClinico(AmbienteComBanco a) =>
        new(a.Servico<IDadosDoFinanceiro>(), a.Usuario, a.Relogio, new CatalogoDeMedicamentosInicial());

    private static async Task<(Cenario C, Guid Atendimento)> EmAtendimentoAsync()
    {
        var c = await CenarioAsync();
        var ag = await ChegouAsync(c, 14);
        Dra(c);
        var id = (await Atos(c.A).IniciarAsync(ag)).Valor;
        return (c, id);
    }

    [FatoComBanco]
    public async Task Alergia_ativa_pede_confirmacao_na_receita_e_resolvida_ou_por_engano_sai_do_alerta()
    {
        var (c, id) = await EmAtendimentoAsync();
        await using var a = c.A;
        var dipirona = await Clinico(a).AdicionarProblemaAsync(c.Paciente, new AlergiaOuProblemaInformado(TipoDeProblema.Alergia, "Dipirona", GravidadeDaAlergia.Grave));
        dipirona.Sucesso.Should().BeTrue(dipirona.Mensagem);
        (await Clinico(a).AdicionarProblemaAsync(c.Paciente, new AlergiaOuProblemaInformado(TipoDeProblema.Problema, "Hipertensão arterial"))).Sucesso.Should().BeTrue();
        (await Clinico(a).AdicionarProblemaAsync(c.Paciente, new AlergiaOuProblemaInformado(TipoDeProblema.Problema, "Asma", GravidadeDaAlergia.Leve))).Campo.Should().Be("gravidade");

        var alertas = await LeiturasDoClinico(a).AlertasDeAlergiaAsync(c.Paciente, ["Paracetamol 750 mg", "DIPIRONA 500 mg — 6/6 h se dor"]);
        alertas.Should().ContainSingle().Which.Should().Be(new AlertaDeAlergia(1, "DIPIRONA 500 mg — 6/6 h se dor", dipirona.Valor, "Dipirona", GravidadeDaAlergia.Grave));

        // A receita com o item que bate pede confirmação (não bloqueia): sem ela, volta a frase no campo "alergia" e nada é gravado.
        var semConfirmar = await Atos(a).PrescreverAsync(id, ["Dipirona 500 mg — 6/6 h se dor"], null);
        (semConfirmar.Sucesso, semConfirmar.Campo).Should().Be((false, "alergia"));
        semConfirmar.Mensagem.Should().Contain("Dipirona").And.Contain("confirme");
        (await a.Banco().Set<Prescricao>().CountAsync()).Should().Be(0);
        var confirmada = await Atos(a).PrescreverAsync(id, ["Dipirona 500 mg — 6/6 h se dor"], null, confirmouAlergia: true);
        confirmada.Sucesso.Should().BeTrue(confirmada.Mensagem);
        (await a.Banco().Set<RegistroDeAuditoria>().CountAsync(r => r.Acao == "consultorio.alerta-de-alergia")).Should().Be(1, "o alerta confirmado fica na trilha");

        // Registrado por engano pede motivo e sai do alerta, sem apagar.
        (await Clinico(a).MarcarEnganoAsync(dipirona.Valor, " ")).Campo.Should().Be("motivo");
        (await Clinico(a).MarcarEnganoAsync(dipirona.Valor, "Era de outro paciente")).Sucesso.Should().BeTrue();
        (await LeiturasDoClinico(a).AlertasDeAlergiaAsync(c.Paciente, ["Dipirona 500 mg"])).Should().BeEmpty();
        (await Atos(a).PrescreverAsync(id, ["Dipirona 500 mg"], null)).Sucesso.Should().BeTrue();
        var lista = await LeiturasDoClinico(a).ProblemasAsync(c.Paciente);
        lista.Should().HaveCount(2);
        lista.Single(p => p.Tipo == TipoDeProblema.Alergia).Should().Match<AlergiaOuProblemaNaTela>(p =>
            p.Situacao == SituacaoDoProblema.RegistradoPorEngano && p.MotivoDoEngano == "Era de outro paciente" && p.AlteradoPor == "Dra. Ana Exemplo");

        // O resumo do histórico lê as alergias ATIVAS da lista (a por engano já não aparece).
        (await Clinico(a).AdicionarProblemaAsync(c.Paciente, new AlergiaOuProblemaInformado(TipoDeProblema.Alergia, "Amoxicilina"))).Sucesso.Should().BeTrue();
        (await Leituras(a).HistoricoAsync(c.Paciente))!.Resumo!.Alergias.Should().Be("Amoxicilina");

        // A recepção não lê a lista nem recebe o alerta.
        Recepcao(c);
        (await LeiturasDoClinico(a).ProblemasAsync(c.Paciente)).Should().BeEmpty();
        (await Clinico(a).AdicionarProblemaAsync(c.Paciente, new AlergiaOuProblemaInformado(TipoDeProblema.Alergia, "Látex"))).Sucesso.Should().BeFalse();
    }

    [FatoComBanco]
    public async Task Todo_documento_entra_na_central_com_numero_do_ano_codigo_segunda_via_congelada_e_cancelamento()
    {
        var (c, id) = await EmAtendimentoAsync();
        await using var a = c.A;
        (await Atos(a).PrescreverAsync(id, ["Paracetamol 750 mg — 6/6 h se febre"], "Hidratação.")).Sucesso.Should().BeTrue();
        (await Atos(a).EmitirAtestadoAsync(id, new AtestadoInformado(2, null, false, null))).Sucesso.Should().BeTrue();
        (await Atos(a).PedirExameAsync(id, new PedidoDeExameInformado(null, "Hemograma completo", null))).Sucesso.Should().BeTrue();

        var docs = await LeiturasDoClinico(a).DocumentosAsync(c.Paciente);
        docs.Select(d => d.Numero).Should().BeEquivalentTo(["2026/0001", "2026/0002", "2026/0003"], "um número por documento, sequencial no ano");
        docs.Select(d => d.Codigo).Should().OnlyHaveUniqueItems().And.OnlyContain(x => DocumentoNaCentralDeDocumentos.CodigoLimpo(x) == x);
        var receita = docs.Single(d => d.Tipo == TipoNaCentral.Receita);

        // 2ª via: o conteúdo guardado na emissão, mesmo que a receita mude depois de outro jeito (aqui: a via conta e diz que é 2ª).
        var via = await Clinico(a).SegundaViaAsync(receita.Id);
        via.Sucesso.Should().BeTrue(via.Mensagem);
        via.Valor!.Conteudo.Should().Contain("1. Paracetamol 750 mg — 6/6 h se febre").And.Contain("Orientações: Hidratação.").And.Contain("2ª via");
        via.Valor.Documento.SegundasVias.Should().Be(1);

        // A conferência aberta: com ou sem traço, minúsculas; sem conteúdo clínico, com as iniciais do paciente.
        var conferida = await LeiturasDoClinico(a).ConferirAsync(receita.Codigo.Replace("-", string.Empty, StringComparison.Ordinal).ToLowerInvariant());
        conferida.Should().Be(new ConferenciaDoDocumento(TipoNaCentral.Receita, "Receita", "2026/0001", Hoje, "Dra. Ana Exemplo", "L. E. P.", SituacaoNaCentral.Valido, null));
        (await LeiturasDoClinico(a).ConferirAsync("ZZZZ-ZZZZ")).Should().BeNull();

        // Cancelar pede motivo; cancelado continua conferível como cancelado e não tem 2ª via. Outro profissional não cancela.
        OutroDr(c);
        (await Clinico(a).CancelarDocumentoAsync(receita.Id, "Não é meu")).Mensagem.Should().Contain("Só quem emitiu");
        Dra(c);
        (await Clinico(a).CancelarDocumentoAsync(receita.Id, null)).Campo.Should().Be("motivo");
        (await Clinico(a).CancelarDocumentoAsync(receita.Id, "Dose errada, refeita")).Sucesso.Should().BeTrue();
        (await LeiturasDoClinico(a).ConferirAsync(receita.Codigo))!.Situacao.Should().Be(SituacaoNaCentral.Cancelado);
        (await Clinico(a).SegundaViaAsync(receita.Id)).Mensagem.Should().Contain("cancelado");
        (await Clinico(a).CancelarDocumentoAsync(receita.Id, "de novo")).Mensagem.Should().Be("Este documento já foi cancelado.");
    }

    [FatoComBanco]
    public async Task A_copia_do_prontuario_traz_a_evolucao_inteira_e_os_documentos_e_fica_registrada()
    {
        var (c, id) = await EmAtendimentoAsync();
        await using var a = c.A;
        var texto = string.Concat(Enumerable.Repeat("Evolução longa para a cópia não cortar o texto. ", 12)).Trim();
        (await Atos(a).PrescreverAsync(id, ["Paracetamol 750 mg — 6/6 h se dor"], "Repouso.")).Sucesso.Should().BeTrue();
        (await Atos(a).FinalizarAsync(id, Evolucao(texto))).Sucesso.Should().BeTrue();

        var r = await Clinico(a).CopiaDoProntuarioAsync(c.Paciente);
        r.Sucesso.Should().BeTrue(r.Mensagem);
        var copia = r.Valor!;
        copia.Paciente.Should().Be("Lívia Exemplo Prado");
        var at = copia.Atendimentos.Should().ContainSingle().Subject;
        at.Evolucao.Should().Be(texto, "a cópia leva a evolução inteira, não o trecho do histórico");
        (at.Queixa, at.Cid, at.Profissional, at.Finalizado).Should().Be(("Dor de garganta", "J02.9", "Dra. Ana Exemplo", true));
        at.Sinais.Should().Be("PA 120/80 mmHg · FC 76 bpm · T 37,4 °C · Sat 98% · 62,5 kg · 165 cm");
        copia.Documentos.Should().ContainSingle(d => d.Tipo == "Receita").Which.Descricao.Should().Be("Paracetamol 750 mg — 6/6 h se dor. Orientações: Repouso.");

        // LGPD: gerar a cópia é leitura do prontuário e fica na trilha, sem conteúdo clínico.
        (await a.Banco().Set<LeituraDoProntuario>().CountAsync(l => l.Onde == OndeFoiLido.CopiaDoProntuario && l.PacienteId == c.Paciente)).Should().Be(1);
        var trilha = await a.Banco().Set<RegistroDeAuditoria>().SingleAsync(x => x.Acao == "consultorio.copia-do-prontuario");
        trilha.Resumo.Should().NotContain("garganta", "a trilha diz o que foi feito, não o que foi escrito");

        // Quem não lê o prontuário não gera a cópia.
        Recepcao(c);
        (await Clinico(a).CopiaDoProntuarioAsync(c.Paciente)).Sucesso.Should().BeFalse();
    }

    [FatoComBanco]
    public async Task Atender_com_outro_paciente_em_atendimento_recusa_dizendo_quem_finalizar()
    {
        // B22: antes, o segundo "Atender" não fazia nada e não dizia nada.
        var c = await CenarioAsync();
        await using var a = c.A;
        var primeiro = await ChegouAsync(c, 14);
        var segundo = await ChegouAsync(c, 15);
        Dra(c);
        var aberto = await Atos(a).IniciarAsync(primeiro);
        aberto.Sucesso.Should().BeTrue(aberto.Mensagem);

        var recusa = await Atos(a).IniciarAsync(segundo);
        (recusa.Sucesso, recusa.Campo, recusa.Mensagem).Should().Be((false, "atendimento", "Finalize o atendimento de Lívia Exemplo Prado antes."));

        (await Atos(a).FinalizarAsync(aberto.Valor, Evolucao())).Sucesso.Should().BeTrue();
        (await Atos(a).IniciarAsync(segundo)).Sucesso.Should().BeTrue("finalizado o primeiro, o segundo abre");
    }

    [FatoComBanco]
    public async Task Quem_leu_o_prontuario_fica_registrado_e_so_a_gestao_le_o_registro()
    {
        var (c, id) = await EmAtendimentoAsync();
        await using var a = c.A;
        (await Atos(a).FinalizarAsync(id, Evolucao())).Sucesso.Should().BeTrue();
        await Leituras(a).AtendimentoAsync(id);
        await Leituras(a).HistoricoAsync(c.Paciente);
        await LeiturasDoClinico(a).ProblemasAsync(c.Paciente);

        // A recepção vê o histórico administrativo: isso não é leitura do prontuário.
        Recepcao(c);
        await Leituras(a).HistoricoAsync(c.Paciente);

        var filtro = new FiltroDeLeituras(Hoje, Hoje, PacienteId: c.Paciente);
        var semPermissao = () => LeiturasDoClinico(a).LeiturasAsync(filtro);
        await semPermissao.Should().ThrowAsync<UnauthorizedAccessException>();

        a.Usuario.Entrar("Gestora Exemplo", [PermissoesDoConsultorio.VerLeiturasDoProntuario], Guid.NewGuid());
        var leituras = await LeiturasDoClinico(a).LeiturasAsync(filtro);
        leituras.Select(l => l.Onde).Should().BeEquivalentTo([OndeFoiLido.Atendimento, OndeFoiLido.Historico, OndeFoiLido.AlergiasEProblemas]);
        leituras.Should().OnlyContain(l => l.Usuario == "Dra. Ana Exemplo" && l.UsuarioId == c.Usuario && l.Paciente == "Lívia Exemplo Prado" && l.Quando == a.Relogio.Agora);
        (await LeiturasDoClinico(a).LeiturasAsync(new FiltroDeLeituras(Hoje, Hoje, UsuarioId: c.OutroUsuario))).Should().BeEmpty();
        var longo = () => LeiturasDoClinico(a).LeiturasAsync(new FiltroDeLeituras(Hoje.AddDays(-200), Hoje));
        await longo.Should().ThrowAsync<RegraVioladaException>().Where(e => e.Campo == "periodo");

        // A gestão lê QUEM leu, não o prontuário.
        (await LeiturasDoClinico(a).ProblemasAsync(c.Paciente)).Should().BeEmpty();
    }

    [Fact]
    public void Busca_de_medicamentos_ignora_acento_e_caixa_e_comeca_pelo_inicio_do_nome()
    {
        var catalogo = new CatalogoDeMedicamentosInicial();
        catalogo.Buscar("AMOXI", 10).Select(m => m.Nome).Should().Equal("Amoxicilina", "Amoxicilina + clavulanato");
        catalogo.Buscar("sodio", 10).Should().ContainSingle().Which.Nome.Should().Be("Cloreto de sódio 0,9%");
        catalogo.Buscar("d", 10).Should().BeEmpty("menos de 2 letras não busca");
    }

    [Theory]
    [InlineData("Dipirona 500 mg", "dipirona", true)]
    [InlineData("Amoxicilina 500 mg", "Alergia a amoxicilina", true)]
    [InlineData("Cefalexina 500 mg", "Penicilina", false)]
    [InlineData("Ácido acetilsalicílico 100 mg", "acido acetilsalicilico", true)]
    [InlineData("Soro 0,9%", "Alergia", false)]
    // B56: a sigla entre parênteses e a lista curta de sinônimos, sem acento e sem caixa.
    [InlineData("AAS 100 mg — 1 comprimido ao dia", "Ácido acetilsalicílico (AAS)", true)]
    [InlineData("aas 100mg", "Ácido acetilsalicílico", true)]
    [InlineData("Aspirina prevent 100 mg", "AAS", true)]
    [InlineData("Novalgina gotas", "Dipirona", true)]
    [InlineData("Metamizol 1 g", "dipirona sódica", true)]
    [InlineData("Amoxil 500 mg", "Penicilinas", true)]
    [InlineData("Amoxicilina 875 mg", "Alergia a penicilina", true)]
    [InlineData("Ácido fólico 5 mg", "Ácido acetilsalicílico (AAS)", false)]
    [InlineData("Losartana 50 mg ao dia", "Ácido acetilsalicílico (AAS)", false)]
    [InlineData("Dipirona 500 mg 1 cp por dia", "Iodo (contraste)", false)]
    // B56 (continuação, Bot Consultório 20h): os nomes comerciais comuns, cada um contra o princípio ativo.
    [InlineData("Advil 400 mg", "Ibuprofeno", true)]
    [InlineData("Alivium gotas", "ibuprofeno (moderada)", true)]
    [InlineData("Buscofem 400 mg", "Ibuprofeno", true)]
    [InlineData("Tylenol 750 mg", "Paracetamol", true)]
    [InlineData("Voltaren 50 mg", "Diclofenaco", true)]
    [InlineData("Cataflam 50 mg", "diclofenaco potássico", true)]
    [InlineData("Anador 1 g", "Dipirona", true)]
    [InlineData("Dorflex 1 comprimido", "Dipirona", true)]
    [InlineData("Aspirina 500 mg", "Ácido acetilsalicílico", true)]
    [InlineData("Flanax 550 mg", "Naproxeno", true)]
    [InlineData("Advil 400 mg", "Paracetamol", false)]
    public void Regra_do_alerta_de_alergia(string item, string alergia, bool bate) => RegrasDaAlergia.Bate(item, alergia).Should().Be(bate);
}
