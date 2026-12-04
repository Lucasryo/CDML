using CDML.Aplicacao.Consultorio.Escrita;
using FluentAssertions;

namespace CDML.Testes.Consultorio.Escrita;

/// <summary>
/// "Conferir antes de assinar" (v111): cada regra com a sua tabela, o que avisa e o que NÃO avisa. As regras são puras
/// (ConferenciaAntesDeAssinar, na Aplicação): só leem o texto, o título, o modelo, o nome do paciente e a data de hoje.
/// Hoje é sexta, 04/12/2026.
/// </summary>
public class ConferenciaAntesDeAssinarTests
{
    private static readonly DateOnly Hoje = new(2026, 12, 4);

    private static string[] Regras(IEnumerable<AvisoDaConferencia> avisos) => avisos.Select(a => a.Regra.ToString()).ToArray();

    // ── 1. Lado ──────────────────────────────────────────────────────────────────────────────────────────────────────
    [Theory]
    [InlineData("Ultrassonografia do ombro direito", "Tendão do supraespinhal esquerdo com ruptura parcial.", "LadoContraditorio")]
    [InlineData("Raio X do joelho esquerdo", "Joelho direito: espaços articulares preservados.", "LadoContraditorio")]
    [InlineData("USG DA MAMA DIREITA", "Mama ESQUERDA sem nódulos.", "LadoContraditorio")]
    [InlineData("Ultrassonografia do ombro direito", "Ombro direito: tendões íntegros.", null)]
    [InlineData("Ultrassonografia do ombro direito", "Ombro direito com bursite; comparado ao esquerdo, há assimetria.", null)]
    [InlineData("Ultrassonografia dos ombros, bilateral", "Ombro esquerdo: normal.", null)]
    [InlineData("Ultrassonografia da tireoide", "Lobo esquerdo com nódulo de 8 mm.", null)]
    [InlineData(null, "Dor no joelho esquerdo há 3 dias.", null)]
    [InlineData("Ombro direito e esquerdo", "Ombro esquerdo: normal.", null)]
    public void Lado_contraditorio_entre_o_titulo_e_o_texto(string? titulo, string texto, string? esperado) =>
        Regras(ConferenciaAntesDeAssinar.Lado(titulo, texto, TipoDoTextoConferido.Laudo)).Should().Equal(esperado is null ? [] : [esperado]);

    [Theory]
    [InlineData(TipoDoTextoConferido.Laudo, "Rim direito/esquerdo de dimensões normais.", "DoisLadosSemEscolha")]
    [InlineData(TipoDoTextoConferido.Laudo, "Ovário esquerdo ou direito com cisto simples.", "DoisLadosSemEscolha")]
    [InlineData(TipoDoTextoConferido.Laudo, "Joelho (D/E): sem derrame.", "DoisLadosSemEscolha")]
    [InlineData(TipoDoTextoConferido.Laudo, "Rim direito normal. Rim esquerdo normal.", null)]
    [InlineData(TipoDoTextoConferido.Laudo, "Rins direito e esquerdo de dimensões normais.", null)]
    [InlineData(TipoDoTextoConferido.Evolucao, "Dor no ombro direito/esquerdo, alternando.", null)]
    public void Os_dois_lados_juntos_sem_escolha_so_no_laudo(TipoDoTextoConferido tipo, string texto, string? esperado) =>
        Regras(ConferenciaAntesDeAssinar.Lado(null, texto, tipo)).Should().Equal(esperado is null ? [] : [esperado]);

