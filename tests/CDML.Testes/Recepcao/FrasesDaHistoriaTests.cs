using CDML.Aplicacao.Recepcao.Apoio;
using FluentAssertions;

namespace CDML.Testes.Recepcao;

/// <summary>
/// v111, "História do horário": a trilha de auditoria em frases, em tabela. Os resumos são os que os serviços gravam hoje (dados
/// fictícios). A ação desconhecida vira frase genérica, sem o texto gravado.
/// </summary>
public class FrasesDaHistoriaTests
{
    public static TheoryData<string, string, string, bool> Tabela()
    {
        var tabela = new TheoryData<string, string, string, bool>();
        foreach (var (acao, resumo, frase, dinheiro) in Linhas) tabela.Add(acao, resumo, frase, dinheiro);
        return tabela;
    }

    private static readonly (string Acao, string Resumo, string Frase, bool Dinheiro)[] Linhas =
    [
        ("agenda.marcado", "Consulta de Lívia Exemplo Prado com Dra. Ana Exemplo em 12/11/2026 às 14:00", "Marcado para 12/11/2026 às 14:00", false),
        ("portal.consulta-marcada", "Consulta marcada pelo paciente no portal", "Marcado pelo paciente no portal", false),
        ("whatsapp.confirmacao", "Mensagem de confirmação enviada", "Pedido de confirmação enviado pelo WhatsApp", false),
        ("whatsapp.lembrete", "Lembrete enviado", "Lembrete enviado pelo WhatsApp", false),
        ("sala.registrado", "Registro da sala com um texto que a história não repete", "Passagem pela sala registrada", false),
        ("agenda.encaixe", "Consulta de Lívia Exemplo Prado com Dra. Ana Exemplo em 12/11/2026 às 14:10 (encaixe)", "Encaixado para 12/11/2026 às 14:10", false),
        ("agenda.confirmado", "Presença confirmada para 12/11/2026 às 14:00", "Presença confirmada", false),
        ("agenda.confirmado", "Presença confirmada pelo paciente no WhatsApp", "Presença confirmada pelo WhatsApp", false),
        ("agenda.confirmado", "Presença confirmada pelo paciente, pelo portal, para 12/11/2026 às 14:00", "Paciente confirmou pelo portal", false),
        ("portal.aviso-de-chegada", "Lívia Exemplo Prado avisou pelo portal que chegou às 13:52 (horário das 14:00); a recepção confirma a chegada", "Paciente avisou que chegou", false),
        ("portal.aviso-de-atraso", "Lívia Exemplo Prado avisou pelo portal que vai se atrasar 20 min (horário das 14:00); o horário não mudou", "Paciente avisou atraso de 20 min", false),
        ("agenda.remarcado", "Remarcado de 12/11/2026 às 14:00 para 13/11/2026 às 09:30", "Remarcado de 12/11/2026 às 14:00 para 13/11/2026 às 09:30", false),
        ("agenda.remarcado", "Remarcado de 12/11/2026 às 14:00 para 13/11/2026 às 09:30 com Dr. Bruno Exemplo (imprevisto: não vem)", "Remarcado de 12/11/2026 às 14:00 para 13/11/2026 às 09:30", false),
        ("agenda.cancelado", "Horário de 12/11/2026 às 14:00 cancelado", "Cancelado", false),
        ("agenda.cancelado", "Horário de 12/11/2026 às 14:00 cancelado a pedido do paciente pelo WhatsApp", "Cancelado a pedido do paciente pelo WhatsApp", false),
        ("agenda.contato", "Contato (Telefone): Não atendeu", "Contato (Telefone): Não atendeu", false),
        ("agenda.atendimento-trocado", "Atendimento de 12/11/2026 às 14:00 trocado de Consulta para Retorno; valor de R$ 280,00 para R$ 0,00", "Atendimento trocado: Consulta → Retorno", false),
        ("agenda.atendimento-trocado", "Atendimento de 10/12/2026 às 09:00 trocado de TN Translucência nucal para USG Gestação inicial; valor de R$ 140,00 para R$ 60,00", "Atendimento trocado: TN Translucência nucal → USG Gestação inicial", false),
        ("agenda.atendimento-trocado", "Atendimento de 10/12/2026 às 09:00 trocado de Consulta para USG Mama (bilateral) (convênio: sem conta no balcão)", "Atendimento trocado: Consulta → USG Mama (bilateral)", false),
        ("recepcao.chegada", "Chegada de Lívia Exemplo Prado às 13:52", "Chegou", false),
        ("recepcao.chegada", "Chegada de Lívia Exemplo Prado às 13:52 (convênio trocado, carteirinha nova)", "Chegou (convênio trocado, carteirinha nova)", false),
        ("recepcao.chegada", "Chegada registrada pelo profissional às 14:02", "Chegada registrada pelo profissional", false),
        ("recepcao.chegada-desfeita", "Chegada desfeita", "Chegada desfeita", false),
        ("recepcao.falta", "Falta registrada no horário de 12/11/2026 às 14:00", "Faltou", false),
        ("recepcao.falta-desfeita", "Falta desfeita: o paciente chegou depois", "Falta desfeita", false),
        ("recepcao.em-atendimento", "Atendimento iniciado às 14:05", "Atendimento iniciado", false),
        ("recepcao.atendido", "Atendido às 14:40", "Atendido", false),
        ("recepcao.atendido", "Atendido às 14:40 (finalizado no consultório)", "Atendido (finalizado no consultório)", false),
        ("recepcao.guia-enviada", "Rascunho da guia 000123 enviado ao faturamento", "Guia 000123 enviada ao faturamento", false),
        ("recepcao.guia-pendente", "Guia pendente para o faturamento", "Guia pendente para o faturamento", false),
        ("recepcao.procedimento", "Procedimento acrescentado na recepção: Curativo simples × 1, R$ 60,00", "Extra acrescentado: Curativo simples × 1, R$ 60,00", false),
        ("balcao.recebido", "Recebido no balcão (comprovante 000045): Lívia Exemplo Prado, Consulta com Dra. Ana Exemplo, R$ 280,00 em PIX", "Recebido R$ 280,00 em PIX", true),
        ("balcao.recebido", "Recebido no balcão (comprovante 000046): Lívia Exemplo Prado, Consulta, R$ 250,00 em dinheiro, com desconto de R$ 30,00", "Recebido R$ 250,00 em dinheiro", true),
        ("balcao.estornado", "Recebimento estornado", "Recebimento estornado", true),
        ("titulo.lancado", "Conta a receber prevista lançada ao marcar: Consulta com Dra. Ana Exemplo, R$ 280,00", "Conta a receber lançada: R$ 280,00", true),
        ("titulo.cancelado", "Conta a receber do atendimento cancelada com o horário: Consulta", "Conta a receber cancelada", true),
        ("titulo.valor", "Conta a receber do atendimento: de R$ 280,00 para R$ 200,00", "Valor da conta: de R$ 280,00 para R$ 200,00", true),
        ("titulo.valor", "Conta a receber do atendimento: de R$ 140,00 para R$ 60,00 (Troca de atendimento: de TN Translucência nucal para USG Gestação inicial)",
            "Valor da conta: de R$ 140,00 para R$ 60,00 na troca: TN Translucência nucal → USG Gestação inicial", true),
    ];

