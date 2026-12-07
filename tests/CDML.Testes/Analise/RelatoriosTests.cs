using CDML.Aplicacao.Analise.Relatorios;
using CDML.Aplicacao.Faturamento;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Particular;
using CDML.Aplicacao.Portas;
using CDML.Aplicacao.Recepcao;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Analise;

/// <summary>As regras da central de relatórios que não pedem banco: contagem da agenda, taxa de faltas, quem vê o quê e o CSV.</summary>
public class RelatoriosTests
{
    private sealed class Pessoa(params string[] permissoes) : IUsuarioAtual
    {
        public Guid? Id { get; } = Guid.NewGuid();

        public string Nome => "Pessoa Exemplo";

        public bool Pode(string permissao) => permissoes.Contains(permissao);
    }

    [Fact]
    public void A_contagem_da_agenda_soma_situacoes_taxa_de_faltas_sem_cancelado_e_espera_media_so_de_quem_tem_registro()
    {
        var c = ContagemDaAgenda.De(
        [
            (SituacaoDoAgendamento.Atendido, 10), (SituacaoDoAgendamento.Atendido, 21), (SituacaoDoAgendamento.Atendido, null),
            (SituacaoDoAgendamento.Faltou, null), (SituacaoDoAgendamento.Cancelado, null), (SituacaoDoAgendamento.Agendado, null),
        ]);

        c.Should().Be(new ContagemDaAgenda(Marcados: 6, Atendidos: 3, Faltas: 1, Cancelados: 1, TaxaDeFaltas: 25.0m, EsperaMedia: 16),
            "taxa = 1 falta ÷ (3 atendidos + 1 falta); espera = (10 + 21) ÷ 2 = 15,5, meio para longe do zero");
        ContagemDaAgenda.De([]).Should().Be(new ContagemDaAgenda(0, 0, 0, 0, null, null), "sem dado não é zero");
    }

    [Fact]
    public void A_taxa_de_faltas_e_uma_so_para_indicadores_e_relatorios()
    {
        TaxaDeFaltas.De(2, 1).Should().Be(33.3m);
        TaxaDeFaltas.De(1, 2).Should().Be(66.7m);
        TaxaDeFaltas.De(0, 0).Should().BeNull();
        new ProfissionalNoPeriodo(Guid.NewGuid(), "Dra. Exemplo", 2, 1, 0m).TaxaDeFaltas.Should().Be(TaxaDeFaltas.De(2, 1));
    }

    [Fact]
    public void Cada_perfil_ve_os_seus_relatorios_a_recepcao_sem_dinheiro_e_o_profissional_so_o_proprio()
    {
        var gerente = AcessoAosRelatorios.De(new Pessoa(PermissoesDoFinanceiro.Ver, PermissoesDoFaturamento.Ver, PermissoesDaRecepcao.Ver));
        gerente.Disponiveis.Should().Equal(TipoDeRelatorio.Atendimentos, TipoDeRelatorio.Producao, TipoDeRelatorio.Financeiro, TipoDeRelatorio.Particular, TipoDeRelatorio.ReceitaPrevista, TipoDeRelatorio.Rdo, TipoDeRelatorio.DescontosEAjustes, TipoDeRelatorio.Pacientes, TipoDeRelatorio.Convenios);
        (gerente.VeDinheiro, gerente.SoOProprio).Should().Be((true, false));

        var recepcao = AcessoAosRelatorios.De(new Pessoa(PermissoesDaRecepcao.Ver, PermissoesDaRecepcao.VerPropriaAgenda));
        recepcao.Disponiveis.Should().Equal(TipoDeRelatorio.Atendimentos, TipoDeRelatorio.Producao, TipoDeRelatorio.Pacientes);
        (recepcao.VeDinheiro, recepcao.SoOProprio).Should().Be((false, false));

        var profissional = AcessoAosRelatorios.De(new Pessoa(PermissoesDaRecepcao.VerPropriaAgenda));
        profissional.Disponiveis.Should().Equal(TipoDeRelatorio.Atendimentos, TipoDeRelatorio.Producao);
        (profissional.VeDinheiro, profissional.SoOProprio).Should().Be((false, true));

        AcessoAosRelatorios.De(new Pessoa(PermissoesDoFaturamento.Ver)).Disponiveis.Should().Equal(TipoDeRelatorio.Convenios);
        AcessoAosRelatorios.De(new Pessoa()).Disponiveis.Should().BeEmpty();
    }

