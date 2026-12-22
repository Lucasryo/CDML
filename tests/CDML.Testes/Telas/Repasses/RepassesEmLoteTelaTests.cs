using Bunit;
using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Portas;
using CDML.Web.Contratos;
using CDML.Web.Design;
using CDML.Web.Previa;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using P = CDML.Aplicacao.Financeiro.PermissoesDoFinanceiro;
using Tela = CDML.Web.Telas.Financeiro.Repasses;

namespace CDML.Testes.Telas;

/// <summary>
/// Fechar o mês em lote na tela Repasses (docs/decisoes/repasses-em-lote.md), sobre a prévia (dados inventados; hoje é 12/11/2026,
/// a competência é outubro, com Dr. Rafael Moura e Dra. Helena Prado a fechar e Bruna Teixeira já fechada): a prévia do lote no
/// pop-out grande, o vencimento junto do campo, a confirmação, o botão ocupado, o resultado de cada um e os três estados.
/// </summary>
public class RepassesEmLoteTelaTests : ContextoDasTelas
{
    private IRenderedComponent<Tela> Abrir()
    {
        Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().NavigateTo("repasses?visao=mes");   // a tela abre no Dia; estes testes são do Mês
        var t = RenderComponent<Tela>();
        Esperar(t, () => t.FindAll("[data-estado=carregando]").Count == 0 && t.FindAll("[data-profissional]").Count > 0);
        return t;
    }

    private static void AbrirLote(IRenderedComponent<Tela> t)
    {
        NaFila(t, () => t.Find("[data-acao=abrir-lote]").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=fechar-em-lote]").Count == 1 && t.FindAll("[data-lote] [data-estado=carregando]").Count == 0);
    }

    private static string Texto(AngleSharp.Dom.IElement e) => System.Text.RegularExpressions.Regex.Replace(e.TextContent.Replace(' ', ' '), @"\s+", " ").Trim();

    [Fact]
    public void A_previa_do_lote_mostra_quem_entra_com_o_valor_o_total_e_quem_fica_de_fora_com_o_motivo()
    {
        var t = Abrir();
        var abrir = t.Find("[data-acao=abrir-lote]");
        abrir.ClassList.Should().Contain("botao--principal");
        abrir.TextContent.Should().Contain("Fechar o mês em lote");

        AbrirLote(t);

        var popout = t.Find("[data-flutuante=fechar-em-lote]");
        popout.ClassList.Should().Contain("modal--acao").And.Contain("modal--detalhe", "telas grandes: o lote abre no pop-out grande");
        popout.QuerySelector("h2")!.TextContent.Should().Be("Fechar o mês em lote");
        t.FindAll("[data-lote-pronto]").Select(Texto).Should().Equal(
            "RMDr. Rafael Moura 93R$810,00R$6.101,68 R$6.911,68",
            "HPDra. Helena Prado 67R$630,00R$4.515,00 R$5.145,00");
        t.FindAll("[data-lote-prontos] tfoot td").Select(Texto).Should().Equal("2 contas a pagar a gerar", "R$ 12.056,68");
        var fora = t.Find("[data-lote-de-fora]");
        fora.GetAttribute("data-lote-de-fora").Should().Be(nameof(MotivoDeFicarForaDoLote.JaFechado));
        Texto(fora).Should().StartWith("Bruna Teixeira").And.Contain("Já fechado por").And.Contain("A conta a pagar está em Contas a pagar.");
        // Revisão de UX (06/12): título visível antes de cada tabela (no celular o cabeçalho some) e o estado de quem fica de fora num selo.
        t.FindAll("[data-lote-titulo]").Select(Texto).Should().Equal("Entram no lote · 2", "Ficam de fora · 1");
        t.Find("[data-lote-prontos]").GetAttribute("aria-labelledby").Should().Be("lote-entram-titulo");
        t.Find("[data-lote-fora]").GetAttribute("aria-labelledby").Should().Be("lote-fora-titulo");
        Texto(fora.QuerySelector("[data-lote-selo-fora] .selo")!).Should().Be("Já fechado");
        t.FindAll("[data-lote-pronto] .selo").Should().BeEmpty("quem entra não leva selo de fora");
        t.Find("[data-acao=confirmar-lote]").TextContent.Should().Contain("Fechar 2 repasses");
        t.FindAll("[data-flutuante=fechar-em-lote] .botao--principal").Should().ContainSingle("uma ação principal no pé do pop-out");
        t.FindAll(".sobreposto").Should().ContainSingle("nunca pop-out sobre pop-out");
    }