    [Theory]
    [MemberData(nameof(Tabela))]
    public void Cada_acao_conhecida_tem_a_frase_dela(string acao, string resumo, string frase, bool dinheiro) =>
        FrasesDaHistoria.Traduzir(acao, resumo).Should().Be(new FraseDaHistoria(frase, dinheiro));

    [Theory]
    [InlineData("recepcao.acao-que-ainda-nao-existe", "Texto qualquer com R$ 99,00 e um dado que ninguém conferiu", FrasesDaHistoria.Generica, false)]
    [InlineData("repasse.ajuste.devolucao", "Ajuste de repasse de R$ 50,00", FrasesDaHistoria.GenericaDeDinheiro, true)]
    [InlineData("repasse.acao-nova", "Repasse mexido", FrasesDaHistoria.GenericaDeDinheiro, true)]
    [InlineData("titulo.acao-nova", "Conta mexida: R$ 10,00", FrasesDaHistoria.GenericaDeDinheiro, true)]
    [InlineData("balcao.estorno-pedido", "Estorno pedido", FrasesDaHistoria.GenericaDeDinheiro, true)]
    public void A_acao_desconhecida_vira_frase_generica_sem_o_texto_gravado(string acao, string resumo, string frase, bool dinheiro) =>
        FrasesDaHistoria.Traduzir(acao, resumo).Should().Be(new FraseDaHistoria(frase, dinheiro));