    [Fact]
    public void Descontos_e_ajustes_somam_por_pessoa_e_listam_um_a_um_com_o_motivo()
    {
        var dia = new DateOnly(2026, 12, 7);
        CentralDeRelatorios.LinhaDoDesconto[] linhas =
        [
            new(dia, CentralDeRelatorios.TipoDesconto, "Joana Recepção", "Paciente Exemplo A", "Consulta", 250m, 230m, -20m, "Retorno antecipado"),
            new(dia.AddDays(-1), CentralDeRelatorios.TipoForaDaTabela, "Joana Recepção", "Paciente Exemplo B", "Retorno", 120m, 90m, -30m, "Combinado com o gerente"),
            new(dia.AddDays(-2), "Ajuste: Ajuste de valor", "Renata Gestora", "Paciente Exemplo C", "Consulta", null, null, -40m, null),
        ];

        var (numeros, tabelas, avisos) = CentralDeRelatorios.MontarDescontos(linhas);

        numeros.Select(n => (n.Rotulo, n.Valor)).Should().Equal(("Descontos dados", 20m), ("Fora da tabela", -30m), ("Ajustes no valor", -40m));
        var porPessoa = tabelas.Single(t => t.Titulo == "Por pessoa");
        porPessoa.Linhas.Select(l => l.ToArray()).Should().BeEquivalentTo(new[]
        {
            new object?[] { "Joana Recepção", 1, 20m, 1, -30m, 0, 0m },
            new object?[] { "Renata Gestora", 0, 0m, 0, 0m, 1, -40m },
        }, o => o.WithStrictOrdering(), "quem lançou mais vem primeiro");
        porPessoa.Total.Should().Equal("Total", 1, 20m, 1, -30m, 1, -40m);
        var umAUm = tabelas.Single(t => t.Titulo == "Um a um").Linhas;
        umAUm.Select(l => l[0]).Should().Equal(dia, dia.AddDays(-1), dia.AddDays(-2));
        umAUm[2][8].Should().Be("Sem motivo", "ajuste sem motivo diz isso, não fica em branco");
        avisos.Should().NotBeEmpty();

        var vazio = CentralDeRelatorios.MontarDescontos([]);
        vazio.Tabelas.Should().OnlyContain(t => t.Linhas.Count == 0 && t.Vazio != null && t.Total == null, "sem dado, a frase do vazio e sem total");
    }

    [Fact]
    public void O_csv_sai_em_pt_br_com_ponto_e_virgula_sem_dado_vazio_e_texto_perigoso_neutralizado()
    {
        var r = new RelatorioPronto(TipoDeRelatorio.Producao, "Produção por profissional", new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30), ["01/11/2026 a 30/11/2026"],
            [new NumeroDoRelatorio("Produzido", 1234.5m, TipoDaColuna.Dinheiro)],
            [new TabelaDoRelatorio("Por profissional", [new("Profissional"), new("Atendidos", TipoDaColuna.Inteiro), new("Produzido", TipoDaColuna.Dinheiro), new("Taxa", TipoDaColuna.Percentual)],
                [["Dra. Exemplo; Clínica", 12, 1234.5m, null], ["=SOMA(A1)", 1, -10m, 2.5m]], ["Total", 13, 1224.5m, null])],
            ["Uma observação"], null, new DateTimeOffset(2026, 11, 18, 9, 30, 0, TimeSpan.FromHours(-3)), "Renata Gestora");

        var csv = FormatoDoRelatorio.Csv(r);

        csv.Should().StartWith("Produção por profissional\r\nFiltros;01/11/2026 a 30/11/2026\r\nGerado em;18/11/2026 09:30;Renata Gestora\r\n");
        csv.Should().Contain("Produzido;1234,50\r\n");
        csv.Should().Contain("Profissional;Atendidos;Produzido;Taxa\r\n\"Dra. Exemplo; Clínica\";12;1234,50;\r\n");
        csv.Should().Contain("'=SOMA(A1);1;-10,00;2,50\r\n", "fórmula vira texto; número negativo continua número");
        csv.Should().Contain("Total;13;1224,50;\r\n").And.EndWith("Observação;Uma observação\r\n");
        FormatoDoRelatorio.NomeDoArquivo(r, "csv").Should().Be("relatorio-producao-2026-11-01-a-2026-11-30.csv");
    }

    [Fact]
    public void A_celula_da_tela_e_do_pdf_formata_em_pt_br_e_sem_dado_e_traco()
    {
        FormatoDoRelatorio.Celula(1234.5m, TipoDaColuna.Dinheiro).Should().Be("R$ 1.234,50");
        FormatoDoRelatorio.Celula(12.34m, TipoDaColuna.Percentual).Should().Be("12,3%");
        FormatoDoRelatorio.Celula(1, TipoDaColuna.Dias).Should().Be("1 dia");
        FormatoDoRelatorio.Celula(15, TipoDaColuna.Minutos).Should().Be("15 min");
        FormatoDoRelatorio.Celula(new DateOnly(2026, 3, 4), TipoDaColuna.Data).Should().Be("04/03/2026");
        FormatoDoRelatorio.Celula(null, TipoDaColuna.Dinheiro).Should().Be("—");
    }
}