    [Fact]
    public void Fechar_em_lote_pede_o_vencimento_junto_do_campo_confirma_fica_ocupado_e_diz_o_desfecho_de_cada_um()
    {
        var t = Abrir();
        AbrirLote(t);
        var camada = RenderComponent<CamadaDeDialogos>();

        NaFila(t, () => t.Find("[data-acao=confirmar-lote]").Click());
        Esperar(t, () => t.FindAll("#lote-vencimento-erro").Count == 1);
        t.Find("#lote-vencimento-erro").TextContent.Should().Be("Informe o vencimento das contas a pagar.");
        Services.GetRequiredService<Dialogos>().Atual.Should().BeNull("sem vencimento não há o que confirmar");

        t.Find("#lote-vencimento").Change("25/11/2026");
        t.FindAll("#lote-vencimento-erro").Should().BeEmpty("o erro some quando a pessoa corrige o campo");
        t.Find("[data-acao=confirmar-lote]").Click();
        Esperar(t, () => Services.GetRequiredService<Dialogos>().Atual is not null);
        var pergunta = Services.GetRequiredService<Dialogos>().Atual!;
        pergunta.Titulo.Should().Be("Fechar 2 repasses de outubro de 2026");
        pergunta.Texto.Replace(' ', ' ').Should().Be("Gera 2 contas a pagar, R$ 12.056,68 no total, com vencimento em 25/11/2026. Depois de fechado, cada repasse só muda reabrindo o mês dele.");
        pergunta.Perigo.Should().BeFalse();
        var botao = t.Find("[data-acao=confirmar-lote]");
        botao.GetAttribute("aria-disabled").Should().Be("true", "duplo clique não fecha o lote duas vezes");
        botao.GetAttribute("aria-busy").Should().BeNull("UX 8: com a confirmação ainda aberta nada está sendo fechado");
        botao.TextContent.Should().NotContain("Fechando…", "\"Fechando…\" só enquanto o serviço grava");
        camada.WaitForElement("[data-sim]").Click();

        Esperar(t, () => t.FindAll("[data-lote-resultado]").Count == 1);
        Texto(t.Find("[data-lote-feito]")).Should().Be(
            "2 repasses fechados (R$ 12.056,68). As contas a pagar foram geradas e seguem em Contas a pagar até o pagamento ser registrado.",
            "fechado não é pago: a frase diz que as contas seguem a pagar");
        t.FindAll("[data-lote-item]").Select(Texto).Should().Equal(
            "Dr. Rafael MouraFechado: conta a pagar de R$ 6.911,68 gerada. Fechado R$6.911,68",
            "Dra. Helena PradoFechado: conta a pagar de R$ 5.145,00 gerada. Fechado R$5.145,00");
        t.FindAll("[data-acao=confirmar-lote]").Should().BeEmpty("o lote feito não se fecha de novo");
        t.Find("[data-acao=lote-contas-a-pagar]").GetAttribute("href").Should().Be("pagar");
        Texto(t.Find("[data-acao=voltar-do-lote]")).Should().Be("Voltar", "UX 8: no pop-out que fecha o mês, um botão \"Fechar\" se confunde com a ação");
        Services.GetRequiredService<Notificacoes>().Itens.Should().NotContain(n => n.Texto.StartsWith("2 repasses fechados", StringComparison.Ordinal),
            "o pop-out aberto já diz a frase: a notificação flutuante a repetia");

        // A lista de trás já mostra os dois como fechados.
        Esperar(t, () => t.FindAll("[data-linha-profissional]").All(l => l.TextContent.Contains("Fechado", StringComparison.Ordinal)));
        NaFila(t, () => t.Find("[data-flutuante=fechar-em-lote] .flutua__pe button:not([data-mais-acoes])").Click());
        Esperar(t, () => t.FindAll("[data-flutuante=fechar-em-lote]").Count == 0);
        AbrirLote(t);
        Texto(t.Find("[data-lote-vazio] h2")).Should().Be("Nenhum repasse a fechar em outubro de 2026");
        t.FindAll("[data-lote-de-fora]").Should().HaveCount(3, "os três já fechados aparecem com o motivo");
        t.FindAll("[data-acao=confirmar-lote]").Should().BeEmpty("sem repasse pronto, não há ação principal");
        Texto(t.Find("[data-acao=voltar-do-lote]")).Should().Be("Voltar", "o rodapé reduzido sai do pop-out sem a palavra da ação");
    }