    [Fact]
    public void Sem_o_financeiro_a_frase_nao_leva_valor()
    {
        FrasesDaHistoria.Traduzir("recepcao.procedimento", "Procedimento acrescentado na recepção: Curativo simples × 1, R$ 60,00", comValores: false)
            .Should().Be(new FraseDaHistoria("Extra acrescentado", false));
        FrasesDaHistoria.Traduzir("balcao.recebido", "Recebido no balcão (comprovante 000045): Lívia Exemplo Prado, Consulta, R$ 280,00 em PIX", comValores: false)
            .Should().Be(new FraseDaHistoria("Recebido no balcão", true));
        foreach (var (acao, resumo, _, _) in Linhas)
        {
            var frase = FrasesDaHistoria.Traduzir(acao, resumo, comValores: false);
            if (frase.Dinheiro || acao is "recepcao.procedimento") frase.Texto.Should().NotContain("R$", $"{acao} sem o financeiro não diz valor");
        }
    }

    [Theory]
    [InlineData("TN Translucência nucal", "USG Gestação inicial", "TN Translucência nucal → USG Gestação inicial")]
    [InlineData(" USG Transvaginal ", "USG Mama (bilateral)", "USG Transvaginal → USG Mama (bilateral)")]
    [InlineData(null, "USG Gestação inicial", null)]
    [InlineData("Consulta", "", null)]
    public void A_frase_da_troca_diz_de_qual_para_qual_atendimento(string? de, string? para, string? frase) =>
        FrasesDaHistoria.DeParaDoAtendimento(de, para).Should().Be(frase);

    [Fact]
    public void Sem_o_financeiro_a_troca_ainda_diz_de_qual_para_qual_atendimento_sem_valor()
    {
        var frase = FrasesDaHistoria.Traduzir("titulo.valor",
            "Conta a receber do atendimento: de R$ 140,00 para R$ 60,00 (Troca de atendimento: de TN Translucência nucal para USG Gestação inicial)", comValores: false);
        frase.Should().Be(new FraseDaHistoria("Valor da conta alterado na troca: TN Translucência nucal → USG Gestação inicial", true));
        FrasesDaHistoria.Traduzir("titulo.acao-nova", "Troca de atendimento: de Consulta para Retorno").Texto
            .Should().Be($"{FrasesDaHistoria.GenericaDeDinheiro} na troca: Consulta → Retorno");
        FrasesDaHistoria.Traduzir("agenda.atendimento-trocado", "texto antigo").Texto.Should().Be("Atendimento trocado");
    }

    [Fact]
    public void Resumo_fora_do_formato_nao_quebra_fica_a_frase_curta()
    {
        FrasesDaHistoria.Traduzir("agenda.marcado", null).Texto.Should().Be("Marcado");
        FrasesDaHistoria.Traduzir("agenda.remarcado", "texto antigo").Texto.Should().Be("Remarcado");
        FrasesDaHistoria.Traduzir("balcao.recebido", "texto antigo").Should().Be(new FraseDaHistoria("Recebido no balcão", true));
        FrasesDaHistoria.Traduzir("titulo.valor", "texto antigo").Texto.Should().Be("Valor da conta alterado");
    }

    [Theory]
    [InlineData("agenda.cancelado", true)]
    [InlineData("recepcao.guia-pendente", true)]
    [InlineData("agenda.contato", false)]
    [InlineData("recepcao.chegada", false)]
    public void O_motivo_so_aparece_nas_acoes_em_que_foi_escrito_para_os_outros(string acao, bool mostra) => FrasesDaHistoria.MostraOMotivo(acao).Should().Be(mostra);

    [Theory]
    [InlineData("whatsapp.status.entregue", true)]
    [InlineData("whatsapp.status.lida", true)]
    [InlineData("whatsapp.recebida", true)]
    [InlineData("whatsapp.interrompida", true)]
    [InlineData("estoque.consumo", true)]
    [InlineData("whatsapp.confirmacao", false)]
    [InlineData("whatsapp.lembrete", false)]
    [InlineData("agenda.marcado", false)]
    [InlineData("repasse.fechado", false)]
    public void As_acoes_de_sistema_ficam_fora_da_historia(string acao, bool deSistema) =>
        FrasesDaHistoria.EhDeSistema(acao).Should().Be(deSistema);
}