    // ── 2. Medidas ───────────────────────────────────────────────────────────────────────────────────────────────────
    [Theory]
    [InlineData("Nódulo sólido medindo 4,2 no lobo direito.", "MedidaSemUnidade")]
    [InlineData("Cisto simples que mede 12 no polo superior.", "MedidaSemUnidade")]
    [InlineData("Nódulo hipoecoico de 1,2 x 0,8 no terço médio.", "MedidaSemUnidade")]
    [InlineData("Lesão com diâmetro de 7.", "MedidaSemUnidade")]
    [InlineData("Nódulo de 42 cm no lobo esquerdo da tireoide.", "MedidaImprovavel")]
    [InlineData("Cálculo de 350 mm no rim direito.", "MedidaImprovavel")]
    [InlineData("Nódulo sólido medindo 4,2 mm no lobo direito.", null)]
    [InlineData("Nódulo hipoecoico de 1,2 x 0,8 cm.", null)]
    [InlineData("Nódulo de 1,2 x 0,8 x 0,5 cm.", null)]
    [InlineData("PA 120x80, FC 72. Sem queixas.", null)]
    [InlineData("PA 120 x 80 mmHg.", null)]
    [InlineData("Dipirona 500 mg, 1 comprimido 3 x ao dia.", null)]
    [InlineData("Hemoglobina 12,5 e creatinina 1,2 no último exame.", null)]
    [InlineData("Fígado medindo 14 cm na linha hemiclavicular.", null)]
    [InlineData("Pólipo a 30 cm da borda anal, de 4 mm.", null)]
    [InlineData("Peso 70,5 kg, altura 165 cm.", null)]
    [InlineData("Volume de 12 ml. Mede 30% do esperado.", null)]
    [InlineData("Lobo direito medindo 4,2 × 1,8 × 1,5 cm, com volume estimado de 5,9 cm³.", null)] // a frase do painel Medidas, com o sinal de vezes
    [InlineData("Nódulo medindo 12 × 8 mm, com maior eixo de 12 mm.", null)]
    [InlineData("Nódulo hipoecoico de 1,2 × 0,8 no terço médio.", "MedidaSemUnidade")]
    public void Medida_sem_unidade_ou_improvavel(string texto, string? esperado) =>
        Regras(ConferenciaAntesDeAssinar.Medidas(texto)).Should().Equal(esperado is null ? [] : [esperado]);

    /// <summary>
    /// O que o painel Medidas escreve no laudo (FrasesDoLaudo) nunca vira aviso: o falso positivo abriria a conferência em todo
    /// laudo com medida (v111, robôs do CI: "medindo 4,2 × …" saía como medida sem unidade).
    /// </summary>
    [Theory]
    [InlineData(CDML.Dominio.Consultorio.ContaDaMedida.Volume, "cm", "cm³", 42, 18, 15)]
    [InlineData(CDML.Dominio.Consultorio.ContaDaMedida.VolumeEPeso, "cm", "cm³", 42, 38, 35)]
    [InlineData(CDML.Dominio.Consultorio.ContaDaMedida.MaiorEixo, "mm", null, 12, 8, 0)]
    [InlineData(CDML.Dominio.Consultorio.ContaDaMedida.MaiorEixo, "mm", null, 8, 0, 0)]
    [InlineData(CDML.Dominio.Consultorio.ContaDaMedida.Comprimento, "cm", null, 105, 0, 0)]
    [InlineData(CDML.Dominio.Consultorio.ContaDaMedida.Espessura, "mm", null, 4, 0, 0)]
    public void A_frase_que_o_painel_Medidas_escreve_nao_vira_aviso(CDML.Dominio.Consultorio.ContaDaMedida conta, string unidade, string? unidadeDoVolume, int a, int b, int c)
    {
        var eixos = new[] { a, b, c }.Where(e => e > 0).Select(e => (decimal)e).ToList();
        var frase = CDML.Dominio.Consultorio.FrasesDoLaudo.Calcular(new CDML.Dominio.Consultorio.MedidaDoLaudo("estrutura", "Estrutura", conta, eixos, unidade, unidadeDoVolume)).Frase;
        ConferenciaAntesDeAssinar.Conferir(new(TipoDoTextoConferido.Laudo, $"TIREOIDE: {frase}", "Lívia Exemplo Prado", Hoje, "Ultrassonografia da tireoide"))
            .Should().BeEmpty($"a frase \"{frase}\" é do próprio sistema");
    }

