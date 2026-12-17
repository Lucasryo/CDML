using CDML.Aplicacao.Financeiro;
using CDML.Aplicacao.Financeiro.Repasses;
using CDML.Dominio.Financeiro;
using CDML.Dominio.Recepcao;
using FluentAssertions;

namespace CDML.Testes.Financeiro.Dominio;

/// <summary>
/// v121, pelo motor e pela conferência juntos: a duplicidade olha o tipo de atendimento do agendamento (dois exames diferentes no
/// mesmo dia não são dobro), o retorno que cai na regra geral avisa e a conferência lista só as regras usadas. Dados inventados.
/// </summary>
public class ConferenciaDosItensDoDiaTests
{
    private static readonly Autor Renata = new(Guid.NewGuid(), "Renata Gestora");
    private static readonly DateTimeOffset Agora = new(2026, 11, 12, 10, 0, 0, TimeSpan.FromHours(-3));
    private static readonly Guid Profissional = Guid.NewGuid();
    private static readonly DateOnly Dia = new(2026, 10, 5);
    private static readonly DateOnly Fim = new(2026, 10, 31);
    private static readonly Guid UsgAbdome = Guid.NewGuid();
    private static readonly Guid UsgMama = Guid.NewGuid();

    private static RegraDeRepasse Geral(decimal valor = 150m) =>
        RegraDeRepasse.Criar(new DadosDaRegraDeRepasse(Profissional, null, null, null, TipoDeRepasse.ValorFixo, valor, BaseDoRepasse.Recebido, new DateOnly(2026, 1, 1),
            OrigemDaRegra.Particular, null, CalculoDoParticular.Liquido, null), Renata, Agora);

    private static RegraDeRepasse DoRetorno(decimal valor = 50m) =>
        RegraDeRepasse.Criar(new DadosDaRegraDeRepasse(Profissional, null, null, null, TipoDeRepasse.ValorFixo, valor, BaseDoRepasse.Recebido, new DateOnly(2026, 1, 1),
            OrigemDaRegra.Particular, TipoDeAgendamento.Retorno, CalculoDoParticular.Liquido, null), Renata, Agora);

    private static ProducaoParticular Atendimento(string paciente, Guid? tipoDeAtendimento, TipoDeAgendamento natureza = TipoDeAgendamento.Exame) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "2026/7", paciente, Dia, Dia, 200m, 0m,
            [new("consulta", natureza, null, natureza == TipoDeAgendamento.Exame ? "Exame" : "Retorno", 1, 200m, tipoDeAtendimento)]);

    private static EntradaDaConferencia Conferir(IReadOnlyCollection<RegraDeRepasse> regras, params ProducaoParticular[] atendimentos)
    {
        var linhas = MotorDoRepasseParticular.Calcular(Profissional, atendimentos, [], regras, Fim).Linhas;
        return new EntradaDaConferencia(linhas.Sum(l => l.Valor), linhas, [], 0)
        {
            Alcances = regras.ToDictionary(r => r.Id, r => r.TipoDoAtendimento is null ? "Todo o particular" : "Particular · Retorno"),
        };
    }

    private static bool AvisaDobro(EntradaDaConferencia e) => RegrasDaConferencia.Conferir(e).Any(i => i.Assunto == AssuntoDaConferencia.Duplicidade);

    [Fact]
    public void Mesmo_paciente_com_dois_exames_diferentes_no_mesmo_dia_nao_avisa_dobro()
    {
        var e = Conferir([Geral()], Atendimento("Paciente Fictícia A", UsgAbdome), Atendimento("Paciente Fictícia A", UsgMama),
            Atendimento("Paciente Fictícia B", UsgAbdome), Atendimento("Paciente Fictícia B", UsgMama));

        e.Producao.Should().OnlyContain(l => l.Descricao == "Exame", "a descrição da consulta é só a natureza, igual para todo exame");
        AvisaDobro(e).Should().BeFalse();
    }

    [Fact]
    public void Mesmo_paciente_com_o_mesmo_exame_duas_vezes_no_mesmo_dia_avisa_dobro()
    {
        var e = Conferir([Geral()], Atendimento("Paciente Fictícia A", UsgMama), Atendimento("Paciente Fictícia A", UsgMama),
            Atendimento("Paciente Fictícia B", UsgAbdome), Atendimento("Paciente Fictícia B", UsgMama));

        RegrasDaConferencia.Conferir(e).Should().ContainSingle(i => i.Assunto == AssuntoDaConferencia.Duplicidade)
            .Which.Frase.Should().StartWith("1 paciente aparece com o mesmo procedimento duas vezes");
    }

    [Fact]
    public void Retorno_na_regra_geral_avisa_e_com_a_regra_do_retorno_nao()
    {
        var retorno = Atendimento("Paciente Fictícia C", null, TipoDeAgendamento.Retorno);

        var semRegraPropria = RegrasDaConferencia.Conferir(Conferir([Geral()], retorno));
        semRegraPropria.Should().ContainSingle(i => i.Assunto == AssuntoDaConferencia.SemRegra && i.Nivel == NivelDaConferencia.Aviso)
            .Which.Frase.Should().Be("Este retorno usa a regra geral do profissional. Falta uma regra para Retorno?");

        // Prova negativa: com a regra do retorno cadastrada, o mesmo atendimento não avisa (e o valor segue o da regra).
        var comRegra = Conferir([Geral(), DoRetorno()], retorno);
        RegrasDaConferencia.Conferir(comRegra).Should().NotContain(i => i.Frase.Contains("Retorno?", StringComparison.Ordinal));
        comRegra.Total.Should().Be(50m);
    }
    [Fact]
    public void Lista_so_as_regras_usadas_com_quantos_atendimentos()
    {
        var naoUsada = RegraDeRepasse.Criar(new DadosDaRegraDeRepasse(Profissional, null, "90000099", "Procedimento fictício", TipoDeRepasse.Percentual, 30m,
            BaseDoRepasse.Recebido, new DateOnly(2026, 1, 1), OrigemDaRegra.Particular, null, CalculoDoParticular.Liquido, null), Renata, Agora);
        var e = Conferir([Geral(), DoRetorno(), naoUsada], Atendimento("Paciente Fictícia A", UsgAbdome), Atendimento("Paciente Fictícia B", UsgMama),
            Atendimento("Paciente Fictícia C", null, TipoDeAgendamento.Retorno));

        RegrasDaConferencia.RegrasUsadas(e).Should().Equal(
            new RegraUsadaNaConferencia("Todo o particular", $"{Dinheiro.Formatar(150m)} por item", 2, 300m),
            new RegraUsadaNaConferencia("Particular · Retorno", $"{Dinheiro.Formatar(50m)} por item", 1, 50m));
    }
}