    [Fact]
    public void Cancelar_a_confirmacao_nao_fecha_nada()
    {
        var t = Abrir();
        AbrirLote(t);
        var camada = RenderComponent<CamadaDeDialogos>();
        t.Find("#lote-vencimento").Change("25/11/2026");
        t.Find("[data-acao=confirmar-lote]").Click();
        camada.WaitForElement("[data-nao]").Click();

        Esperar(t, () => t.Find("[data-acao=confirmar-lote]").GetAttribute("aria-busy") is null);
        t.FindAll("[data-lote-resultado]").Should().BeEmpty();
        t.FindAll("[data-lote-pronto]").Should().HaveCount(2);
    }

    [Fact]
    public void Vazio_impedido_e_falha_tem_caras_diferentes()
    {
        var falho = new LoteQueFalha();
        Services.AddSingleton<IRepasses>(sp => falho.Sobre(ActivatorUtilities.CreateInstance<RepassesDaPrevia>(sp)));
        var t = Abrir();

        NaFila(t, () => t.Find("[data-acao=abrir-lote]").Click());
        Esperar(t, () => t.FindAll("[data-lote] [data-estado=falha]").Count == 1);
        t.Find("[data-lote] [data-estado=falha] h2").TextContent.Should().Be("Falha ao calcular o lote");
        t.Find("[data-lote] [data-estado=falha]").TextContent.Should().Contain("Nada foi fechado nem alterado.");
        t.FindAll("[data-lote-vazio], [data-lote-pronto], [data-acao=confirmar-lote]").Should().BeEmpty("não consegui ler não se parece com não há nada");
        falho.FalharNaPrevia = false;
        NaFila(t, () => t.Find("[data-lote] [data-estado=falha] button").Click());
        Esperar(t, () => t.FindAll("[data-lote-pronto]").Count == 2);
        NaFila(t, () => t.Find("[data-flutuante=fechar-em-lote] .flutua__pe button:not([data-mais-acoes])").Click());

        t.Find("#repasses-mes").Change("2026-09");
        Esperar(t, () => t.FindAll("[data-estado=vazio]").Count == 1);
        AbrirLote(t);
        Texto(t.Find("[data-lote-vazio] h2")).Should().Be("Nenhum repasse a fechar em setembro de 2026");
        t.FindAll("[data-acao=confirmar-lote], [data-lote] [data-estado=falha]").Should().BeEmpty();
        NaFila(t, () => t.Find("[data-flutuante=fechar-em-lote] .flutua__pe button:not([data-mais-acoes])").Click());

        t.Find("#repasses-mes").Change("2026-11");
        // O mês de hoje, na prévia, só tem o que já foi fechado por dia (item 18 de financeiro-repasses.md).
        Esperar(t, () => t.FindAll("[data-fechado-por-dia-no-mes]").Count == 1);
        // v122 (A38): o mês que não terminou nem abre o lote: o botão fica desligado, com a frase à vista antes do clique.
        t.Find("[data-acao=abrir-lote]").Travado().Should().BeTrue();
        Texto(t.Find("[data-motivo-do-botao]")).Should().Be("Novembro de 2026 ainda não terminou: o repasse fecha a partir de 01/12/2026.");
        t.FindAll("[data-acao=confirmar-lote], [data-lote-vazio]").Should().BeEmpty("a tela não oferece o que o serviço recusaria");
    }