    // ── 3. Datas ─────────────────────────────────────────────────────────────────────────────────────────────────────
    [Theory]
    [InlineData("Exame realizado em 10/12/2026.", "DataNoFuturo")]
    [InlineData("Atendido em 05/12/26 com dor.", "DataNoFuturo")]
    [InlineData("Exame de 04/12/2062 sem alterações.", "AnoErrado")]
    [InlineData("Nascido em 12/03/0026.", "AnoErrado")]
    [InlineData("Cirurgia em 31/02/2026.", "AnoErrado")]
    [InlineData("Exame de 04/13/2026.", "AnoErrado")]
    [InlineData("Exame realizado em 04/12/2026.", null)]
    [InlineData("Último exame em 20/11/2025.", null)]
    [InlineData("Retorno em 10/01/2027 com os exames.", null)]
    [InlineData("Cirurgia agendada para 15/12/2026.", null)]
    [InlineData("Afastamento até 08/12/2026.", null)]
    [InlineData("Nascida em 20/05/1990.", null)]
    [InlineData("PA 12/8, relação 1/2/3 sem data.", null)]
    public void Data_no_futuro_ou_com_ano_errado(string texto, string? esperado) =>
        Regras(ConferenciaAntesDeAssinar.Datas(texto, Hoje)).Should().Equal(esperado is null ? [] : [esperado]);

    // ── 4. Modelo sem preencher ──────────────────────────────────────────────────────────────────────────────────────
    [Theory]
    [InlineData("PA hoje: ____ mmHg.", 1)]
    [InlineData("Em uso de: ___\nAdesão: ___", 2)]
    [InlineData("Lobo direito mede xx cm.", 1)]
    [InlineData("Data do exame: XX/XX/XXXX", 1)]
    [InlineData("[ ] Tabagista  [ ] Etilista", 1)]
    [InlineData("Parênquima: a descrever.", 1)]
    [InlineData("PA hoje: 120/80 mmHg.", 0)]
    [InlineData("Cariótipo 46,XX. Exame normal.", 0)]
    [InlineData("Seguimento no século XXI, conforme a diretriz.", 0)]
    [InlineData("[x] Tabagista. Nega etilismo.", 0)]
    [InlineData("Passa a descrever dor em queimação.", 0)]
    [InlineData("Lobo esquerdo: a descrever", 1)]
    [InlineData("Dor_lombar e cefaleia.", 0)]
    public void Campo_do_modelo_que_ficou_sem_preencher_um_aviso_por_linha(string texto, int avisos) =>
        ConferenciaAntesDeAssinar.ModeloSemPreencher(texto).Select(a => a.Regra).Should().Equal(Enumerable.Repeat(RegraDaConferencia.ModeloSemPreencher, avisos));

    // ── 5. Nome de outro paciente ────────────────────────────────────────────────────────────────────────────────────
    [Theory]
    [InlineData("Paciente Carlos Exemplo Souza refere dor lombar.", "Lívia Exemplo Prado", null, false)] // "Exemplo" bate: na dúvida, não avisa
    [InlineData("Paciente Carlos Fictício Souza refere dor lombar.", "Lívia Exemplo Prado", null, true)]
    [InlineData("Atesto que a Sra. Marta Fictícia de Almeida esteve em consulta.", "Lívia Exemplo Prado", null, true)]
    [InlineData("Nome: João Fictício Lima\nQueixa: tosse.", "Lívia Exemplo Prado", null, true)]
    [InlineData("Paciente Lívia Prado refere dor lombar.", "Lívia Exemplo Prado", null, false)]
    [InlineData("Paciente LIVIA Prado refere dor lombar.", "Lívia Exemplo Prado", null, false)]
    [InlineData("Paciente refere dor lombar. Carlos Souza é o acompanhante.", "Lívia Exemplo Prado", null, false)]
    [InlineData("Sra. Marta esteve em consulta.", "Lívia Exemplo Prado", null, false)] // um nome só: conservadora
    [InlineData("Encaminho ao Dr. Bruno Fictício Reis.", "Lívia Exemplo Prado", null, false)]
    [InlineData("Paciente Ana Fictícia Reis, avaliada hoje.", "Lívia Exemplo Prado", "Dra. Ana Fictícia Reis", false)] // é quem assina
    [InlineData("Paciente Carlos Fictício Souza refere dor.", "", null, false)]
    public void Nome_de_outro_paciente_so_com_nome_completo_e_sem_palavra_em_comum(string texto, string paciente, string? profissional, bool avisa) =>
        ConferenciaAntesDeAssinar.OutroPaciente(texto, paciente, profissional).Should().HaveCount(avisa ? 1 : 0);

