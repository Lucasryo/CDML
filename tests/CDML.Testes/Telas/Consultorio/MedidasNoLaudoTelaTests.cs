using Bunit;
using CDML.Aplicacao.Consultorio;
using CDML.Aplicacao.Recursos;
using CDML.Dominio.Consultorio;
using CDML.Dominio.Recursos;
using CDML.Web.Contratos;
using CDML.Web.Telas.Consultorio.Documentos;
using FluentAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CDML.Testes.Telas.Consultorio;

/// <summary>
/// v111, laudo inteligente na tela (sobre a prévia; dados fictícios): o painel "Medidas" traz as estruturas do título, faz a conta
/// enquanto o médico digita, com a fórmula à vista, insere a frase no texto do laudo (cdmlDitado.inserirFrase), compara com o laudo
/// anterior quando há, e as medidas ficam guardadas com o laudo emitido. Com o recurso desligado, o laudo é o de antes.
/// </summary>
public class MedidasNoLaudoTelaTests : ContextoDasTelas
{
    private const string FraseDoLobo = "Lobo direito medindo 4,2 × 1,8 × 1,5 cm, com volume estimado de 5,9 cm³.";

    private IReadOnlyList<MedidaDoLaudo> _avisadas = [];

    private IRenderedComponent<MedidasNoLaudo> Painel(string? titulo, Guid? paciente = null, IReadOnlyList<MedidaDoLaudo>? medidas = null) =>
        RenderComponent<MedidasNoLaudo>(p => p.Add(m => m.Titulo, titulo).Add(m => m.PacienteId, paciente).Add(m => m.Alvo, "nd-texto").Add(m => m.Medidas, medidas ?? [])
            .Add(m => m.MedidasChanged, EventCallback.Factory.Create<IReadOnlyList<MedidaDoLaudo>>(this, m => _avisadas = m)));