    [Fact]
    public void Sem_resposta_do_servidor_a_tela_diz_nao_sei_e_tentar_de_novo_usa_a_mesma_chave()
    {
        var falho = new LoteQueFalha { FalharNaPrevia = false, FalharNoFechamento = true };
        Services.AddSingleton<IRepasses>(sp => falho.Sobre(ActivatorUtilities.CreateInstance<RepassesDaPrevia>(sp)));
        ResponderSimATudo();
        var t = Abrir();
        AbrirLote(t);
        t.Find("#lote-vencimento").Change("25/11/2026");

        NaFila(t, () => t.Find("[data-acao=confirmar-lote]").Click());
        Esperar(t, () => t.FindAll("[data-lote-recusa]").Count == 1 && t.Find("[data-acao=confirmar-lote]").GetAttribute("aria-busy") is null);
        Texto(t.Find("[data-lote-recusa]")).Should().Be("Não sei se o lote foi fechado: a resposta não chegou. Confira a lista; se tentar de novo, o que já foi fechado não fecha duas vezes.");

        falho.FalharNoFechamento = false;
        NaFila(t, () => t.Find("[data-acao=confirmar-lote]").Click());
        Esperar(t, () => t.FindAll("[data-lote-resultado]").Count == 1);
        falho.Pedidos.Should().HaveCount(2);
        falho.Pedidos.Select(p => p.ChaveDeIdempotencia).Distinct().Should().ContainSingle("o reenvio é o mesmo pedido: a mesma chave");
        falho.Pedidos[0].Profissionais.Should().HaveCount(2);
    }

    [Fact]
    public void Quem_so_ve_nao_fecha_o_lote_e_le_a_frase_no_lugar_do_botao()
    {
        Services.AddScoped<IUsuarioAtual>(_ => new SoVe());
        var t = Abrir();
        // v123 (R3-10): sem botão apagado ocupando o lugar da ação.
        t.FindAll("[data-acao=abrir-lote]").Should().BeEmpty("quem só vê não fecha");
        t.Find("[data-so-quem-fecha]").TextContent.Should().Be("Só o perfil Gerente fecha o repasse");
    }

    [Fact]
    public void Quem_fecha_ve_o_botao_do_lote_e_nao_a_frase()
    {
        var t = Abrir();
        t.FindAll("[data-acao=abrir-lote]").Should().ContainSingle();
        t.FindAll("[data-so-quem-fecha]").Should().BeEmpty("a frase é só para quem não fecha (prova negativa)");
    }

    /// <summary>v122 (A38): no mês que não terminou o botão nasce desligado, com a frase à vista antes do clique.</summary>
    [Fact]
    public void No_mes_que_nao_terminou_o_lote_fica_desligado_com_a_frase_a_vista()
    {
        Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().NavigateTo("repasses?visao=mes&mes=2026-11");
        var t = RenderComponent<Tela>();
        Esperar(t, () => t.FindAll("[data-estado=carregando]").Count == 0 && t.FindAll("[data-acao=abrir-lote]").Count == 1);

        var abrir = t.Find("[data-acao=abrir-lote]");
        abrir.Travado().Should().BeTrue();
        Texto(t.Find("[data-motivo-do-botao]")).Should().Be("Novembro de 2026 ainda não terminou: o repasse fecha a partir de 01/12/2026.");
        // Prova negativa: no mês já terminado (outubro, o que a tela abre) o botão segue ligado e sem frase.
        var t2 = Abrir();
        t2.Find("[data-acao=abrir-lote]").Travado().Should().BeFalse();
        t2.FindAll("[data-motivo-do-botao]").Should().BeEmpty();
    }