    [Fact]
    public void O_nome_de_outro_paciente_so_roda_quando_o_texto_veio_de_copia_ou_de_modelo()
    {
        var texto = new TextoAConferir(TipoDoTextoConferido.Evolucao, "Paciente Carlos Fictício Souza refere dor lombar.", "Lívia Exemplo Prado", Hoje);
        ConferenciaAntesDeAssinar.Conferir(texto).Should().BeEmpty("texto digitado na hora: a regra não roda");
        var aviso = ConferenciaAntesDeAssinar.Conferir(texto with { VeioDeCopiaOuModelo = true }).Should().ContainSingle().Subject;
        (aviso.Regra, aviso.Trecho).Should().Be((RegraDaConferencia.NomeDeOutroPaciente, "Carlos Fictício Souza"));
        texto.Texto!.Substring(aviso.Inicio, aviso.Tamanho).Should().Be("Carlos Fictício Souza", "o Ir ao trecho seleciona o nome");
    }

    // ── 6. Laudo sem conclusão ───────────────────────────────────────────────────────────────────────────────────────
    [Theory]
    [InlineData("Técnica: ...\nAchados: ...\nConclusão:", "Achados: fígado normal.", true)]
    [InlineData("Achados:\nImpressão diagnóstica:", "Achados: fígado normal.\nImpressão diagnóstica:\n", true)]
    [InlineData("Achados:\nCONCLUSÃO", "Achados: normal.\nCONCLUSÃO\n____", true)]
    [InlineData("Achados:\nConclusão:", "Achados: fígado normal.\nConclusão: exame dentro da normalidade.", false)]
    [InlineData("Achados:\nConclusão:", "Achados: fígado normal.\nConclusão:\nExame normal.", false)]
    [InlineData("Achados:\nDescrição livre.", "Achados: fígado normal.", false)]
    [InlineData(null, "Achados: fígado normal.", false)]
    [InlineData("Sem conclusão definida no modelo: texto corrido.", "Texto corrido.", false)]
    public void Laudo_sem_conclusao_quando_o_modelo_tem_a_secao(string? modelo, string texto, bool avisa) =>
        Regras(ConferenciaAntesDeAssinar.Conclusao(texto, modelo)).Should().Equal(avisa ? ["LaudoSemConclusao"] : []);

    // ── 7. Atestado sem dias ─────────────────────────────────────────────────────────────────────────────────────────
    [Theory]
    [InlineData(null, "Atesto que o paciente necessita de afastamento.", true)]
    [InlineData(0, "", true)]
    [InlineData(3, "Atesto que o paciente necessita de afastamento.", false)]
    [InlineData(null, "Necessita de 3 (três) dias de afastamento.", false)]
    [InlineData(null, "Necessita de dois dias de repouso.", false)]
    [InlineData(null, "Esteve em consulta no período da manhã.", false)]
    public void Atestado_sem_o_numero_de_dias(int? dias, string texto, bool avisa) =>
        Regras(ConferenciaAntesDeAssinar.DiasDoAtestado(texto, dias)).Should().Equal(avisa ? ["AtestadoSemDias"] : []);

