using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Situacao;
using CDML.Testes.Financeiro.Apoio;
using CDML.Web.Situacao;
using FluentAssertions;

namespace CDML.Testes.Situacao.RecusasVisiveis;

/// <summary>
/// v114 (Bloco 3i, recusas visíveis): o que se guarda da frase da recusa é o MODELO, sem dado de alguém (nome, número, valor, data,
/// e-mail, texto entre aspas). A mesma regra com outro paciente vira a MESMA linha. Dados fictícios.
/// </summary>
public class ModeloDaFraseTests
{
    [Theory]
    [InlineData("O caixa \"Caixa da Bianca Fictícia\" está fechado: abra o seu caixa antes de lançar em dinheiro.",
        "O caixa \"…\" está fechado: abra o seu caixa antes de lançar em dinheiro.")]
    [InlineData("Joana Teste da Silva já tem horário às 10:30 de 12/12/2026.", "… já tem horário às # de #.")]
    [InlineData("O valor de R$ 1.234,56 passa do limite de R$ 500,00.", "O valor de # passa do limite de #.")]
    [InlineData("Mande para teste.ficticio@exemplo.invalid e confira.", "Mande para … e confira.")]
    [InlineData("O CPF 123.456.789-09 já está em outro cadastro.", "O CPF # já está em outro cadastro.")]
    [InlineData("Você não tem permissão para ajustar o valor do atendimento: peça ao Master para liberar.",
        "Você não tem permissão para ajustar o valor do atendimento: peça ao Master para liberar.")]
    [InlineData("A guia TISS do convênio sem ANS não existe: use Particular.", "A guia TISS do convênio sem ANS não existe: use Particular.")]
    [InlineData("Paciente Carlos Exemplo de Souza faltou.", "Paciente … faltou.")]
    [InlineData("MARIA EXEMPLO DA SILVA já tem horário neste dia.", "… já tem horário neste dia.")]
    [InlineData("O horário de JOANA TESTE foi remarcado pelo CRM do convênio.", "O horário de … foi remarcado pelo CRM do convênio.")]
    [InlineData("Informe o CPF e o CEP: a guia TUSS pede.", "Informe o CPF e o CEP: a guia TUSS pede.")]
    public void A_frase_fica_sem_nome_numero_nem_aspas_e_as_palavras_do_sistema_ficam(string frase, string modelo) =>
        RecusasDoSistema.ModeloDaFrase(frase).Should().Be(modelo);

    [Fact]
    public void A_mesma_regra_com_outra_pessoa_e_a_mesma_assinatura()
    {
        var hoje = new DateOnly(2026, 12, 5);
        var quando = new DateTimeOffset(2026, 12, 5, 13, 0, 0, TimeSpan.Zero);
        RecusaVista Vista(string frase) => RecusaVista.De(new RecusaOuvida(hoje, "Regra", RecusasDoSistema.ModeloDaFrase(frase), "data", "ServicoX.FazerAsync", "Recepção", quando), "/recepcao");

        Vista("Ana Fictícia já tem horário às 09:00.").Assinatura.Should().Be(Vista("Bruno Exemplo Teste já tem horário às 15:40.").Assinatura);
        Vista("Ana Fictícia já tem horário às 09:00.").Assinatura.Should().NotBe(Vista("O caixa \"X\" está fechado.").Assinatura);
    }

    [Fact]
    public void O_servico_base_conta_a_recusa_com_o_perfil_a_operacao_e_cada_campo_e_nunca_a_pessoa()
    {
        var ouvidas = new Ouvidas();
        using var _ = RecusasDoSistema.OuvirNesteFluxo(ouvidas);
        var usuario = new UsuarioFalso("Rita Recepção Fictícia", []) { Perfil = "Recepção" };
        var hoje = new DateOnly(2026, 12, 5);
        var quando = new DateTimeOffset(2026, 12, 5, 13, 0, 0, TimeSpan.Zero);

        RecusasDoSistema.Registrar(Resultado.Falha("Rita Recepção Fictícia não pode receber de Maria Exemplo.", "valor", MotivoDaFalha.SemPermissao), "ServicoDoBalcao.ReceberAsync", usuario, hoje, quando);
        RecusasDoSistema.Registrar(Resultado.Falha<int>([new("data", "A data não pode ser futura."), new("valor", "Informe o valor.")]), "ServicoDeTitulos.LancarAsync", usuario, hoje, quando);
        RecusasDoSistema.Registrar(Resultado.Ok(), "ServicoDeTitulos.LancarAsync", usuario, hoje, quando);

        ouvidas.Itens.Should().HaveCount(3, "uma por campo recusado; o sucesso não conta");
        ouvidas.Itens[0].Should().Be(new RecusaOuvida(hoje, "Sem permissão", "… Recepção … não pode receber de ….", "valor", "ServicoDoBalcao.ReceberAsync", "Recepção", quando));
        ouvidas.Itens.Skip(1).Select(o => (o.Campo, o.Frase)).Should().Equal(("data", "A data não pode ser futura."), ("valor", "Informe o valor."));
        string.Join(' ', ouvidas.Itens.Select(o => o.ToString())).Should().NotContain("Rita").And.NotContain("Maria").And.NotContain(usuario.Id!.Value.ToString());
    }