    private sealed class SoVe : IUsuarioAtual
    {
        public Guid? Id { get; } = Guid.NewGuid();
        public string Nome => "Camila Financeiro";
        public bool Pode(string permissao) => permissao == P.Ver;
    }

    /// <summary>A prévia de verdade da tela, com a leitura do lote e o envio que falham enquanto pedido; guarda os pedidos de lote.</summary>
    private sealed class LoteQueFalha : IRepasses
    {
        private IRepasses _dentro = null!;

        public bool FalharNaPrevia { get; set; } = true;

        public bool FalharNoFechamento { get; set; }

        public List<PedidoDeFechamentoEmLote> Pedidos { get; } = [];

        public LoteQueFalha Sobre(IRepasses dentro)
        {
            _dentro = dentro;
            return this;
        }

        public Task<PreviaDoLoteDeRepasse> PreverLoteAsync(int ano, int mes, CancellationToken ct = default) => FalharNaPrevia
            ? Task.FromException<PreviaDoLoteDeRepasse>(new InvalidOperationException("banco fora do ar (teste)"))
            : _dentro.PreverLoteAsync(ano, mes, ct);

        public Task<RespostaDoLote> FecharEmLoteAsync(PedidoDeFechamentoEmLote pedido, CancellationToken ct = default)
        {
            Pedidos.Add(pedido);
            return FalharNoFechamento ? Task.FromException<RespostaDoLote>(new TimeoutException("rede caiu (teste)")) : _dentro.FecharEmLoteAsync(pedido, ct);
        }

        public Task<ResumoDosRepasses> ResumirAsync(int ano, int mes, CancellationToken ct = default) => _dentro.ResumirAsync(ano, mes, ct);
        public Task<PreviaDoRepasse?> DetalharAsync(Guid profissionalId, int ano, int mes, CancellationToken ct = default) => _dentro.DetalharAsync(profissionalId, ano, mes, ct);
        public Task<ResultadoDaAcao> FecharAsync(PedidoDeFechamentoDeRepasse pedido, CancellationToken ct = default) => _dentro.FecharAsync(pedido, ct);
        public Task<ResultadoDaAcao> EstornarAsync(Guid fechamentoId, string? motivo, CancellationToken ct = default) => _dentro.EstornarAsync(fechamentoId, motivo, ct);
        public Task<ResultadoDaAcao> IncluirAjusteAsync(NovoAjusteDeRepasse ajuste, CancellationToken ct = default) => _dentro.IncluirAjusteAsync(ajuste, ct);
        public Task<ResultadoDaAcao> CancelarAjusteAsync(Guid ajusteId, string? motivo, CancellationToken ct = default) => _dentro.CancelarAjusteAsync(ajusteId, motivo, ct);
        public Task<IReadOnlyList<RegraDeRepasseNaLista>> RegrasAsync(bool incluirEncerradas, CancellationToken ct = default) => _dentro.RegrasAsync(incluirEncerradas, ct);
        public Task<OpcoesDeRegraDeRepasse> OpcoesDeRegraAsync(CancellationToken ct = default) => _dentro.OpcoesDeRegraAsync(ct);
        public Task<ResultadoDaAcao> IncluirRegraAsync(RegraDeRepasseInformada regra, CancellationToken ct = default) => _dentro.IncluirRegraAsync(regra, ct);
        public Task<ResultadoDaAcao> EncerrarRegraAsync(Guid regraId, DateOnly? ultimoDia, CancellationToken ct = default) => _dentro.EncerrarRegraAsync(regraId, ultimoDia, ct);
    }
}