    [Fact]
    public void O_titulo_da_tireoide_traz_os_lobos_e_a_conta_aparece_na_hora_com_a_formula()
    {
        JSInterop.Setup<bool>("cdmlDitado.inserirFrase", _ => true).SetResult(true);
        var t = Painel("Ultrassonografia da Tireóide");
        t.FindAll("[data-medida]").Select(l => l.GetAttribute("data-medida")).Should().Equal("lobo-direito", "lobo-esquerdo", "istmo");
        t.FindAll("[data-acao=inserir-medida]").Should().BeEmpty("sem medida não há o que inserir");
        t.Find("label[for=md-lobo-direito]").TextContent.Should().Be("Lobo direito (cm)");

        NaFila(t, () => t.Find("#md-lobo-direito").Input("4,2 x 1,8 x 1,5"));
        t.Find("#md-lobo-direito-dica").TextContent.Should().Be("0,523 × 4,2 × 1,8 × 1,5 = 5,9 cm³");
        _avisadas.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Chave = "lobo-direito", Unidade = "cm", Volume = 5.9m });
        t.FindAll("[data-comparacao]").Should().BeEmpty("sem laudo anterior com medidas, nada aparece");

        NaFila(t, () => t.Find("[data-medida=lobo-direito] [data-acao=inserir-medida]").Click());
        JSInterop.Invocations["cdmlDitado.inserirFrase"].Single().Arguments.Should().Equal("nd-texto", FraseDoLobo);

        // Com os dois lobos, o volume total; o que o leitor não entende marca o campo e não deixa inserir.
        NaFila(t, () => t.Find("#md-lobo-esquerdo").Input("40 x 17 x 14 mm"));
        t.Find("[data-medida-total]").TextContent.Should().Be("Volume total: 5,9 + 5 = 10,9 cm³");
        NaFila(t, () => t.Find("[data-medida=tireoide-volume-total] [data-acao=inserir-medida]").Click());
        JSInterop.Invocations["cdmlDitado.inserirFrase"][^1].Arguments.Should().Equal("nd-texto", "Volume total estimado da tireoide de 10,9 cm³.");

        NaFila(t, () => t.Find("#md-lobo-esquerdo").Input("4 x 1,7"));
        t.Find("#md-lobo-esquerdo-erro").TextContent.Should().Be("Informe os 3 eixos: 4,2 x 1,8 x 1,5.");
        t.FindAll("[data-medida=lobo-esquerdo] [data-acao=inserir-medida], [data-medida-total]").Should().BeEmpty();
        _avisadas.Select(m => m.Chave).Should().Equal(["lobo-direito"], "a medida inválida não fica guardada");
    }

    [Fact]
    public void Laudo_sem_estrutura_pronta_mede_pelo_nome_livre_e_outra_medida_acrescenta_uma_linha()
    {
        JSInterop.Setup<bool>("cdmlDitado.inserirFrase", _ => true).SetResult(true);
        var t = Painel("Laudo");
        t.FindAll("[data-medida]").Should().ContainSingle().Which.GetAttribute("data-medida").Should().Be("livre");

        NaFila(t, () => t.Find("#md-livre-1").Input("8"));
        t.Find("#md-livre-1-erro").TextContent.Should().Be("Dê um nome à medida (por exemplo: Nódulo).");
        NaFila(t, () => t.Find("#md-livre-1-nome").Input("Nódulo"));
        t.FindAll("#md-livre-1-erro").Should().BeEmpty();
        NaFila(t, () => t.Find("[data-medida-livre='1'] [data-acao=inserir-medida]").Click());
        JSInterop.Invocations["cdmlDitado.inserirFrase"].Single().Arguments.Should().Equal("nd-texto", "Nódulo medindo 8 mm.");

        NaFila(t, () => t.Find("[data-acao=outra-medida]").Click());
        NaFila(t, () => t.Find("#md-livre-2-nome").Input("Cisto"));
        NaFila(t, () => t.Find("#md-livre-2").Input("1,2 x 0,9 cm"));
        t.Find("#md-livre-2-dica").TextContent.Should().Be("Maior eixo: 1,2 cm");
        _avisadas.Select(m => m.Chave).Should().Equal("nodulo", "cisto");
    }

    [Fact]
    public void Com_laudo_anterior_da_mesma_estrutura_mostra_antes_e_hoje_e_insere_a_frase_comparativa()
    {
        JSInterop.Setup<bool>("cdmlDitado.inserirFrase", _ => true).SetResult(true);
        var paciente = Guid.NewGuid();
        var anteriores = new AnterioresDeMentira(paciente, new LaudoAnterior(Guid.NewGuid(), new DateOnly(2026, 3, 3),
            [new MedidaDoLaudo("nodulo", "Nódulo", ContaDaMedida.MaiorEixo, [8m], "mm")]));
        Services.Replace(ServiceDescriptor.Scoped<IMedidasDosLaudos>(_ => anteriores));

        var t = Painel("Laudo", paciente);
        NaFila(t, () => t.Find("#md-livre-1-nome").Input("Nódulo"));
        NaFila(t, () => t.Find("#md-livre-1").Input("11"));
        t.Find("[data-comparacao=nodulo]").TextContent.Should().Be("Nódulo: 8 mm em 03/2026 → 11 mm hoje (+3 mm, +38%)");
        NaFila(t, () => t.Find("[data-acao=inserir-comparacao]").Click());
        JSInterop.Invocations["cdmlDitado.inserirFrase"].Single().Arguments
            .Should().Equal("nd-texto", "Em comparação com o exame de 03/03/2026, nódulo: 8 mm antes e 11 mm hoje (+3 mm, +38%).");

        // A estrutura sem par não mostra comparação.
        NaFila(t, () => t.Find("#md-livre-1-nome").Input("Cisto"));
        t.FindAll("[data-comparacao], [data-acao=inserir-comparacao]").Should().BeEmpty();
        anteriores.Lidos.Should().Be(1, "os laudos anteriores são lidos uma vez por paciente, não a cada tecla");
    }

    [Fact]
    public void Quando_o_titulo_passa_a_dizer_o_exame_a_linha_em_branco_sai_e_ficam_as_estruturas()
    {
        // Achado do robô (v111): o laudo abria como "Laudo" (uma linha livre em branco) e, ao escrever o título, sobrava a 4ª linha.
        var t = Painel("Laudo");
        t.FindAll("[data-medida]").Should().ContainSingle();
        t.SetParametersAndRender(p => p.Add(m => m.Titulo, "Ultrassonografia da tireoide"));
        t.FindAll("[data-medida]").Select(l => l.GetAttribute("data-medida")).Should().Equal("lobo-direito", "lobo-esquerdo", "istmo");

        // A medida livre já preenchida fica; e o título que deixa de dizer o exame leva as estruturas e as medidas delas.
        NaFila(t, () => t.Find("#md-lobo-direito").Input("4,2 x 1,8 x 1,5"));
        NaFila(t, () => t.Find("[data-acao=outra-medida]").Click());
        NaFila(t, () => t.Find("[data-medida=livre] input[id$=-nome]").Input("Nódulo"));
        NaFila(t, () => t.Find("[data-medida=livre] input:not([id$=-nome])").Input("8"));
        _avisadas.Select(m => m.Chave).Should().Equal("lobo-direito", "nodulo");
        t.SetParametersAndRender(p => p.Add(m => m.Titulo, "Laudo de controle").Add(m => m.Medidas, _avisadas));
        t.FindAll("[data-medida]").Should().ContainSingle().Which.GetAttribute("data-medida").Should().Be("livre");
        _avisadas.Select(m => m.Chave).Should().Equal(["nodulo"], "o lobo saiu com o título: não fica guardada medida que a tela não mostra");
    }

    [Fact]
    public void O_painel_reabre_com_o_que_ja_estava_informado()
    {
        var t = Painel("Ultrassonografia da tireoide", medidas:
        [
            new MedidaDoLaudo("lobo-direito", "Lobo direito", ContaDaMedida.Volume, [42m, 18m, 15m], "cm", "cm³"),
            new MedidaDoLaudo("nodulo", "Nódulo", ContaDaMedida.MaiorEixo, [8m], "mm"),
        ]);
        t.Find("#md-lobo-direito").GetAttribute("value").Should().Be("4,2 x 1,8 x 1,5 cm");
        (t.Find("#md-livre-1-nome").GetAttribute("value"), t.Find("#md-livre-1").GetAttribute("value")).Should().Be(("Nódulo", "8 mm"));
    }

    [Fact]
    public async Task No_novo_documento_o_laudo_tem_o_painel_e_as_medidas_ficam_guardadas_com_o_laudo_emitido()
    {
        JSInterop.Setup<bool>("cdmlDitado.inserirFrase", _ => true).SetResult(true);
        VerComoProfissional();
        var (t, pacienteId) = await AbrirOLaudoAsync();
        t.FindAll("[data-fluxo-lado] [data-medidas]").Should().ContainSingle("o painel fica na coluna ao lado do texto (no celular, abaixo dele)");

        NaFila(t, () => t.Find("#nd-titulo").Input("Ultrassonografia da tireoide"));
        NaFila(t, () => t.Find("#md-lobo-direito").Input("4,2 x 1,8 x 1,5"));
        NaFila(t, () => t.Find("[data-medida=lobo-direito] [data-acao=inserir-medida]").Click());
        JSInterop.Invocations["cdmlDitado.inserirFrase"].Single().Arguments.Should().Equal("nd-texto", FraseDoLobo);
        NaFila(t, () => t.Find("#nd-texto").Input(FraseDoLobo)); // o navegador escreve pelo evento "input"; aqui, o teste

        var id = await EmitirAsync(t);
        var laudo = (await Services.GetRequiredService<IDocumentosNaTela>().DocumentoAsync(id))!;
        (laudo.Titulo, laudo.Texto).Should().Be(("Ultrassonografia da tireoide", FraseDoLobo), "a folha é a de sempre: o título do modelo e o texto do médico");
        laudo.Medidas.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Chave = "lobo-direito", Volume = 5.9m });

        var anteriores = await Services.GetRequiredService<IMedidasDosLaudos>().AnterioresAsync(pacienteId);
        anteriores.Should().Contain(l => l.DocumentoId == id && l.Medidas.Count == 1, "o próximo laudo deste paciente compara com este");
    }

    [Fact]
    public async Task Com_o_recurso_desligado_o_laudo_e_o_de_antes_sem_painel_e_sem_medidas()
    {
        Services.Replace(ServiceDescriptor.Scoped<IServicoDeRecursos>(_ => new SemMedidas()));
        VerComoProfissional();
        var (t, _) = await AbrirOLaudoAsync();
        t.FindAll("[data-medidas]").Should().BeEmpty();
        t.FindAll("[data-fluxo-lado] [data-folha-ao-lado]").Should().ContainSingle("a prévia ao vivo continua ao lado");

        NaFila(t, () => t.Find("#nd-texto").Input("Laudo livre do teste."));
        var id = await EmitirAsync(t);
        (await Services.GetRequiredService<IDocumentosNaTela>().DocumentoAsync(id))!.Medidas.Should().BeNullOrEmpty();
    }

    [Fact]
    public async Task O_Master_emite_em_nome_como_antes_e_as_medidas_vao_com_o_laudo()
    {
        VerComoMaster();
        var paciente = (await Services.GetRequiredService<IPacientesNaTela>().BuscarAsync("Helena"))[0];
        var livia = (await Services.GetRequiredService<IDocumentosProfissionais>().AssinantesAsync(paciente.PacienteId)).Assinantes.Single(x => x.Nome == "Dra. Lívia Moraes");
        var nodulo = FrasesDoLaudo.Calcular(EstruturasDoLaudo.Livre("Nódulo")!, "8 mm").Calculada!.Medida;

        var laudo = await Services.GetRequiredService<IDocumentosNaTela>().EmitirSemAtendimentoAsync(paciente.PacienteId,
            new DocumentoInformado(TipoDeDocumentoClinico.Laudo, Texto: "Nódulo medindo 8 mm.", Medidas: [nodulo]), livia.ProfissionalId);
        laudo.Resultado.Ok.Should().BeTrue(laudo.Resultado.Mensagem);
        laudo.Documento!.Profissional.Should().Be("Dra. Lívia Moraes", "a folha sai com quem assina");
        laudo.Documento.Medidas.Should().ContainSingle().Which.Chave.Should().Be("nodulo");
    }

    /// <summary>Documentos › o primeiro paciente da fila › Novo documento › Laudo › passo Texto.</summary>
    private async Task<(IRenderedComponent<EmissaoDeDocumentos> Tela, Guid PacienteId)> AbrirOLaudoAsync()
    {
        var nome = (await Services.GetRequiredService<IConsultorioNaTela>().FilaAsync()).Linhas[0].Paciente;
        var pacienteId = (await Services.GetRequiredService<IPacientesNaTela>().BuscarAsync(nome))[0].PacienteId;
        var t = RenderComponent<EmissaoDeDocumentos>();
        Esperar(t, () => t.FindAll($"tr[data-paciente='{nome}']").Count > 0);
        NaFila(t, () => t.Find($"tr[data-paciente='{nome}']").Click());
        Esperar(t, () => t.FindAll("[data-acao=novo-documento-do-paciente]").Count == 1);
        NaFila(t, () => t.Find("[data-acao=novo-documento-do-paciente]").Click());
        Esperar(t, () => t.FindAll("[data-fluxo=novo-documento]").Count == 1);
        NaFila(t, () => t.Find("[data-grade-de-opcoes=nd-tipo] [data-valor=laudo]").Click());
        NaFila(t, () => t.Find("[data-fluxo=novo-documento] [data-acao=fluxo-principal]").Click());
        Esperar(t, () => t.FindAll("#nd-texto").Count == 1);
        return (t, pacienteId);
    }

    /// <summary>Texto › Prévia › Emitir e imprimir: devolve o id do laudo, lido do endereço da folha.</summary>
    private async Task<Guid> EmitirAsync(IRenderedComponent<EmissaoDeDocumentos> t)
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        NaFila(t, () => t.Find("[data-fluxo=novo-documento] [data-acao=fluxo-principal]").Click());
        Esperar(t, () => t.FindAll("[data-fluxo=novo-documento] [data-folha-zoom]").Count == 1);
        NaFila(t, () => t.Find("[data-fluxo=novo-documento] [data-acao=fluxo-principal]").Click());
        Esperar(t, () => nav.Uri.Contains("consultorio/documento/", StringComparison.Ordinal));
        await Task.CompletedTask;
        return Guid.Parse(new Uri(nav.Uri).Segments[^1]);
    }

    private sealed class AnterioresDeMentira(Guid paciente, params LaudoAnterior[] laudos) : IMedidasDosLaudos
    {
        public int Lidos { get; private set; }

        public Task<IReadOnlyList<LaudoAnterior>> AnterioresAsync(Guid pacienteId, CancellationToken ct = default)
        {
            Lidos++;
            return Task.FromResult<IReadOnlyList<LaudoAnterior>>(pacienteId == paciente ? laudos : []);
        }
    }

    private sealed class SemMedidas : IServicoDeRecursos
    {
        public Task<bool> EstaLigadoAsync(string chave, CancellationToken ct = default) => Task.FromResult(chave != RecursosDoLaudo.MedidasNoLaudo);

        public Task<bool> EstaLigadoParaAsync(string chave, Guid? usuarioId, CancellationToken ct = default) => EstaLigadoAsync(chave, ct);

        public Task<IReadOnlySet<string>> DesligadosAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlySet<string>>(new HashSet<string> { RecursosDoLaudo.MedidasNoLaudo });
    }
}