    // ── O conjunto ───────────────────────────────────────────────────────────────────────────────────────────────────
    [Fact]
    public void O_conjunto_roda_as_regras_do_tipo_na_ordem_do_texto_e_aponta_o_trecho_certo()
    {
        const string Laudo = "Lobo direito: nódulo medindo 4,2.\nLobo esquerdo: ____\nExame em 10/12/2026.\nConclusão:";
        var avisos = ConferenciaAntesDeAssinar.Conferir(new TextoAConferir(TipoDoTextoConferido.Laudo, Laudo, "Lívia Exemplo Prado", Hoje,
            Titulo: "Ultrassonografia da tireoide", TextoDoModelo: "Achados:\nConclusão:"));
        Regras(avisos).Should().Equal("MedidaSemUnidade", "ModeloSemPreencher", "DataNoFuturo", "LaudoSemConclusao");
        Laudo.Substring(avisos[0].Inicio, avisos[0].Tamanho).Should().Be("4,2");
        Laudo.Substring(avisos[1].Inicio, avisos[1].Tamanho).Should().Be("____");
        Laudo.Substring(avisos[2].Inicio, avisos[2].Tamanho).Should().Be("10/12/2026");
        avisos.Select(a => a.Chave).Should().OnlyHaveUniqueItems();

        // A mesma falta numa evolução: a conclusão é só do laudo; o resto vale.
        Regras(ConferenciaAntesDeAssinar.Conferir(new TextoAConferir(TipoDoTextoConferido.Evolucao, Laudo, "Lívia Exemplo Prado", Hoje)))
            .Should().Equal("MedidaSemUnidade", "ModeloSemPreencher", "DataNoFuturo");
        ConferenciaAntesDeAssinar.Conferir(new TextoAConferir(TipoDoTextoConferido.Evolucao, "Paciente bem, sem queixas. PA 120x80. Retorno em 30 dias.", "Lívia Exemplo Prado", Hoje))
            .Should().BeEmpty("texto comum não gera aviso");
        ConferenciaAntesDeAssinar.Conferir(new TextoAConferir(TipoDoTextoConferido.Evolucao, null, "Lívia Exemplo Prado", Hoje)).Should().BeEmpty();
    }

    [Fact]
    public void Nenhuma_frase_de_aviso_sugere_conduta_e_o_texto_sem_acento_tem_o_mesmo_tamanho()
    {
        foreach (var regra in Enum.GetValues<RegraDaConferencia>()) ConferenciaAntesDeAssinar.Rotulo(regra).Should().NotBeNullOrWhiteSpace();
        const string Texto = "Ação: côlon à direita; ÓRGÃO ímpar… ½ — fim";
        ConferenciaAntesDeAssinar.Plano(Texto).Should().HaveLength(Texto.Length).And.StartWith("acao: colon a direita; orgao impar");
    }

    [Theory]
    [InlineData("Paciente bem \U0001F600.\nPA hoje: ____ mmHg.")]
    [InlineData("\U0001F600\U0001F600 PA hoje: ____ mmHg. \U0001F44D")]
    public void Emoji_no_texto_nao_derruba_a_conferencia_e_a_posicao_do_trecho_continua_certa(string texto)
    {
        ConferenciaAntesDeAssinar.Plano(texto).Should().HaveLength(texto.Length, "o par substituto vai como está: as posições valem no texto de verdade");
        var aviso = ConferenciaAntesDeAssinar.Conferir(new TextoAConferir(TipoDoTextoConferido.Evolucao, texto, "Ana Fictícia", new DateOnly(2026, 12, 4))).Should().ContainSingle().Subject;
        (aviso.Regra, aviso.Inicio, aviso.Tamanho).Should().Be((RegraDaConferencia.ModeloSemPreencher, texto.IndexOf("____", StringComparison.Ordinal), 4));
    }

    [Fact]
    public void Meio_par_substituto_solto_tambem_nao_derruba()
    {
        var texto = "Meio par solto " + (char)0xD83D + " aqui. PA hoje: ____ mmHg.";
        ConferenciaAntesDeAssinar.Plano(texto).Should().HaveLength(texto.Length);
        ConferenciaAntesDeAssinar.Conferir(new TextoAConferir(TipoDoTextoConferido.Evolucao, texto, "Ana Fictícia", new DateOnly(2026, 12, 4))).Should().ContainSingle();
    }

    [Theory]
    [InlineData("evolução", "evolução")]
    [InlineData("Laudo", "laudo")]
    [InlineData("termo de consentimento", "termo")]
    [InlineData("encaminhamento", "encaminhamento")]
    [InlineData("atestado", "atestado")]
    [InlineData("qualquer coisa que a tela mandar", "texto")]
    [InlineData("", "texto")]
    public void A_trilha_so_diz_o_que_foi_conferido_de_uma_lista_fixa(string mandado, string naTrilha) =>
        ServicoDaEscrita.Resumo(new ConferenciaFeita(null, Guid.NewGuid(), mandado, [], [], [])).Should().Be($"Conferência antes de assinar ({naTrilha}): rodou, sem avisos");
}
