using CDML.Dominio.Consultorio;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Consultorio;

/// <summary>
/// Requisito sanitário L6 (Portaria SVS/MS 344/1998): a notificação de receita amarela (A) e a azul (B) não saem do sistema em
/// papel comum. Receita simples e receita de controle especial com essas substâncias são recusadas; as demais passam.
/// </summary>
public class NotificacaoDeReceitaTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 12);
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));
    private static readonly Autor Dra = new(Guid.NewGuid(), "Dra. Exemplo Consultório");

    private static AtendimentoClinico Aberto()
    {
        var a = Agendamento.Marcar(Guid.NewGuid(), Guid.NewGuid(), Hoje, new TimeOnly(10, 0), 30, TipoDeAgendamento.Consulta, null, false, null, null, Dra, Agora);
        a.RegistrarChegada(Hoje, Dra, Agora);
        return AtendimentoClinico.Abrir(a, Hoje, Dra, Agora);
    }

    [Theory]
    [InlineData("Clonazepam 2 mg — 1 comprimido à noite", "clonazepam", "B1", "azul (B)")]
    [InlineData("MORFINA 10 mg/mL solução oral", "morfina", "A1", "amarela (A)")]
    [InlineData("Metilfenidato 10 mg", "metilfenidato", "A3", "amarela (A)")]
    [InlineData("Sibutramina 15 mg", "sibutramina", "B2", "azul (B)")]
    public void Receita_simples_com_substancia_de_notificacao_e_recusada_com_o_que_fazer(string item, string substancia, string lista, string cor)
    {
        var ato = () => Prescricao.Emitir(Aberto(), ["Dipirona 500 mg", item], null, Dra, Agora);
        ato.Should().Throw<RegraVioladaException>().Where(e => e.Campo == "itens"
            && e.Message.Contains($"O item 2 leva {substancia} (lista {lista})", StringComparison.Ordinal)
            && e.Message.Contains(cor, StringComparison.Ordinal) && e.Message.Contains("talonário", StringComparison.Ordinal));
    }

    [Fact]
    public void Receita_de_controle_especial_nao_substitui_a_notificacao_e_o_que_nao_esta_na_lista_passa()
    {
        var controle = () => DocumentoClinico.Emitir(Aberto(), TipoDeDocumentoClinico.ReceitaDeControleEspecial, null, null, null, null, false,
            ["Diazepam 10 mg — 30 comprimidos (trinta)"], null, Hoje, Dra, Agora);
        controle.Should().Throw<RegraVioladaException>().Where(e => e.Campo == "itens" && e.Message.Contains("diazepam", StringComparison.Ordinal));

        // Antidepressivo (lista C1) vai na receita de controle especial, que o sistema emite.
        var c1 = DocumentoClinico.Emitir(Aberto(), TipoDeDocumentoClinico.ReceitaDeControleEspecial, null, null, null, null, false,
            ["Sertralina 50 mg — 30 comprimidos (trinta)"], null, Hoje, Dra, Agora);
        c1.Itens.Should().ContainSingle();
        Prescricao.Emitir(Aberto(), ["Amoxicilina 500 mg", "Paracetamol 750 mg"], null, Dra, Agora).Itens.Should().HaveCount(2);
    }

    [Theory]
    [InlineData("Diazepínico não especificado", false)]
    [InlineData("Lorazepam", true)]
    [InlineData("zolpidem 10mg", true)]
    public void A_busca_e_por_palavra_inteira(string item, bool exige) => (RegrasDaNotificacaoDeReceita.Exigida(item) is not null).Should().Be(exige);
}