    [Fact]
    public void Sem_perfil_diz_que_nao_ha_e_o_ouvido_que_falha_nao_derruba_a_acao()
    {
        using (RecusasDoSistema.OuvirNesteFluxo(new Ouvidas { Falhar = true }))
        {
            var acao = () => RecusasDoSistema.Registrar(Resultado.Falha("Regra fictícia."), "X.Y", new UsuarioFalso("Pessoa Fictícia", []), new DateOnly(2026, 12, 5), DateTimeOffset.UnixEpoch);
            acao.Should().NotThrow();
        }

        var ouvidas = new Ouvidas();
        using var _ = RecusasDoSistema.OuvirNesteFluxo(ouvidas);
        RecusasDoSistema.Registrar(Resultado.Falha("Regra fictícia."), "X.Y", new SemSessao(), new DateOnly(2026, 12, 5), DateTimeOffset.UnixEpoch);
        RecusasDoSistema.Registrar(Resultado.Falha("Regra fictícia."), "X.Y", new UsuarioFalso("Pessoa Fictícia", []), new DateOnly(2026, 12, 5), DateTimeOffset.UnixEpoch);
        ouvidas.Itens.Select(o => o.Perfil).Should().Equal("(sem sessão)", "(sem perfil)");
    }

    [Fact]
    public void Na_memoria_a_mesma_recusa_soma_por_dia_e_o_teto_descarta_contando()
    {
        var porGravar = new RecusasPorGravar();
        var d1 = new DateOnly(2026, 12, 4);
        var d2 = new DateOnly(2026, 12, 5);
        var q = new DateTimeOffset(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);
        RecusaVista V(DateOnly dia, string frase, DateTimeOffset quando) => RecusaVista.De(new RecusaOuvida(dia, "Regra", frase, "", "X.Y", "Recepção", quando), "/recepcao");

        porGravar.Somar(V(d1, "Frase um.", q));
        porGravar.Somar(V(d1, "Frase um.", q.AddMinutes(5)));
        porGravar.Somar(V(d2, "Frase um.", q.AddDays(1)));
        for (var i = 0; i < RecusasPorGravar.AssinaturasNoMaximo + 2; i++) porGravar.Somar(V(d2, $"Frase {i:D4}x.", q));

        porGravar.Descartadas.Should().Be(4, "cabem 500 linhas: 2 já estavam, 498 das 502 novas entram e 4 ficam de fora, contadas");
        var lote = porGravar.Esvaziar();
        lote.Should().HaveCount(RecusasPorGravar.AssinaturasNoMaximo);
        var dia1 = lote.Single(v => v.Dia == d1);
        dia1.Vezes.Should().Be(2);
        dia1.PrimeiraVez.Should().Be(q);
        dia1.UltimaVez.Should().Be(q.AddMinutes(5));
        lote.Single(v => v.Dia == d2 && v.Frase == "Frase um.").Vezes.Should().Be(1, "outro dia, outra linha");
    }

    private sealed class SemSessao : CDML.Aplicacao.Portas.IUsuarioAtual
    {
        public Guid? Id => null;

        public string Nome => string.Empty;

        public bool Pode(string permissao) => false;
    }

    private sealed class Ouvidas : IOuvidoDasRecusas
    {
        public List<RecusaOuvida> Itens { get; } = [];

        public bool Falhar { get; init; }

        public void Ouvir(RecusaOuvida recusa)
        {
            if (Falhar) throw new InvalidOperationException("ouvido fictício fora do ar");
            Itens.Add(recusa);
        }
    }
}
